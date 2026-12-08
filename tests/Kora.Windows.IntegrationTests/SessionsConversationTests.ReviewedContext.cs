using System.Text.Json;

using Avalonia.Controls;
using Avalonia.Interactivity;

using AwesomeAssertions;

using Kora.Application.Definitions;
using Kora.Core.Artifacts;
using Kora.Core.Dependencies;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MixedContextVoiceControllerUsesNumberedPrivateSourcesAndOnlyConfirmsItsSpokenReview(bool replaceNatively)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            var source = new NativeInstructionSource();
            var revisions = new InstructionRevisionCatalogue(storage.Paths);
            var snapshot = source.Snapshot!;
            var catalogue = new ArtifactCatalogue(revisions.Reconcile(
                [snapshot.Document.Definition with { OwnedInstructionRevision = snapshot.Revision }]));
            Kora.Application.Hosting.ScopedInstructionUseBroker? broker = null;
            var adapter = new MemoryAnswerAdapter();
            await using var composed = new Composition(storage, adapter: adapter, memoryContext: true,
                instructionFactory: access => broker = new(catalogue, revisions, source, storage.Store, access, storage.Time));
            await PrepareMemoryContext(composed.Model);
            composed.Model.ComposerBody = "EARLIER_PRIVATE_BODY";
            await composed.Model.SubmitConversationAsync();
            using var native = new Kora.NativeUxFixture.NativeUxFixtureSession(Path.GetFullPath("."), syntheticVoice: true);
            var speech = new SkillReadSpeech();
            native.SpeechOverride = speech;
            await native.InitializeAsync();
            var main = native.Main;
            main.BindVoiceOwnershipGate(static () => true);
            main.BindClipboardOwnershipGate(static () => true);
            await main.SetVoiceConsentAsync(true);
            await main.BeginPushToTalkAsync();
            await main.EndPushToTalkAsync();
            var preferences = new Kora.Application.Configuration.LocalConversationalReplyPreferences(native);
            preferences.BeginWrite();
            preferences.Save(false);
            preferences.ConfirmWrite();
            await using var admission = new Kora.Application.Voice.AudioControlAdmission(native.Interactions,
                native.Interactions, new(native.Tasks));
            var configuration = new Kora.Application.Configuration.ConversationalReplyConfigurationService(
                preferences, admission, native.Audit);
            configuration.Observe();
            typeof(Kora.Application.ViewModels.MainViewModel).GetField("conversationalReplies",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(main, configuration);
            using var responses = new ResponseWindowController(main,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<ResponseWindowController>.Instance);
            using var controller = new SessionsWindowController(main, composed.Workspace, native.Evidence,
                composed.Access, Microsoft.Extensions.Logging.Abstractions.NullLogger<SessionsViewModel>.Instance,
                memories: composed.Memories, conversation: composed.Conversation, instructionUse: broker);
            ResponseWindow? surface = null;
            controller.CreateInteraction = (state, owner) => surface = responses.PrepareSessions(state, owner, controller.Open);
            controller.Bind();
            await controller.ShowInteractionAsync(true, static () => true);
            var model = (SessionsViewModel)surface!.SessionView.DataContext!;
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            const string question = "PRIVATE_NEW_QUESTION";
            model.ComposerBody = question;
            Window? window = null;
            using var observation = Window.WindowOpenedEvent.AddClassHandler<Window>((opened, _) =>
            {
                if (string.Equals(opened.Title, "Review one mixed-context answer", StringComparison.Ordinal)) { window = opened; }
            });
            async Task Say(string command, string expected)
            {
                var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                {
                    if (string.Equals(args.PropertyName, nameof(main.Transcript), StringComparison.Ordinal)
                        && main.Transcript.StartsWith(expected, StringComparison.Ordinal))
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
                    { throw new InvalidOperationException("Voice context step failed: " + command.Split(' ')[0] + " / " + main.Transcript + " / " + model.ConversationStatus, exception); }
                }
                finally { main.PropertyChanged -= Changed; }
            }
            composed.Audit.ExpectedOrigin = Kora.Core.Hosting.RequestOrigin.ActivatedVoice;
            await Say("context answer open", "Context selection opened.");
            window.Should().NotBeNull();
            window!.ShowActivated.Should().BeFalse();
            await model.RefreshWorkAsync();
            window.IsVisible.Should().BeTrue("equal background work metadata does not change the selected conversation");
            model.MixedBody.Should().BeEmpty("opening by voice must not copy the composer");
            var view = (ReviewedContextView)window.Content!;
            await Say("context history 1", "Whole history messages selected.");
            view.FindControl<ListBox>("MixedHistory")!.SelectedItems!.Count.Should().Be(1);
            await Say("context memories 1", "Session memories selected");
            await Say("context instruction 1", "One instruction selected.");
            await Say("context question " + question, "Question set");
            await Say("review context answer", "Readback complete.");
            model.CanConfirmMixedContext.Should().BeTrue(model.ConversationStatus);
            speech.Texts.Should().ContainSingle().Which.Should().Contain("32768").And.Contain("16 evidence items")
                .And.Contain("LOCAL ONLY, NO TOOLS").And.Contain("two-minute")
                .And.Contain("not copied into new history").And.Contain("retention")
                .And.Contain("installed and running").And.Contain("not guaranteed")
                .And.NotContain("EARLIER_PRIVATE_BODY").And.NotContain(question)
                .And.NotContain(snapshot.Document.Text).And.NotContain("private reviewed session decision");
            if (replaceNatively)
            {
                composed.Audit.ExpectedOrigin = Kora.Core.Hosting.RequestOrigin.LocalUi;
                await model.ReviewMixedContextAsync();
                composed.Audit.ExpectedOrigin = Kora.Core.Hosting.RequestOrigin.ActivatedVoice;
            }
            await Say("confirm context answer", replaceNatively ? "Context answer was not confirmed." : main.AssistantName + " answered.");
            window.IsVisible.Should().BeFalse();
            model.ComposerBody.Should().Be(question, "voice confirmation never clears an equal native composer");
            composed.Audit.ExpectedOrigin = Kora.Core.Hosting.RequestOrigin.LocalUi;
            await model.ReadConversationAsync();
            model.ConversationMessages.Should().HaveCount(replaceNatively ? 1 : 2);
            if (!replaceNatively)
            {
                var retained = model.ConversationMessages.MaxBy(message => message.Sequence)!;
                retained.Body.Should().Be(question);
                retained.Request.Origin.Should().Be(Kora.Core.Hosting.RequestOrigin.ActivatedVoice);
                using var wire = JsonDocument.Parse(adapter.Wire!);
                wire.RootElement.GetProperty("Tools").GetArrayLength().Should().Be(0);
            }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MixedContextNativeControlsReviewCompleteSourcesAndSubmitOnlyAfterSeparateConfirmation(bool qualified)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var source = new NativeInstructionSource();
            var snapshot = source.Snapshot!;
            var revisions = new InstructionRevisionCatalogue(f.Paths);
            var catalogue = new ArtifactCatalogue(revisions.Reconcile(
                [snapshot.Document.Definition with { OwnedInstructionRevision = snapshot.Revision }]));
            var adapter = new MemoryAnswerAdapter();
            await using var composition = new Composition(f, adapter: adapter, memoryContext: true,
                instructionFactory: access => new(catalogue, revisions, source, f.Store, access, f.Time));
            var model = composition.Model;
            var parent = new SessionsWindow(model);
            parent.Show();
            ReviewedContextWindow? window = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((candidate, _) =>
            {
                if (candidate is ReviewedContextWindow mixed) { window = mixed; }
            });
            try
            {
                await PrepareMemoryContext(model);
                model.ComposerBody = "Earlier original input";
                await model.SubmitConversationAsync();
                await model.ReadConversationAsync();
                var previous = model.ConversationMessages.Single();
                model.ComposerBody = "  New unchanged mixed request.\r\n  ";
                parent.FindControl<Button>("OpenMixedContext")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.Should().NotBeNull();
                var native = window!;
                var history = native.FindControl<ListBox>("MixedHistory")!;
                foreach (var row in model.MixedHistoryChoices.Reverse()) { history.SelectedItems!.Add(row); }
                native.FindControl<ListBox>("MixedMemories")!.SelectedItems!.Add(model.MixedMemoryChoices.Single());
                native.FindControl<ComboBox>("MixedInstruction")!.SelectedItem = model.MixedInstructionChoices.Single();
                model.CanReviewMixedContext.Should().BeTrue();
                var before = adapter.Calls;
                native.FindControl<Button>("ReviewMixedContext")!.Command!.Execute(null);
                await native.Operation;
                model.CanConfirmMixedContext.Should().BeTrue(model.ConversationStatus);
                model.MixedReviewText.Should().Contain(previous.Body).And.Contain(previous.AssistantResponse!.Body)
                    .And.Contain(snapshot.Document.Text).And.Contain("private reviewed session decision")
                    .And.Contain("  New unchanged mixed request.\r\n  ").And.Contain("4 / 16 evidence items");
                adapter.Calls.Should().Be(before);
                f.Count("conversation_messages").Should().Be(1);
                if (!qualified) { composition.Access.CanControl = false; composition.Access.ControlRevision++; }
                native.FindControl<Button>("ConfirmMixedContext")!.Command!.Execute(null);
                await native.Operation;
                if (qualified)
                {
                    model.MixedOutcome.Should().Be("Kora\nAnswer from reviewed session fact.");
                    adapter.Calls.Should().Be(before + 1);
                    model.ConversationMessages.Should().ContainSingle().Which.Should().BeSameAs(previous);
                    var retained = model.ConversationUpdates.Single();
                    retained.Body.Should().Be("  New unchanged mixed request.\r\n  ");
                    retained.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
                    using var wire = JsonDocument.Parse(adapter.Wire!);
                    wire.RootElement.GetProperty("Evidence").GetArrayLength().Should().Be(4);
                    wire.RootElement.GetProperty("Tools").GetArrayLength().Should().Be(0);
                    model.MixedReviewText.Should().BeEmpty();
                    await model.ConfirmMixedContextAsync();
                    adapter.Calls.Should().Be(before + 1);
                }
                else
                {
                    adapter.Calls.Should().Be(before);
                    f.Count("conversation_messages").Should().Be(1);
                    model.MixedReviewText.Should().BeEmpty();
                }
                f.Count("reviewed_memory").Should().Be(1);
                f.Count("scoped_grants").Should().Be(0);
                f.Count("host_questions").Should().Be(0);
            }
            finally { window?.Close(); parent.ClosePrivate(); }
            model.MixedBody.Should().BeEmpty();
            model.MixedOutcome.Should().BeEmpty();
        });
    }

    [Theory]
    [InlineData("input")]
    [InlineData("instruction")]
    [InlineData("memory")]
    [InlineData("cancel")]
    [InlineData("close")]
    public async Task MixedContextNativeChangesCannotReusePreviousReviewOrCopySourcesIntoHistory(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var source = new NativeInstructionSource();
            var snapshot = source.Snapshot!;
            var revisions = new InstructionRevisionCatalogue(f.Paths);
            var catalogue = new ArtifactCatalogue(revisions.Reconcile(
                [snapshot.Document.Definition with { OwnedInstructionRevision = snapshot.Revision }]));
            var adapter = new MemoryAnswerAdapter();
            await using var composition = new Composition(f, adapter: adapter, memoryContext: true,
                instructionFactory: access => new(catalogue, revisions, source, f.Store, access, f.Time));
            var model = composition.Model;
            try
            {
                await PrepareMemoryContext(model);
                model.ComposerBody = "Earlier original";
                await model.SubmitConversationAsync();
                await model.ReadConversationAsync();
                model.OpenMixedContext();
                model.SelectMixedHistory(model.MixedHistoryChoices);
                model.SelectMixedMemories(model.MixedMemoryChoices);
                model.MixedInstruction = model.MixedInstructionChoices.Single();
                model.MixedBody = "New mixed question";
                await model.ReviewMixedContextAsync();
                model.CanConfirmMixedContext.Should().BeTrue(model.ConversationStatus);
                if (change is "input") { model.MixedBody += " changed"; }
                if (change is "instruction") { OwnedUse.SwitchOff(catalogue, snapshot); }
                if (change is "memory")
                {
                    var row = model.MixedMemoryChoices.Single();
                    await composition.Memories.ExecuteAsync(new(Kora.Core.Commands.MemoryCommandOperation.Disable,
                        model.SelectedSessionRecord!.Authority.SessionId.Value, row.Id, row.Revision),
                        Kora.Core.Hosting.RequestOrigin.LocalUi, static () => true, f.Token);
                }
                if (change is "cancel") { model.CancelMixedContext(); }
                if (change is "close") { model.ClearMixedContext(); }
                await model.ConfirmMixedContextAsync();
                adapter.Calls.Should().Be(1);
                f.Count("conversation_messages").Should().Be(1);
                model.MixedReviewText.Should().BeEmpty();
            }
            finally { model.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MixedContextNativeCancellationClearsSourcesButCannotClaimQuiescenceBeforeTransportTerminates(bool close)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var source = new NativeInstructionSource();
            var snapshot = source.Snapshot!;
            var revisions = new InstructionRevisionCatalogue(f.Paths);
            var catalogue = new ArtifactCatalogue(revisions.Reconcile(
                [snapshot.Document.Definition with { OwnedInstructionRevision = snapshot.Revision }]));
            var adapter = new MemoryAnswerAdapter();
            await using var composition = new Composition(f, adapter: adapter, memoryContext: true,
                instructionFactory: access => new(catalogue, revisions, source, f.Store, access, f.Time));
            var model = composition.Model;
            try
            {
                await PrepareMemoryContext(model);
                model.ComposerBody = "Earlier original";
                await model.SubmitConversationAsync();
                await model.ReadConversationAsync();
                model.OpenMixedContext();
                model.SelectMixedHistory(model.MixedHistoryChoices);
                model.SelectMixedMemories(model.MixedMemoryChoices);
                model.MixedInstruction = model.MixedInstructionChoices.Single();
                model.MixedBody = "New mixed question";
                await model.ReviewMixedContextAsync();
                var pending = new TaskCompletionSource<Kora.Application.Dependencies.ModelProviderReply>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                // The original answer has completed; this request gets its own cancellation-ignoring transport.
                adapter.Next = async () =>
                {
                    entered.SetResult();
                    return await pending.Task;
                };
                var submission = model.ConfirmMixedContextAsync();
                (await Task.WhenAny(entered.Task, submission).WaitAsync(f.Token)).Should()
                    .BeSameAs(entered.Task, model.ConversationStatus);
                if (close) { model.ClearMixedContext(); }
                else { model.CancelMixedContext(); }
                await submission;
                model.MixedReviewText.Should().BeEmpty();
                model.MixedOutcome.Should().BeEmpty();
                composition.Turns.IsQuiescent.Should().BeFalse();
                pending.SetResult(new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate,
                    new("late mixed answer must not publish", null)));
                await composition.Turns.DisposeAsync();
                composition.Turns.IsQuiescent.Should().BeTrue();
                var messages = (await f.Store.ReadConversationPageAsync(model.SelectedSessionRecord!.Authority.SessionId,
                    null, 25, f.Token)).Messages;
                messages.Should().HaveCount(2);
                messages.Count(message => message.AssistantResponse is not null).Should().Be(1);
                messages.Should().NotContain(message => message.AssistantResponse != null
                    && message.AssistantResponse.Body.Contains("late mixed answer", StringComparison.Ordinal));
            }
            finally { model.Close(); }
        });
    }
}
