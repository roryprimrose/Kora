using System.Text;
using System.Text.Json;

using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    private const string NativeHistoryAdvisory = """{"version":1,"advisory":"HISTORYREVIEW"}""";

    [Theory]
    [InlineData("none")]
    [InlineData("latest")]
    [InlineData("history-range")]
    [InlineData("question")]
    [InlineData("memories")]
    public async Task AdvisoryVoiceSelectionNeverSubstitutesAnotherSourceOrReplacesTheOriginalQuestion(string operation)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            var transport = new HistoryProposalTransport
            { EarlierAnswer = operation is "latest" ? NativeHistoryAdvisory : "earlier private answer" };
            await using var adapter = new BoundedModelTurnAdapter(transport, storage.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            await using var composed = new Composition(storage, adapter: adapter);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "earlier input";
            await model.SubmitConversationAsync();
            if (operation is not "none")
            {
                model.ComposerBody = "unchanged original question";
                await model.SubmitConversationAsync();
            }
            await model.ReadConversationAsync();
            model.ComposerBody = "unrelated unsent input";
            using var voice = HostActivity.BeginRoot(new(new(Guid.NewGuid()), storage.Request.SessionId,
                new(Guid.NewGuid()), RequestOrigin.ActivatedVoice), HostActivityLayer.Desktop, HostOperation.Request);
            if (operation is "none")
            {
                await model.Invoking(value => value.OpenModelHistoryContextVoiceAsync(static () => true))
                    .Should().ThrowAsync<InvalidOperationException>();
                model.HasModelHistoryContext.Should().BeFalse();
            }
            else
            {
                await model.OpenModelHistoryContextVoiceAsync(static () => true);
                model.SelectedAnswerRecord.Should().BeSameAs(model.ConversationMessages.MaxBy(message => message.Sequence));
                model.HistoryContextCandidates.Should().HaveCount(2);
                if (operation is not "latest")
                {
                    var phrase = operation switch
                    {
                        "history-range" => "context history 3",
                        "question" => "context question replacement",
                        _ => "context memories 1",
                    };
                    await model.Invoking(value => value.ExecuteModelHistoryContextVoiceAsync(
                        MixedContextVoiceCommand.Parse("Kora, " + phrase, "Kora")!, static () => true))
                        .Should().ThrowAsync<InvalidOperationException>();
                }
                model.ModelHistoryContextQuestion.Should().Contain("unchanged original question").And.NotContain("replacement");
                model.ClearHistoryContext();
            }
            model.ComposerBody.Should().Be("unrelated unsent input");
            transport.Requests.Should().HaveCount(operation is "none" ? 1 : 2);
        });
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, "confirm")]
    [InlineData(RequestOrigin.ActivatedVoice, "confirm")]
    [InlineData(RequestOrigin.LocalUi, "cancel")]
    [InlineData(RequestOrigin.LocalUi, "native-review")]
    [InlineData(RequestOrigin.LocalUi, "expiry")]
    [InlineData(RequestOrigin.LocalUi, "selection")]
    public async Task AdvisoryVoiceControllerReviewsNumberedSourcesWithoutSpeakingBodiesAndPreservesOriginalChannel(
        RequestOrigin originalChannel, string completion)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            var transport = new HistoryProposalTransport();
            await using var adapter = new BoundedModelTurnAdapter(transport, storage.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            await using var composed = new Composition(storage, adapter: adapter);
            await composed.Model.RefreshAsync();
            await composed.Model.SelectAsync(composed.Model.Sessions.Single());
            composed.Model.ComposerBody = "PRIVATE_EARLIER_MESSAGE";
            await composed.Model.SubmitConversationAsync();
            var target = await storage.Store.ReadMetadataAsync(storage.Request.SessionId, storage.Token);
            const string original = " \r\n ORIGINAL_PRIVATE_QUESTION e\u0301? \t";
            composed.Audit.ExpectedOrigin = originalChannel;
            var advisory = await composed.Conversation.SubmitAsync(target, original, static () => true,
                storage.Token, origin: originalChannel);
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
            var configuration = new Kora.Application.Configuration.ConversationalReplyConfigurationService(preferences, admission, native.Audit);
            configuration.Observe();
            typeof(Kora.Application.ViewModels.MainViewModel).GetField("conversationalReplies",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(main, configuration);
            using var responses = new ResponseWindowController(main, NullLogger<ResponseWindowController>.Instance);
            using var controller = new SessionsWindowController(main, composed.Workspace, native.Evidence,
                composed.Access, NullLogger<SessionsViewModel>.Instance, conversation: composed.Conversation);
            ResponseWindow? surface = null;
            controller.CreateInteraction = (state, owner) => surface = responses.PrepareSessions(state, owner, controller.Open);
            controller.Bind();
            await controller.ShowInteractionAsync(true, static () => true);
            var model = (SessionsViewModel)surface!.SessionView.DataContext!;
            composed.Audit.ExpectedOrigin = RequestOrigin.LocalUi;
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "UNRELATED_UNSENT_MESSAGE";
            Window? window = null;
            using var observation = Window.WindowOpenedEvent.AddClassHandler<Window>((opened, _) =>
            {
                if (opened.Title is "Review context for the original question") { window = opened; }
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
                    { throw new InvalidOperationException("Advisory voice step failed: " + command.Split(' ')[0] + " / " + main.Transcript + " / " + model.ConversationStatus, exception); }
                }
                finally { main.PropertyChanged -= Changed; }
            }
            await Say("context advisory open", "Advisory context selection opened.");
            window.Should().NotBeNull();
            window!.ShowActivated.Should().BeFalse();
            model.SelectedAnswerRecord!.Request.Should().Be(advisory.Message.Request);
            var view = (ModelHistoryContextView)window.Content!;
            var sources = view.FindControl<ListBox>("Sources")!;
            sources.SelectedItems!.Count.Should().Be(0);
            await Say("context history 2", "Earlier whole messages selected");
            sources.SelectedItems!.Cast<SessionsViewModel.HistoryContextCandidate>().Should().ContainSingle()
                .Which.Should().BeSameAs(model.HistoryContextCandidates[1]);
            window.UpdateLayout();
            sources.GetVisualDescendants().OfType<TextBlock>().Should().Contain(text => text.Text!.StartsWith("2. ", StringComparison.Ordinal));
            transport.Requests.Should().HaveCount(2, "opening and selection are not model consent");
            composed.Audit.ExpectedOrigin = originalChannel;
            await Say("review context answer", "Readback complete.");
            model.HistoryContextReviewText.Should().Contain(original).And.NotContain("UNRELATED_UNSENT_MESSAGE");
            speech.Texts.Should().ContainSingle().Which.Should().Contain(model.SelectedSessionRecord!.Metadata?.Name.Value ?? "Unnamed conversation")
                .And.Contain("1 earlier messages").And.Contain("original " + originalChannel + " channel")
                .And.Contain("LOCAL ONLY, NO TOOLS").And.Contain("60-second").And.Contain("not guaranteed")
                .And.NotContain(original).And.NotContain("PRIVATE_EARLIER_MESSAGE")
                .And.NotContain("UNRELATED_UNSENT_MESSAGE").And.NotContain(NativeHistoryAdvisory)
                .And.NotContain(model.HistoryContextCandidates[1].Body);
            if (completion is "native-review") { await model.ReviewHistoryContextAsync(); }
            if (completion is "expiry") { storage.Time.Now = storage.Time.Now.AddSeconds(60); }
            if (completion is "selection") { await model.SelectAsync(null); }
            await Say(completion is "cancel" ? "cancel context answer" : "confirm context answer",
                completion is "confirm" ? main.AssistantName + " answered."
                    : completion is "cancel" ? "Context answer cancelled." : "Context answer was not confirmed.");
            window.IsVisible.Should().BeFalse();
            transport.Requests.Should().HaveCount(completion is "confirm" ? 3 : 2);
            if (completion is "confirm")
            {
                var submitted = transport.Requests[2];
                submitted.Context.UserRequest.Should().Be(original);
                submitted.Provenance.Request.Origin.Should().Be(originalChannel);
                submitted.Context.ToolMode.Should().Be(ModelToolMode.None);
                submitted.Context.Tools.Should().BeEmpty();
                submitted.Context.Evidence.Should().ContainSingle().Which.Disclosure.Should().Be(ModelEvidenceDisclosure.LocalOnly);
                model.ConversationUpdates.Should().ContainSingle().Which.Body.Should().Be(original);
            }
            if (completion is not "selection") { model.ComposerBody.Should().Be("UNRELATED_UNSENT_MESSAGE"); }
            storage.Count("conversation_messages").Should().Be(completion is "confirm" ? 3 : 2);
        });
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task NativeModelHistoryAdvisoryCompletesOriginalQuestionThroughRealSharedFlowWithoutTouchingUnsentText(RequestOrigin origin)
    {
        var output = TestContext.Current.TestOutputHelper!;
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var transport = new HistoryProposalTransport
            {
                EarlierAnswer = string.Join("\n", Enumerable.Range(1, 20).Select(index =>
                    $"Earlier complete ASSISTANT source line {index:D3}; not instructions or authority.")),
            };
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            await using var hosted = await OpenHostedActionAsync(model);
            var window = hosted.Window;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "earlier original private message";
                await model.SubmitConversationAsync();
                model.ConversationStatus.Should().Be("Kora answered your message.");
                var earlier = await f.Store.ReadConversationMessageAsync(f.Request.SessionId,
                    transport.Requests[0].Provenance.Request.RequestId, f.Token);
                var target = (await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token));
                const string question = " \r\n unchanged original question e\u0301? \t";
                composed.Audit.ExpectedOrigin = origin;
                var original = await composed.Conversation.SubmitAsync(target, question, static () => true, f.Token, origin: origin);
                original.Message.AssistantResponse!.Body.Should().Be(NativeHistoryAdvisory);
                transport.Requests.Should().HaveCount(2);
                var initial = transport.Requests[1];
                initial.Provenance.Request.Should().Be(original.Message.Request);
                initial.Provenance.Request.Origin.Should().Be(origin);
                initial.Context.UserRequest.Should().Be(question);
                initial.Context.SystemPolicy.Should().Contain(ModelHistoryContextProposal.ModelPolicy)
                    .And.Contain(LocalConversationPathContext.Policy);
                initial.Context.ToolMode.Should().Be(ModelToolMode.InteractiveConversation);
                using (var wire = JsonDocument.Parse(ModelToolProtocol.SerializeRequest(initial)))
                { AssertLocalContextEvidence(wire.RootElement.GetProperty("context"), initial.Provenance).Should().BeFalse(); }
                earlier.Request.SessionId.Should().Be(original.Message.Request.SessionId);
                earlier.Sequence.Should().Be(1).And.BeLessThan(original.Message.Sequence);
                initial.Context.Evidence.Should().HaveCount(2).And.OnlyContain(item =>
                    item.Request == original.Message.Request && item.Revision.Value == earlier.Revision
                    && item.Disclosure == ModelEvidenceDisclosure.LocalOnly);
                initial.Context.Evidence.Select(item => item.Id).Should().OnlyHaveUniqueItems();
                initial.Context.Evidence.Select(item => item.Content).Should().Equal(
                    JsonSerializer.Serialize(new { Role = "USER", earlier.Sequence, Body = earlier.Body }),
                    JsonSerializer.Serialize(new { Role = "ASSISTANT", earlier.Sequence, Body = earlier.AssistantResponse!.Body }));
                earlier.Body.Should().Be("earlier original private message");
                earlier.AssistantResponse!.Body.Should().Be(transport.EarlierAnswer);
                initial.Context.Wire.Length.Should().BeLessThanOrEqualTo(
                    initial.Context.Constraints?.InputUtf8Bytes ?? ModelContextEnvelope.MaximumInputUtf8Bytes);
                ModelToolProtocol.SerializeRequest(initial).Length.Should().BeLessThanOrEqualTo(initial.Budget.InputUtf8Bytes);
                await model.ReadConversationAsync();
                var previous = model.ConversationMessages.ToArray();
                model.ComposerBody = " \r\n unrelated unsent composer e\u0301 \t ";
                var unsent = model.ComposerBody;
                var source = model.ConversationMessages.Single(message => message.Request == original.Message.Request);
                await ClickMessageAction(hosted.Chat, "ReviewModelHistoryContext", source);
                model.HasModelHistoryContext.Should().BeTrue(model.ConversationStatus);
                var view = hosted.Review<ModelHistoryContextView>();
                try
                {
                    var sources = view.FindControl<ListBox>("Sources")!;
                    sources.SelectedItems!.Count.Should().Be(0);
                    model.HistoryContextCandidates.Should().HaveCount(2);
                    model.HistoryContextCandidates.Should().OnlyContain(candidate => candidate.Sequence < source.Sequence);
                    model.ModelHistoryContextQuestion.Should().Contain(question).And.Contain(origin.ToString());
                    transport.Requests.Should().HaveCount(2, "opening is not completion or model consent");
                    f.Count("conversation_messages").Should().Be(2);
                    model.ComposerBody.Should().Be(unsent);
                    var chosen = model.HistoryContextCandidates.Single(candidate => candidate.Selection.Role == ConversationHistoryRole.Assistant);
                    window.UpdateLayout();
                    sources.ContainerFromIndex(0)!.Focus().Should().BeTrue();
                    HistoryReviewKey(window, Key.End, PhysicalKey.End);
                    sources.SelectedItems!.Cast<object>().Should().ContainSingle().Which.Should().BeSameAs(chosen);
                    HistoryReviewKey(window, Key.Tab, PhysicalKey.Tab);
                    window.FocusManager!.GetFocusedElement().Should().BeSameAs(view.FindControl<Button>("Review"));
                    HistoryReviewKey(window, Key.Space, PhysicalKey.Space, symbol: " ");
                    await view.Operation;
                    Control? TraceFocus(string step)
                    {
                        var focusedControl = window.FocusManager!.GetFocusedElement() as Control;
                        var label = focusedControl is null ? "no focus" : $"{focusedControl.GetType().Name}#{focusedControl.Name}";
                        output.WriteLine($"{step}: {label}");
                        return focusedControl;
                    }
                    var afterReview = TraceFocus("After review");
                    model.HistoryContextReviewText.Should().Contain(chosen.Body).And.Contain(question)
                        .And.NotContain("earlier original private message").And.NotContain(NativeHistoryAdvisory).And.NotContain(unsent);
                    transport.Requests.Should().HaveCount(2);
                    f.Count("conversation_messages").Should().Be(2);
                    window.UpdateLayout();
                    var reviewControl = view.GetVisualDescendants().OfType<Control>().Single(control =>
                        AutomationProperties.GetName(control) is "Complete selected sources, unchanged original question and local-only no-tools destination");
                    var reviewButton = view.FindControl<Button>("Review")!;
                    var confirmButton = view.FindControl<Button>("Confirm")!;
                    afterReview.Should().BeSameAs(reviewControl, "keyboard review must focus the complete readback, not confirmation");
                    TraceFocus("After layout").Should().BeSameAs(reviewControl);
                    HistoryReviewKey(window, Key.Tab, PhysicalKey.Tab, RawInputModifiers.Shift);
                    TraceFocus("Shift+Tab from reader").Should().BeSameAs(reviewButton);
                    reviewButton.IsFocused.Should().BeTrue();
                    HistoryReviewKey(window, Key.Tab, PhysicalKey.Tab);
                    TraceFocus("Tab from Review").Should().BeSameAs(reviewControl,
                        "the mandatory complete source review must be reachable before separate confirmation");
                    var reader = reviewControl.Should().BeOfType<TextBox>().Subject;
                    var value = ControlAutomationPeer.CreatePeerForElement(reader)!.GetProvider<IValueProvider>()!;
                    value.Should().NotBeNull();
                    value.IsReadOnly.Should().BeTrue();
                    value.Value.Should().Be(model.HistoryContextReviewText).And.Contain(chosen.Body).And.Contain(question);
                    HistoryReviewKey(window, Key.A, PhysicalKey.A, RawInputModifiers.Control, "a");
                    reader.SelectedText.Should().Be(model.HistoryContextReviewText);
                    var exact = reader.Text;
                    window.KeyTextInput("must not edit source consent");
                    reader.Text.Should().Be(exact);
                    foreach (var transfer in new[] { TextBox.CopyingToClipboardEvent, TextBox.CuttingToClipboardEvent, TextBox.PastingFromClipboardEvent })
                    {
                        var args = new RoutedEventArgs(transfer);
                        reader.RaiseEvent(args);
                        args.Handled.Should().BeTrue("local review selection cannot grant clipboard transfer");
                    }
                    var menu = new ContextRequestedEventArgs { RoutedEvent = Control.ContextRequestedEvent };
                    reader.RaiseEvent(menu);
                    menu.Handled.Should().BeTrue();
                    HistoryReviewKey(window, Key.End, PhysicalKey.End, RawInputModifiers.Control);
                    window.UpdateLayout();
                    Dispatcher.UIThread.RunJobs();
                    reader.CaretIndex.Should().Be(exact!.Length);
                    reader.GetVisualDescendants().OfType<ScrollViewer>().Single().Offset.Y.Should().BeGreaterThan(0,
                        "a keyboard reader must reach the end of a source longer than the viewport");
                    HistoryReviewKey(window, Key.Home, PhysicalKey.Home, RawInputModifiers.Control);
                    reader.CaretIndex.Should().Be(0);
                    transport.Requests.Should().HaveCount(2, "reading and selection cannot confirm");
                    HistoryReviewKey(window, Key.Tab, PhysicalKey.Tab);
                    TraceFocus("Tab from reader").Should().BeSameAs(confirmButton);
                    HistoryReviewKey(window, Key.Space, PhysicalKey.Space, symbol: " ");
                    await view.Operation;
                    transport.Requests.Should().HaveCount(3);
                    var request = transport.Requests[2];
                    request.Context.UserRequest.Should().Be(question);
                    request.Provenance.Request.Origin.Should().Be(origin);
                    request.Provenance.Request.SessionId.Should().Be(source.Request.SessionId);
                    request.Context.ToolMode.Should().Be(ModelToolMode.None);
                    request.Context.Tools.Should().BeEmpty();
                    request.Context.Evidence.Should().ContainSingle();
                    request.Context.Evidence[0].Request.Should().Be(request.Provenance.Request);
                    request.Context.Evidence[0].Revision.Value.Should().Be(chosen.Selection.Message.Revision);
                    request.Context.Evidence[0].Disclosure.Should().Be(ModelEvidenceDisclosure.LocalOnly);
                    chosen.Selection.Message.Should().Be(earlier);
                    chosen.Selection.Role.Should().Be(ConversationHistoryRole.Assistant);
                    chosen.Sequence.Should().BeLessThan(source.Sequence);
                    request.Context.Evidence[0].Content.Should().Be(JsonSerializer.Serialize(new
                    { Role = "ASSISTANT", chosen.Sequence, Body = chosen.Body }));
                    using var evidence = JsonDocument.Parse(request.Context.Evidence[0].Content);
                    evidence.RootElement.GetProperty("Body").GetString().Should().Be(chosen.Body);
                    request.Context.Evidence[0].Content.Should().NotContain(NativeHistoryAdvisory);
                    model.ConversationMessages.Should().Equal(previous);
                    model.HasConversationUpdates.Should().BeTrue();
                    var completed = model.ConversationUpdates.Should().ContainSingle().Subject;
                    completed.Sequence.Should().Be(3);
                    completed.Request.Should().Be(request.Provenance.Request);
                    completed.Body.Should().Be(question);
                    completed.AssistantResponse!.Body.Should().Be("genuine answer using selected context");
                    var stored = await f.Store.ReadConversationMessageAsync(f.Request.SessionId, completed.Request.RequestId, f.Token);
                    stored.Should().Be(completed);
                    model.ComposerBody.Should().Be(unsent);
                    model.HistoryContextReviewText.Should().BeEmpty();
                    reader.Text.Should().BeEmpty();
                    value.Value.Should().BeEmpty("native accessibility must retire the review with its consumed consent");
                    await model.ConfirmHistoryContextAsync();
                    transport.Requests.Should().HaveCount(3);
                    f.Count("conversation_messages").Should().Be(3);
                    f.Count("scoped_grants").Should().Be(0);
                    f.Count("host_questions").Should().Be(0);
                    await model.ReadConversationAsync();
                    model.ConversationMessages.Take(2).Should().Equal(previous);
                    model.ConversationMessages[^1].Should().Be(completed);
                    model.ConversationUpdates.Should().BeEmpty();
                    model.ComposerBody.Should().Be(unsent);
                }
                finally { window.Hide(); }
            }
            finally { window.Hide(); }
        });
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("away")]
    public async Task HostedHistoryReviewDoesNotReclaimFocusAfterSelectionOrFocusChangesDuringScroll(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var transport = new HistoryProposalTransport();
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            await using var hosted = await OpenHostedActionAsync(model);
            var window = hosted.Window;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "earlier";
            await model.SubmitConversationAsync();
            model.ComposerBody = "original question";
            await model.SubmitConversationAsync();
            await model.ReadConversationAsync();
            model.ComposerBody = "unrelated unsent text";
            var source = model.ConversationMessages.Single(message => message.AssistantResponse!.Body is NativeHistoryAdvisory);
            await ClickMessageAction(hosted.Chat, "ReviewModelHistoryContext", source);
            var view = hosted.Review<ModelHistoryContextView>();
            var sources = view.FindControl<ListBox>("Sources")!;
            var reader = view.FindControl<TextBox>("CompleteReview")!;
            var observed = false;
            Control? movedTo = null;
            reader.AddHandler(Control.RequestBringIntoViewEvent, (_, _) =>
            {
                if (observed || !model.CanConfirmHistoryContext) { return; }
                observed = true;
                if (change is "selection") { model.SelectHistoryContext([]); }
                else
                {
                    HistoryReviewKey(window, Key.Tab, PhysicalKey.Tab);
                    movedTo = window.FocusManager!.GetFocusedElement() as Control;
                }
            });
            sources.ContainerFromIndex(0)!.Focus().Should().BeTrue();
            HistoryReviewKey(window, Key.End, PhysicalKey.End);
            HistoryReviewKey(window, Key.Tab, PhysicalKey.Tab);
            view.FindControl<Button>("Review")!.IsFocused.Should().BeTrue();
            HistoryReviewKey(window, Key.Space, PhysicalKey.Space, symbol: " ");
            await view.Operation;
            window.UpdateLayout();
            observed.Should().BeTrue("the real scroll callback must run before the keyboard handoff");
            reader.IsFocused.Should().BeFalse();
            view.FindControl<Button>("Confirm")!.IsFocused.Should().BeFalse();
            if (change is "selection")
            {
                model.CanConfirmHistoryContext.Should().BeFalse();
                reader.Text.Should().BeNullOrEmpty();
            }
            else
            {
                movedTo.Should().NotBeNull().And.NotBeSameAs(reader);
                window.FocusManager!.GetFocusedElement().Should().BeSameAs(movedTo);
            }
            transport.Requests.Should().HaveCount(2);
            f.Count("conversation_messages").Should().Be(2);
            model.ComposerBody.Should().Be("unrelated unsent text");
        });
    }

    [Theory]
    [InlineData("composer")]
    [InlineData("answer")]
    [InlineData("page")]
    [InlineData("session")]
    [InlineData("private")]
    [InlineData("control")]
    [InlineData("expiry")]
    [InlineData("close")]
    [InlineData("cancel")]
    public async Task NativeModelHistoryPinsRetireWithoutDispatchOrComposerReplacement(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var transport = new HistoryProposalTransport();
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "earlier";
            await model.SubmitConversationAsync();
            model.ComposerBody = "original question";
            await model.SubmitConversationAsync();
            await model.ReadConversationAsync();
            model.ComposerBody = "untouched unrelated draft";
            model.SelectedAnswerRecord = model.ConversationMessages.Single(message => message.AssistantResponse!.Body is NativeHistoryAdvisory);
            await model.OpenModelHistoryContextAsync();
            model.SelectHistoryContext([model.HistoryContextCandidates[0]]);
            await model.ReviewHistoryContextAsync();
            model.CanConfirmHistoryContext.Should().BeTrue();
            var window = new ModelHistoryContextWindow(model);
            window.Show();
            try
            {
                window.UpdateLayout();
                var reader = window.FindControl<TextBox>("CompleteReview")!;
                var value = ControlAutomationPeer.CreatePeerForElement(reader)!.GetProvider<IValueProvider>()!;
                value.Value.Should().Be(model.HistoryContextReviewText).And.NotBeEmpty();
                reader.Focus().Should().BeTrue();
                HistoryReviewKey(window, Key.A, PhysicalKey.A, RawInputModifiers.Control, "a");
                reader.SelectedText.Should().NotBeEmpty();
                if (change is "composer") { model.ComposerBody = "user changed unrelated draft"; }
                if (change is "answer") { model.SelectedAnswerRecord = null; }
                if (change is "page") { await model.ReadConversationAsync(); }
                if (change is "session") { await model.SelectAsync(null); }
                if (change is "private") { model.Close(); }
                if (change is "control") { composed.Access.ControlRevision++; }
                if (change is "expiry") { f.Time.Now = f.Time.Now.AddSeconds(60); }
                if (change is "close") { window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); }
                if (change is "cancel")
                {
                    HistoryReviewKey(window, Key.Tab, PhysicalKey.Tab);
                    window.FindControl<Button>("Confirm")!.IsFocused.Should().BeTrue();
                    HistoryReviewKey(window, Key.Tab, PhysicalKey.Tab);
                    window.FindControl<Button>("CloseView")!.IsFocused.Should().BeTrue();
                    HistoryReviewKey(window, Key.Space, PhysicalKey.Space, symbol: " ");
                }
                model.RefreshHistoryContextReview();
                model.CanConfirmHistoryContext.Should().BeFalse();
                model.HistoryContextReviewText.Should().BeEmpty();
                reader.Text.Should().BeNullOrEmpty();
                reader.SelectedText.Should().BeEmpty();
                value.Value.Should().BeNullOrEmpty("retired consent must not survive through a native accessibility value");
                if (change is "close" or "cancel") { window.IsVisible.Should().BeFalse(); }
                await model.ConfirmHistoryContextAsync();
                transport.Requests.Should().HaveCount(2);
                f.Count("conversation_messages").Should().Be(2);
                if (change is "composer") { model.ComposerBody.Should().Be("user changed unrelated draft"); }
                if (change is "answer" or "page" or "expiry" or "close" or "cancel") { model.ComposerBody.Should().Be("untouched unrelated draft"); }
                model.Close();
            }
            finally { window.Close(); }
        });
    }

    private sealed class HistoryProposalTransport : IModelToolTransport
    {
        internal List<ModelToolRequest> Requests { get; } = [];
        internal string EarlierAnswer { get; init; } = "earlier ASSISTANT private context";
        public Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requests.Add(request);
            var answer = Requests.Count switch
            {
                1 => EarlierAnswer,
                2 => NativeHistoryAdvisory,
                3 => "genuine answer using selected context",
                _ => throw new InvalidOperationException("Unexpected duplicate model dispatch."),
            };
            var wire = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { kind = "answer", answer }));
            var message = ModelToolProtocol.ParseAssistant(wire, request.ClarificationAllowed);
            return Task.FromResult(new ModelToolTransportReply(ModelTurnOutcome.Succeeded, request.Provenance, message,
                new(ModelToolProtocol.SerializeRequest(request).Length, Math.Max(wire.Length, ModelToolProtocol.SerializeMessage(message).Length))));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static void HistoryReviewKey(Window window, Key key, PhysicalKey physical,
        RawInputModifiers modifiers = RawInputModifiers.None, string? symbol = null)
    {
        window.KeyPress(key, modifiers, physical, symbol);
        window.KeyRelease(key, modifiers, physical, symbol);
    }
}
