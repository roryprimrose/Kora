using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.ViewModels;
using Kora.Core.Diagnostics;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Memory;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    internal static Task OpenMemoryChatMenuAsync(SessionInteractionView chat) => ChooseChatSource(chat, "ShowMemories");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MemoryAnswerControllerBindsNumberedSelectedConversationAndKeepsUnsentText(bool confirm)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            var adapter = new MemoryAnswerAdapter();
            await using var composed = new Composition(storage, adapter: adapter, memoryContext: true);
            await PrepareMemoryContext(composed.Model);
            using var native = new Kora.NativeUxFixture.NativeUxFixtureSession(Path.GetFullPath("."), syntheticVoice: true);
            var speech = new SkillReadSpeech();
            native.SpeechOverride = speech;
            await native.InitializeAsync();
            var main = native.Main;
            main.BindVoiceOwnershipGate(static () => true);
            main.BindClipboardOwnershipGate(static () => true);
            main.BindMemoryCommands(composed.Memories);
            await main.SetVoiceConsentAsync(true);
            var preferences = new Kora.Application.Configuration.LocalConversationalReplyPreferences(native);
            preferences.BeginWrite();
            preferences.Save(false);
            preferences.ConfirmWrite();
            await using var admission = new Kora.Application.Voice.AudioControlAdmission(native.Interactions,
                native.Interactions, new(native.Tasks));
            var configuration = new Kora.Application.Configuration.ConversationalReplyConfigurationService(
                preferences, admission, native.Audit);
            configuration.Observe();
            typeof(MainViewModel).GetField("conversationalReplies",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(main, configuration);
            using var responses = new ResponseWindowController(main,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<ResponseWindowController>.Instance);
            using var controller = new SessionsWindowController(main, composed.Workspace, native.Evidence,
                composed.Access, Microsoft.Extensions.Logging.Abstractions.NullLogger<SessionsViewModel>.Instance,
                memories: composed.Memories, conversation: composed.Conversation);
            ResponseWindow? surface = null;
            controller.CreateInteraction = (state, owner) => surface = responses.PrepareSessions(state, owner, controller.Open);
            controller.Bind();
            await controller.ShowInteractionAsync(true, static () => true);
            var model = (SessionsViewModel)surface!.SessionView.DataContext!;
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "PRIVATE_UNSENT_COMPOSER";
            async Task Say(string command, string title)
            {
                var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                {
                    if (string.Equals(args.PropertyName, nameof(main.ResponseTitle), StringComparison.Ordinal)
                        && string.Equals(main.ResponseTitle, title, StringComparison.Ordinal))
                    { completed.TrySetResult(); }
                }
                main.PropertyChanged += Changed;
                try
                {
                    await main.BeginPushToTalkAsync();
                    await main.EndPushToTalkAsync();
                    native.Voice.PublishTranscript(main.AssistantName + ", " + command);
                    try { await completed.Task.WaitAsync(TimeSpan.FromSeconds(20), storage.Token); }
                    catch (TimeoutException exception)
                    {
                        throw new InvalidOperationException("Memory voice step failed: " + command.Split(' ')[0]
                            + " / " + main.ResponseTitle + " / " + model.ConversationStatus, exception);
                    }
                }
                finally { main.PropertyChanged -= Changed; }
            }
            composed.Audit.ExpectedOrigin = RequestOrigin.ActivatedVoice;
            await Say("memory list selected", "Memory list ready.");
            await Say("memory answer 1 question PRIVATE_VOICE_QUESTION", "Memory choice ready.");
            adapter.Calls.Should().Be(0);
            storage.Count("conversation_messages").Should().Be(0);
            speech.Texts.Last().Should().Contain("Session scope").And.Contain("LOCAL ONLY, NO TOOLS")
                .And.NotContain("PRIVATE_VOICE_QUESTION").And.NotContain("private reviewed session decision");
            await Say(confirm ? "confirm memory choice" : "cancel memory choice",
                confirm ? "Memory answer completed." : "Memory choice cancelled.");
            adapter.Calls.Should().Be(confirm ? 1 : 0);
            storage.Count("conversation_messages").Should().Be(confirm ? 1 : 0);
            model.ComposerBody.Should().Be("PRIVATE_UNSENT_COMPOSER");
            if (confirm)
            {
                var retained = (await storage.Store.ReadConversationPageAsync(model.SelectedSessionRecord!.Authority.SessionId,
                    null, 25, storage.Token)).Messages.Single();
                retained.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                retained.Body.Should().Be("PRIVATE_VOICE_QUESTION");
            }
            await main.ExitAsync();
        });
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("selection")]
    [InlineData("disable")]
    public async Task VoiceMemoryAnswerPreservesVoiceOriginAndRequiresCurrentSingleUseReview(string action)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new MemoryAnswerAdapter();
            await using var composition = new Composition(f, adapter: adapter, memoryContext: true);
            var model = composition.Model;
            await PrepareMemoryContext(model);
            model.ComposerBody = "unsent composer stays private";
            var target = model.SelectedSessionRecord!;
            var selection = model.MemoryRecords.ToArray();
            var admitted = true;
            using var capture = new MainViewModel.MemoryContextVoiceCapture(target, selection,
                "Explain selected memory by voice.", () => admitted);
            composition.Audit.ExpectedOrigin = RequestOrigin.ActivatedVoice;
            using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId,
                new(Guid.NewGuid()), RequestOrigin.ActivatedVoice), HostActivityLayer.Application, HostOperation.Request);
            (await model.ReviewMemoryContextVoiceAsync(capture, () => admitted)).Should().BeTrue();
            adapter.Calls.Should().Be(0);
            f.Count("conversation_messages").Should().Be(0);
            if (action is "cancel") { capture.Dispose(); }
            if (action is "selection") { admitted = false; }
            if (action is "disable")
            {
                var row = selection.Single();
                await composition.Memories.ExecuteAsync(new(Kora.Core.Commands.MemoryCommandOperation.Disable,
                    target.Authority.SessionId.Value, row.Id, row.Revision), RequestOrigin.ActivatedVoice,
                    static () => true, f.Token);
            }
            if (action is "confirm")
            {
                var receipt = await capture.ConfirmAsync();
                receipt.Should().NotBeNull(model.ConversationStatus);
                receipt!.Message.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                receipt.Message.AssistantResponse!.Body.Should().Be("Answer from reviewed session fact.");
                receipt.Message.Body.Should().Be("Explain selected memory by voice.");
                JsonSerializer.Serialize(receipt.Message).Should().NotContain("private reviewed session decision");
                adapter.Calls.Should().Be(1);
                using var wire = JsonDocument.Parse(adapter.Wire!);
                wire.RootElement.GetProperty("ToolMode").GetInt32().Should().Be((int)ModelToolMode.None);
                wire.RootElement.GetProperty("Tools").GetArrayLength().Should().Be(0);
                model.ComposerBody.Should().Be("unsent composer stays private");
                f.Count("conversation_messages").Should().Be(1);
                await capture.Invoking(value => value.ConfirmAsync()).Should().ThrowAsync<InvalidOperationException>();
            }
            else
            {
                await capture.Invoking(value => value.ConfirmAsync()).Should().ThrowAsync<InvalidOperationException>();
                adapter.Calls.Should().Be(0);
                f.Count("conversation_messages").Should().Be(0);
            }
            activity.Complete(HostOperationOutcome.Completed);
        });
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, false)]
    [InlineData(RequestOrigin.ActivatedVoice, false)]
    [InlineData(RequestOrigin.ActivatedVoice, true)]
    public async Task MemoryMetadataListPreservesItsAdmittedOriginWithoutReadingBodies(RequestOrigin origin, bool deviceProfile)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composition = new Composition(f, memoryContext: true);
            var model = composition.Model;
            await PrepareMemoryContext(model, deviceProfile);
            Guid[] TaskIds()
            {
                using var connection = f.OpenRaw();
                using var command = connection.CreateCommand();
                command.CommandText = "SELECT task_id FROM host_tasks;";
                using var rows = command.ExecuteReader();
                var ids = new List<Guid>();
                while (rows.Read()) { ids.Add(Guid.Parse(rows.GetString(0))); }
                return ids.ToArray();
            }
            var tasksBefore = TaskIds().ToHashSet();
            var before = composition.Audit.Events.Count;
            composition.Audit.ExpectedOrigin = origin;
            if (origin == RequestOrigin.LocalUi) { await model.ListMemoriesAsync(); }
            else { await model.ListMemoriesAsync(origin); }
            model.MemoryRecords.Should().ContainSingle();
            var taskId = TaskIds().Where(id => !tasksBefore.Contains(id)).Should().ContainSingle().Which;
            var task = await f.Tasks.ReadTaskAsync(new(taskId), f.Token);
            task.Should().NotBeNull();
            task!.Request.Origin.Should().Be(origin);
            task.State.Should().Be(HostTaskState.Succeeded);
            composition.Audit.Events.Skip(before).Should().BeEmpty("metadata listing does not admit a memory content use");
            f.Count("conversation_messages").Should().Be(0);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NativeMemoryContextUsesCanonicalRetainedAnswerOnlyAfterCompleteReviewAndSeparateConsent(bool qualified)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = qualified ? new MemoryAnswerAdapter() : null;
            await using var composition = new Composition(f, adapter: adapter, memoryContext: true);
            var model = composition.Model;
            await PrepareMemoryContext(model);
            await using var hosted = new HostedMemoryFixture();
            await hosted.OpenMemoryChatAsync(model);
            try
            {
                var panel = await hosted.OpenSavedMemoryPanelAsync();
                var source = model.MemoryRecords.Single();
                model.SelectedMemory.Should().BeNull();
                model.InspectedMemoryText.Should().BeEmpty();
                await hosted.OpenSavedMemoryAnswerReviewAsync(panel, source, "Explain the selected decision.");
                model.MemoryContextSelection.Should().Equal(source);
                model.CanConfirmMemoryContext.Should().BeTrue(model.ConversationStatus);
                model.MemoryContextDetail.Should().Contain("private reviewed session decision")
                    .And.Contain(nameof(MemoryContentClass.Decision))
                    .And.Contain(source.Scope.Identity.ToString("D"))
                    .And.Contain("Explain the selected decision.");
                var readback = panel.FindControl<TextBlock>("ReviewText")!;
                readback.IsEffectivelyVisible.Should().BeTrue();
                readback.Text.Should().Contain("private reviewed session decision").And.Contain("Explain the selected decision.")
                    .And.Contain("this conversation").And.Contain("without tools").And.NotContain(source.Scope.Identity.ToString("D"));
                f.Count("conversation_messages").Should().Be(0);
                (adapter?.Calls ?? 0).Should().Be(0);
                var confirm = model.CaptureChatMemoryAnswer();
                await hosted.ClickHostedMemoryAsync(panel, "ConfirmQuestion");
                var retained = (await f.Store.ReadConversationPageAsync(model.SelectedSessionRecord!.Authority.SessionId,
                    null, 25, f.Token)).Messages.Single();
                retained.Body.Should().Be("Explain the selected decision.");
                retained.Outcome.Should().Be(qualified ? ModelTurnOutcome.Succeeded : ModelTurnOutcome.Unavailable);
                (retained.AssistantResponse?.Body).Should().Be(qualified ? "Answer from reviewed session fact." : null);
                model.MemoryContextOutcome.Should().Be(qualified ? "Kora\nAnswer from reviewed session fact."
                    : "Kora didn't answer (" + retained.Outcome + ", " + retained.Reason + ").");
                model.MemoryContextDetail.Should().BeEmpty();
                model.MemoryContextSelection.Should().BeEmpty();
                f.Count("reviewed_memory").Should().Be(1);
                f.Count("host_questions").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
                (await f.Tasks.ReadIncompleteAsync(100, f.Token)).Should().BeEmpty(
                    "each private source read and the retained conversation must have a confirmed terminal receipt");
                if (adapter is not null)
                {
                    adapter.Calls.Should().Be(1);
                    using var wire = JsonDocument.Parse(adapter.Wire!);
                    wire.RootElement.GetProperty("ToolMode").GetInt32().Should().Be((int)ModelToolMode.None);
                    wire.RootElement.GetProperty("Tools").GetArrayLength().Should().Be(0);
                    var evidence = wire.RootElement.GetProperty("Evidence").EnumerateArray().Single();
                    evidence.GetProperty("Disclosure").GetInt32().Should().Be((int)ModelEvidenceDisclosure.LocalOnly);
                    evidence.GetProperty("Content").GetString().Should().Contain("private reviewed session decision");
                }
                await confirm();
                f.Count("conversation_messages").Should().Be(1, "consumed consent cannot submit again");
                await hosted.ClickHostedMemoryAsync(panel, "CloseMemories");
                model.MemoryContextOutcome.Should().BeEmpty();
                model.MemoryContextRequest.Should().BeEmpty();
            }
            finally { hosted.Shell.Close(); }
        });
    }

    [Theory]
    [InlineData("disable", false)]
    [InlineData("forget", false)]
    [InlineData("cancel", false)]
    [InlineData("close", false)]
    [InlineData("disable", true)]
    [InlineData("forget", true)]
    [InlineData("cancel", true)]
    [InlineData("close", true)]
    public async Task NativeMemoryContextRevocationSuppressesNonCooperativeLateAnswerThroughCanonicalLifecycle(string revoke, bool deviceProfile)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var pending = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
            var adapter = new MemoryAnswerAdapter { Pending = pending.Task };
            await using var composition = new Composition(f, adapter: adapter, memoryContext: true);
            var model = composition.Model;
            await PrepareMemoryContext(model, deviceProfile);
            await using var hosted = new HostedMemoryFixture();
            await hosted.OpenMemoryChatAsync(model);
            try
            {
                var panel = await hosted.OpenSavedMemoryPanelAsync(deviceProfile);
                var source = model.MemoryRecords.Single();
                await hosted.OpenSavedMemoryAnswerReviewAsync(panel, source, "Answer this reviewed fact.");
                model.CanConfirmMemoryContext.Should().BeTrue(model.ConversationStatus);
                var confirmation = hosted.ClickHostedMemoryAsync(panel, "ConfirmQuestion");
                (await Task.WhenAny(adapter.Entered.Task, confirmation).WaitAsync(f.Token)).Should()
                    .BeSameAs(adapter.Entered.Task, model.ConversationStatus);
                var target = model.SelectedSessionRecord!;
                var running = await composition.Conversation.ReadRunningConversationAsync(target, static () => true, f.Token);
                running!.Phase.Should().Be(ConversationExecutionPhase.Running);
                if (revoke is "disable" or "forget")
                {
                    var command = new Kora.Core.Commands.MemoryCommand(revoke is "disable"
                        ? Kora.Core.Commands.MemoryCommandOperation.Disable : Kora.Core.Commands.MemoryCommandOperation.Forget,
                        target.Authority.SessionId.Value, source.Id, source.Revision);
                    if (deviceProfile)
                    {
                        await composition.Memories.ExecuteDeviceProfileAsync(command,
                            RequestOrigin.LocalUi, static () => true, f.Token);
                    }
                    else
                    {
                        await composition.Memories.ExecuteAsync(command,
                            RequestOrigin.LocalUi, static () => true, f.Token);
                    }
                }
                else if (revoke is "cancel") { model.CancelMemoryContext(); }
                else { hosted.Shell.Close(); }
                await confirmation;
                model.MemoryContextDetail.Should().BeEmpty();
                model.MemoryContextOutcome.Should().NotContain("Answer from reviewed session fact.");
                var retained = (await f.Store.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Token)).Messages.Single();
                retained.AssistantResponse.Should().BeNull();
                retained.SubmittedContext.Should().BeNull("revoked and noncooperative late work cannot retain handoff metadata");
                retained.Outcome.Should().BeNull("caller/source revocation retains an unconfirmed dispatch, not fake success");
                composition.Turns.IsQuiescent.Should().BeFalse();
                pending.SetResult(new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate,
                    new("late answer must not appear", null)));
                await composition.Turns.WaitForQuiescenceAsync(f.Token);
                (await f.Store.ReadConversationMessageAsync(target.Authority.SessionId, retained.Request.RequestId, f.Token))
                    .AssistantResponse.Should().BeNull();
                composition.Turns.IsQuiescent.Should().BeTrue();
                (await f.Tasks.ReadIncompleteAsync(100, f.Token)).Should().OnlyContain(task =>
                    task.Request == retained.Request && task.State == HostTaskState.DispatchRecorded,
                    "revoked conversation dispatch stays unconfirmed, but private source-read tasks must close");
                model.MemoryContextOutcome.Should().NotContain("late answer");
                Dispatcher.UIThread.RunJobs();
            }
            finally
            {
                pending.TrySetResult(new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("late answer", null)));
            }
        });
    }

    [Fact]
    public async Task NativeMemoryContextCanonicalCancellationWaitsForQuiescenceAndRetainsTruthfulCancelledTerminal()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var pending = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
            var adapter = new MemoryAnswerAdapter { Pending = pending.Task };
            await using var composition = new Composition(f, adapter: adapter, memoryContext: true);
            var model = composition.Model;
            await PrepareMemoryContext(model);
            await using var hosted = new HostedMemoryFixture();
            await hosted.OpenMemoryChatAsync(model);
            try
            {
                var panel = await hosted.OpenSavedMemoryPanelAsync();
                await hosted.OpenSavedMemoryAnswerReviewAsync(panel, model.MemoryRecords.Single(), "Question to cancel.");
                model.CanConfirmMemoryContext.Should().BeTrue(model.ConversationStatus);
                var confirmation = hosted.ClickHostedMemoryAsync(panel, "ConfirmQuestion");
                (await Task.WhenAny(adapter.Entered.Task, confirmation).WaitAsync(f.Token)).Should()
                    .BeSameAs(adapter.Entered.Task, model.ConversationStatus);
                var target = model.SelectedSessionRecord!;
                var running = await composition.Conversation.ReadRunningConversationAsync(target, static () => true, f.Token);
                running!.Phase.Should().Be(ConversationExecutionPhase.Running);
                await model.RefreshRunningConversationAsync();
                var stop = hosted.FindHostedMemoryButton(hosted.Chat, "StopLocalAnswer");
                stop.IsEffectivelyVisible.Should().BeTrue();
                stop.IsEffectivelyEnabled.Should().BeTrue();
                stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await hosted.Chat.CancellationOperation;
                var stopping = await composition.Conversation.ReadRunningConversationAsync(target, static () => true, f.Token);
                stopping!.Target.Should().Be(running.Target);
                stopping.Phase.Should().Be(ConversationExecutionPhase.Cancelling);
                confirmation.IsCompleted.Should().BeFalse("accepted cancellation must join the noncooperative provider");
                composition.Turns.IsQuiescent.Should().BeFalse();
                pending.SetResult(new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("late forbidden answer", null)));
                await confirmation;
                composition.Turns.IsQuiescent.Should().BeTrue();
                var retained = (await f.Store.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Token)).Messages.Single();
                retained.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
                retained.Reason.Should().Be(ModelTurnReason.CallerCancelled);
                retained.AssistantResponse.Should().BeNull();
                model.MemoryContextOutcome.Should().Be("Kora didn't answer (Cancelled, CallerCancelled).").And.NotContain("late forbidden");
                (await f.Tasks.ReadIncompleteAsync(100, f.Token)).Should().BeEmpty();
            }
            finally
            {
                pending.TrySetResult(new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("late answer", null)));
            }
        });
    }

    [Theory]
    [InlineData("forget")]
    [InlineData("permission")]
    public async Task NativeMemoryContextQueuedReviewCannotSurviveSourceOrPermissionChangeAndDefaultSendStillExcludesMemory(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new MemoryAnswerAdapter();
            await using var composition = new Composition(f, adapter: adapter, memoryContext: true);
            var model = composition.Model;
            await PrepareMemoryContext(model);
            await using var hosted = new HostedMemoryFixture();
            await hosted.OpenMemoryChatAsync(model);
            try
            {
                var panel = await hosted.OpenSavedMemoryPanelAsync();
                var source = model.MemoryRecords.Single();
                await hosted.OpenSavedMemoryAnswerReviewAsync(panel, source, "Question.");
                model.CanConfirmMemoryContext.Should().BeTrue(model.ConversationStatus);
                var confirm = model.CaptureChatMemoryAnswer();
                var session = model.SelectedSessionRecord!.Authority.SessionId;
                if (change is "forget")
                {
                    await composition.Memories.ExecuteAsync(new(Kora.Core.Commands.MemoryCommandOperation.Forget,
                        session.Value, source.Id, source.Revision), RequestOrigin.LocalUi, static () => true, f.Token);
                }
                else
                {
                    composition.Access.CanControl = false;
                    composition.Access.ControlRevision++;
                    model.CanConfirmMemoryContext.Should().BeFalse();
                    composition.Access.CanControl = true;
                }
                model.MemoryContextDetail.Should().BeEmpty();
                model.CanConfirmMemoryContext.Should().BeFalse();
                await confirm();
                f.Count("conversation_messages").Should().Be(0);
                adapter.Calls.Should().Be(0);
                model.ComposerBody = "Ordinary new question.";
                await model.SubmitConversationAsync();
                adapter.Calls.Should().Be(1);
                using var wire = JsonDocument.Parse(adapter.Wire!);
                wire.RootElement.GetProperty("Evidence").GetArrayLength().Should().Be(0);
            }
            finally { hosted.Shell.Close(); }
        });
    }

    [Fact]
    public async Task AccountQuestionReviewsOnlyChosenMemoriesAndRetiresEditedOrExpiredConsent()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new MemoryAnswerAdapter();
            new LocalProviderProfilePreferences(f.Paths).Save(new(ProviderService.Local, [HandoffCatalogue.Local]));
            await using var composition = new Composition(f, adapter: adapter, memoryContext: true,
                localRequestCatalogue: new HandoffCatalogue(f));
            var model = composition.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "Keep this unrelated draft";
            await using var hosted = new HostedMemoryFixture();
            await hosted.OpenMemoryChatAsync(model);
            var panel = await hosted.OpenSavedMemoryPanelAsync(account: true);
            const string first = "Use only metric units";
            const string second = "Prefer concise examples";
            const string excluded = "Unselected private value";
            foreach (var (category, value) in new[] { (MemoryContentClass.Decision, first),
                (MemoryContentClass.ResponsePreference, second), (MemoryContentClass.ExplicitFact, excluded) })
            {
                await ProposeAccountMemoryAsync(hosted, panel, category, value);
                await hosted.ClickHostedMemoryAsync(panel, "AcceptAccountMemory");
                await hosted.ClickHostedMemoryAsync(panel, "SaveAccountMemory");
            }
            await hosted.PressHostedMemoryAsync(panel, "AskAccountMemories");
            var choices = panel.FindControl<ListBox>("AccountQuestionMemories")!;
            choices.SelectedItems!.Count.Should().Be(0);
            model.MemoryContextSelection.Should().BeEmpty();
            model.InspectedMemoryText.Should().BeEmpty();
            panel.FindControl<Button>("SelectMemories")!.IsEffectivelyVisible.Should().BeFalse();
            choices.SelectedItems.Add(choices.Items[0]);
            choices.SelectedItems.Add(choices.Items[1]);
            var input = panel.FindControl<TextBox>("MemoryQuestion")!;
            input.Text = "What should I do?";
            await hosted.ClickHostedMemoryAsync(panel, "ReviewQuestion");
            model.CanConfirmMemoryContext.Should().BeTrue(model.ConversationStatus);
            var reader = panel.FindControl<TextBox>("AccountQuestionReview")!;
            reader.IsReadOnly.Should().BeTrue();
            reader.Text.Should().Contain("this Windows account").And.Contain("without tools")
                .And.Contain(first).And.Contain("Decision").And.Contain(second).And.Contain("ResponsePreference")
                .And.Contain("What should I do?").And.NotContain(excluded);
            foreach (var row in model.MemoryRecords)
            {
                reader.Text.Should().NotContain(row.Id.ToString("D")).And.NotContain(row.Scope.Identity.ToString("D"));
            }
            var edited = model.CaptureChatMemoryAnswer();
            input.Text = "Which two preferences apply?";
            await edited();
            reader.Text.Should().BeNullOrEmpty();
            await hosted.ClickHostedMemoryAsync(panel, "ReviewQuestion");
            model.CanConfirmMemoryContext.Should().BeTrue(model.ConversationStatus);
            var changed = model.CaptureChatMemoryAnswer();
            choices.SelectedItems.Remove(choices.Items[1]);
            await changed();
            model.CanConfirmMemoryContext.Should().BeFalse();
            choices.SelectedItems.Add(choices.Items[1]);
            await hosted.ClickHostedMemoryAsync(panel, "ReviewQuestion");
            model.CanConfirmMemoryContext.Should().BeTrue(model.ConversationStatus);
            var expired = model.CaptureChatMemoryAnswer();
            f.Time.Now = f.Time.Now.AddMinutes(2);
            await expired();
            model.CanConfirmMemoryContext.Should().BeFalse();
            model.ChatMemoryReview.Should().BeEmpty();
            f.Count("conversation_messages").Should().Be(0);
            adapter.Calls.Should().Be(0);

            await hosted.ClickHostedMemoryAsync(panel, "ReviewQuestion");
            var selected = model.MemoryContextSelection.ToArray();
            selected.Should().HaveCount(2);
            var consumed = model.CaptureChatMemoryAnswer();
            await hosted.PressHostedMemoryAsync(panel, "ConfirmQuestion");
            await consumed();
            adapter.Calls.Should().Be(1);
            using var wire = JsonDocument.Parse(adapter.Wire!);
            var evidence = wire.RootElement.GetProperty("Evidence").EnumerateArray().ToArray();
            evidence.Should().HaveCount(2);
            evidence.Select(row => row.GetProperty("Disclosure").GetInt32()).Should()
                .OnlyContain(disclosure => disclosure == (int)ModelEvidenceDisclosure.LocalOnly);
            wire.RootElement.GetProperty("Tools").GetArrayLength().Should().Be(0);
            wire.RootElement.GetProperty("ToolMode").GetInt32().Should().Be((int)ModelToolMode.None);
            var content = string.Join("\n", evidence.Select(row => row.GetProperty("Content").GetString()));
            content.Should().Contain(first).And.Contain(second).And.NotContain(excluded);
            var message = (await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token)).Messages.Single();
            message.Body.Should().Be("Which two preferences apply?");
            message.SubmittedContext!.ProfileMemorySources.Should().Equal(selected.Select(row =>
                new SubmittedProfileMemorySource(new(row.Id), new(row.Revision), new(row.Scope.Identity))));
            model.ComposerBody.Should().Be("Keep this unrelated draft");
            model.MemoryContextSelection.Should().BeEmpty();
            f.Count("conversation_messages").Should().Be(1);
        });
    }

    [Fact]
    public async Task AccountQuestionNeverTrimsAnOversizedSelectionOrCarriesItToAnotherScope()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composition = new Composition(f, memoryContext: true);
            var model = composition.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.DeviceProfileMemory = true;
            for (var index = 0; index < 17; index++)
            {
                model.MemoryDraft = $"Account fact {index}";
                await model.ProposeMemoryAsync();
                model.SelectMemory(model.MemoryRecords.Single(row => row.Review == MemoryReviewState.Proposed));
                await model.InspectMemoryAsync();
                await model.ReviewMemoryAsync(true);
                await model.AdmitMemoryAsync();
            }
            await using var hosted = new HostedMemoryFixture();
            await hosted.OpenMemoryChatAsync(model);
            var panel = await hosted.OpenSavedMemoryPanelAsync(account: true);
            await hosted.ClickHostedMemoryAsync(panel, "AskAccountMemories");
            var list = panel.FindControl<ListBox>("AccountQuestionMemories")!;
            list.Items.Count.Should().Be(17);
            var selection = list.SelectedItems!;
            foreach (var row in list.Items) { selection.Add(row); }
            panel.FindControl<TextBox>("MemoryQuestion")!.Text = "Use all selected facts.";
            selection.Count.Should().Be(17);
            model.MemoryContextSelection.Should().BeEmpty();
            panel.FindControl<Button>("ReviewQuestion")!.IsEffectivelyEnabled.Should().BeFalse();
            panel.FindControl<TextBlock>("AccountSelectionStatus")!.Text.Should().Contain("16");
            selection.RemoveAt(16);
            await hosted.ClickHostedMemoryAsync(panel, "ReviewQuestion");
            model.CanConfirmMemoryContext.Should().BeTrue(model.ConversationStatus);
            model.MemoryContextSelection.Should().HaveCount(16);
            var readback = panel.FindControl<TextBox>("AccountQuestionReview")!;
            readback.Text.Should().Contain("16 memories").And.Contain("Use all selected facts.");
            var stale = model.CaptureChatMemoryAnswer();
            await hosted.ClickHostedMemoryAsync(panel, "SessionMemories");
            await stale();
            model.MemoryContextSelection.Should().BeEmpty();
            model.ChatMemoryReview.Should().BeEmpty();
            readback.Text.Should().BeNullOrEmpty();
            f.Count("conversation_messages").Should().Be(0);
        });
    }

    private static async Task PrepareMemoryContext(SessionsViewModel model, bool deviceProfile = false)
    {
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        model.DeviceProfileMemory = deviceProfile;
        await model.ReadConversationAsync();
        model.MemoryClass = MemoryContentClass.Decision;
        model.MemoryDraft = "private reviewed session decision";
        await model.ProposeMemoryAsync();
        model.SelectMemory(model.MemoryRecords.Single());
        await model.InspectMemoryAsync();
        await model.ReviewMemoryAsync(true);
        await model.AdmitMemoryAsync();
        await model.ListMemoriesAsync();
        model.MemoryRecords.Single().Retention.Should().Be(MemoryRetentionState.Enabled);
    }

    private sealed class MemoryAnswerAdapter : IModelTurnAdapter
    {
        internal int Calls { get; private set; }
        internal byte[]? Wire { get; private set; }
        internal Task<ModelProviderReply>? Pending { get; init; }
        internal Func<Task<ModelProviderReply>>? Next { get; set; }
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            CancellationToken token)
        {
            Calls++;
            Wire = context.ToArray();
            Entered.TrySetResult();
            if (Next is { } next) { return await next(); }
            return Pending is { } pending ? await pending
                : new(ModelTurnOutcome.Succeeded, provenance.Selection, new("Answer from reviewed session fact.", null));
        }
    }
}
