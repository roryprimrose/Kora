using Avalonia.Controls;

using AwesomeAssertions;
using Kora.Core.Storage;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Application.Dependencies;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Authorization.SessionPermission;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Kora.Application.Tools;
using Kora.Application.ViewModels;
using Kora.Core.Diagnostics;
using Kora.Core.Tools;
using Kora.NativeUxFixture;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    internal async Task RunMetadataDisclosureWindow(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            storage.Time.UseFrozenTimers = true;
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            var voice = boundary is not "native";
            await using var transport = new ExactMetadataTransport();
            await using var adapter = new BoundedModelTurnAdapter(transport, storage.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            await using var composed = new Composition(storage, adapter: boundary is "unavailable" ? null : adapter);
            if (boundary is "delivery")
            {
                // Production binds a voice-reply expectation; metadata has no reviewed task output, so the turn records its own delivery.
                composed.Conversation.BindTaskResponseOutput((_, _) =>
                    throw new InvalidOperationException("Metadata has no reviewed task output."), static () => true);
            }
            var caller = await storage.Store.ReadMetadataAsync(storage.Request.SessionId, storage.Token);
            SessionWorkspaceEntry subject;
            using (HostActivity.BeginRoot(storage.Request, HostActivityLayer.Desktop, HostOperation.Request))
            {
                caller = await composed.Workspace.RenameAsync(caller.Authority.SessionId, caller.Authority.Generation,
                    caller.Metadata!.Revision.Value, new("Caller notes"), RequestOrigin.LocalUi, storage.Token);
                subject = await composed.Workspace.CreateAsync(new("Subject notes"), RequestOrigin.LocalUi, storage.Token);
            }
            transport.Subject = subject.Authority.SessionId.Value.ToString("D");
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var native = new NativeUxFixtureSession(parent, syntheticVoice: voice);
            var speech = new SkillReadSpeech();
            native.SpeechOverride = speech;
            await native.InitializeAsync();
            var replyPreferences = new Kora.Application.Configuration.LocalConversationalReplyPreferences(native);
            replyPreferences.BeginWrite();
            replyPreferences.Save(true);
            replyPreferences.ConfirmWrite();
            await using var replyAdmission = new Kora.Application.Voice.AudioControlAdmission(native.Interactions,
                native.Interactions, new(native.Tasks));
            var replies = new Kora.Application.Configuration.ConversationalReplyConfigurationService(replyPreferences, replyAdmission, native.Audit);
            replies.Observe();
            typeof(MainViewModel).GetField("conversationalReplies",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(native.Main, replies);
            native.Main.BindVoiceOwnershipGate(static () => true);
            composed.Audit.ExpectedOrigin = voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
            if (voice)
            {
                await native.Main.SetVoiceConsentAsync(true);
                await native.Main.BeginPushToTalkAsync();
                await native.Main.EndPushToTalkAsync();
                native.Voice.IsCaptureQuiescent.Should().BeTrue();
                native.Main.BindSessionRoutingCaptureRelease(Kora.Application.Voice.HandsFreeVoiceContinuation.CaptureRelease.Preserved);
            }
            await using var controller = new SessionsWindowController(native.Main, composed.Workspace, native.Evidence,
                composed.Access, NullLogger<SessionsViewModel>.Instance, conversation: composed.Conversation);
            controller.Bind();
            var opened = new TaskCompletionSource<SessionMetadataAnswerWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var terminal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var windows = Window.WindowOpenedEvent.AddClassHandler<SessionMetadataAnswerWindow>((window, _) =>
            {
                window.Fields.Confirm.PropertyChanged += (_, args) =>
                {
                    if (args.Property == Button.IsEnabledProperty && window.Fields.Confirm.IsEnabled) { ready.TrySetResult(); }
                };
                window.Fields.Status.PropertyChanged += (_, args) =>
                {
                    if (args.Property == TextBlock.TextProperty
                        && (window.Fields.Status.Text?.StartsWith("A local model isn't available", StringComparison.Ordinal) == true
                            || window.Fields.Status.Text?.StartsWith("Caller terminal:", StringComparison.Ordinal) == true))
                    { terminal.TrySetResult(); }
                };
                opened.TrySetResult(window);
            });
            var replyReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            native.Main.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(native.Main.Transcript), StringComparison.Ordinal)
                    && native.Main.Transcript.StartsWith("Speak exactly " + SessionMetadataCommand.ConfirmPhrase, StringComparison.Ordinal))
                { replyReady.TrySetResult(); }
                if (string.Equals(args.PropertyName, nameof(native.Main.ResponseBody), StringComparison.Ordinal)
                    && native.Main.ResponseBody.StartsWith("Kora couldn't answer the question about session details.", StringComparison.Ordinal))
                { terminal.TrySetResult(); }
            };
            var command = SessionMetadataCommand.Phrase + " " + transport.Subject + " for "
                + caller.Authority.SessionId.Value.ToString("D") + ": PRIVATE_QUESTION";
            Task? typed = null;
            if (voice) { native.Voice.PublishTranscript(native.Main.AssistantName + ", " + command); }
            else
            {
                native.Main.CommandText = command;
                typed = native.Main.RunTypedCommand.ExecuteAsync();
            }
            var window = await opened.Task.WaitAsync(TimeSpan.FromSeconds(20), storage.Token);
            try
            {
                if (boundary is "native")
                {
                    await typed!;
                    transport.Calls.Should().Be(0);
                    window.Fields.Confirm.IsEnabled.Should().BeFalse();
                    window.Fields.Review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Task.WhenAny(ready.Task, terminal.Task).WaitAsync(TimeSpan.FromSeconds(20), storage.Token);
                    ready.Task.IsCompleted.Should().BeTrue(native.Main.ResponseBody);
                    window.Fields.Confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                else if (boundary is "unavailable")
                {
                    await terminal.Task.WaitAsync(TimeSpan.FromSeconds(20), storage.Token);
                }
                else
                {
                    await Task.WhenAny(replyReady.Task, terminal.Task).WaitAsync(TimeSpan.FromSeconds(20), storage.Token);
                    replyReady.Task.IsCompleted.Should().BeTrue("review should reach exact reply capture, not "
                        + window.Fields.Status.Text + " / " + native.Main.ResponseBody + " / " + native.Main.Transcript);
                    transport.Calls.Should().Be(0, "no model disclosure before the exact reply");
                    window.Fields.Preview.Text.Should().Contain("PRIVATE_QUESTION");
                    var readback = speech.Texts.Should().ContainSingle().Subject;
                    readback.Should().Contain("Subject notes").And.Contain("Caller notes")
                        .And.Contain("one LOCAL disclosure").And.Contain("expires at")
                        .And.NotContain("PRIVATE_QUESTION").And.NotContain("PRIVATE_ANSWER")
                        .And.NotContain("earliestObservedQuestionExpiry").And.NotContain(transport.Subject);
                    switch (boundary)
                    {
                        case "close": window.Close(); break;
                        case "edit": window.Fields.Question.Text = "REPLACEMENT"; break;
                        case "caller-edit": window.Fields.Caller.Text = transport.Subject; break;
                        case "subject-edit": window.Fields.Subject.Text = caller.Authority.SessionId.Value.ToString("D"); break;
                        case "privacy": native.Main.CloseForObservedPrivacyEvent("fixture", true); break;
                        case "owner": native.Main.BindVoiceOwnershipGate(static () => false); break;
                        case "capture": native.Voice.InvalidateCapture(); break;
                        case "rename":
                            using (HostActivity.BeginRoot(storage.Request, HostActivityLayer.Desktop, HostOperation.Request))
                            {
                                await composed.Workspace.RenameAsync(subject.Authority.SessionId, subject.Authority.Generation,
                                    subject.Metadata!.Revision.Value, new("Changed"), RequestOrigin.LocalUi, storage.Token);
                            }
                            break;
                        case "ledger":
                            using (HostActivity.BeginRoot(storage.Request, HostActivityLayer.Desktop, HostOperation.Request))
                            {
                                await composed.Workspace.CreateAsync(new("Unrelated"), RequestOrigin.LocalUi, storage.Token);
                            }
                            break;
                    }
                    if (native.Voice.IsListening)
                    {
                        native.Voice.PublishTranscript(boundary is "cancel" ? SessionMetadataCommand.CancelPhrase
                            : boundary is "generic" ? "yes" : SessionMetadataCommand.ConfirmPhrase);
                    }
                }
                // Join the controller's private operation without widening the production API solely for this fixture.
                var operation = (Task)typeof(SessionsWindowController).GetField("metadataOperation",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(controller)!;
                await operation.WaitAsync(TimeSpan.FromSeconds(20), storage.Token);
                Dispatcher.UIThread.RunJobs();
                Kora.Core.Conversation.ConversationMessage message;
                using (HostActivity.BeginRoot(storage.Request, HostActivityLayer.Desktop, HostOperation.Storage))
                {
                    message = (await composed.Conversation.ReadPageAsync(caller.Authority.SessionId, null, 25, storage.Token))
                        .Messages.Should().ContainSingle().Subject;
                }
                var confirmed = boundary is "confirm" or "native" or "delivery";
                storage.Count("conversation_presentation").Should().Be(boundary is "delivery" ? 1 : 0,
                    "only a bound voice reply records one delivery, and its own proof keeps the terminal confirmed");
                transport.Calls.Should().Be(confirmed ? 2 : 0);
                message.Request.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                message.AssistantResponse?.Body.Should().Be(confirmed ? "PRIVATE_ANSWER" : null);
                message.Outcome.Should().Be(boundary is "unavailable" ? ModelTurnOutcome.Unavailable
                    : confirmed ? ModelTurnOutcome.Succeeded : boundary is "cancel" or "ledger" ? ModelTurnOutcome.Denied : null);
                if (message.Outcome is null)
                {
                    native.Main.ResponseBody.Should().Contain("couldn't confirm").And.Contain("Check the conversation");
                }
                if (boundary is "unavailable")
                {
                    speech.Texts.Should().BeEmpty();
                    window.Fields.Status.Text.Should().Contain("Ollama model in Settings");
                }
                else if (voice) { speech.Texts.Should().NotContain(text => text.Contains("PRIVATE_ANSWER", StringComparison.Ordinal)); }
                native.Voice.IsCaptureQuiescent.Should().BeTrue();
                storage.Count("scoped_grants").Should().Be(0);
                (await storage.Store.ReadMetadataAsync(subject.Authority.SessionId, storage.Token)).Authority
                    .Should().Be(subject.Authority, "the passive metadata read never renews or changes the subject");
            }
            catch (TimeoutException exception)
            {
                throw new TimeoutException("Metadata fixture waiting state: " + window.Fields.Status.Text
                    + "; response=" + native.Main.ResponseBody + "; spoken=" + speech.Texts.Count
                    + "; captures=" + native.Voice.StartCalls, exception);
            }
            finally { window.Close(); }
        });
    }

    private sealed class ExactMetadataTransport : IModelToolTransport
    {
        internal string Subject { get; set; } = string.Empty;
        internal int Calls { get; private set; }
        public Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var wire = ++Calls == 1
                ? $$$"""{"kind":"toolCalls","calls":[{"callId":"metadata","capabilityId":"sessions.get","input":{"id":"{{{Subject}}}"}}]}"""
                : """{"kind":"answer","answer":"PRIVATE_ANSWER"}""";
            var message = ModelToolProtocol.ParseAssistant(System.Text.Encoding.UTF8.GetBytes(wire), context: request.Context);
            return Task.FromResult(new ModelToolTransportReply(ModelTurnOutcome.Succeeded, request.Provenance, message,
                new(ModelToolProtocol.SerializeRequest(request).Length, ModelToolProtocol.SerializeMessage(message).Length)));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task SessionMetadata_has_no_separate_submit_control_on_shared_or_management_surfaces()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            await using var composed = new Composition(storage);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            var caller = model.SelectedSessionRecord!;
            var controls = new ChatTestWindow(model);
            var shared = new SessionInteractionView { DataContext = model };
            var sharedWindow = new Window { Content = shared };
            controls.Show();
            sharedWindow.Show();
            try
            {
                model.ComposerBody = "unrelated unsent composer";
                var retention = await storage.Store.ReadRetentionAsync(caller.Authority.SessionId, storage.Token);
                controls.FindControl<Button>("ReviewSessionMetadata").Should().BeNull();
                shared.FindControl<Button>("ReviewSessionMetadata").Should().BeNull();
                model.ComposerBody.Should().Be("unrelated unsent composer");
                model.SelectedSessionRecord.Should().Be(caller);
                (await storage.Store.ReadRetentionAsync(caller.Authority.SessionId, storage.Token)).Should().Be(retention);
                storage.Count("conversation_messages").Should().Be(0);
                storage.Count("host_questions").Should().Be(0);
                storage.Count("scoped_grants").Should().Be(0);
            }

            finally
            {
                sharedWindow.Close();
                controls.ClosePrivate();
            }
        });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, false, "session")]
    [InlineData(true, false, "perpetual")]
    [InlineData(true, false, "once", true)]
    public async Task OrdinarySubmitUsesNativeExactMetadataApprovalAndPersistsDerivedAnswerWithoutRawObservation(
        bool spoken, bool approveAll, string scope = "once", bool deny = false)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            f.Time.UseFrozenTimers = true;
            f.Store.BindSessionPermissionDefault(() => approveAll ? SessionPermissionLevel.ApproveAll : SessionPermissionLevel.ReviewAll);
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            using var native = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            native.BindGate(static () => true);
            native.BindAdmissionRevision(static () => 1);
            native.BindPrivateRevision(static () => 1);
            native.BindCallObservation(static () => new(1, CallState.Clear, false, CallAwareSettings.Default));
            await using var transport = new ConversationMetadataTransport();
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            var approvals = 0;
            await using var composed = new Composition(f, adapter: adapter, metadata: tool =>
                tool.BindPresenter(async (review, generation, current, token) =>
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                        native.AskConversationAsync(review.Proposal.Request, generation, review.Spec,
                            review.Proposal.ExpiresAt, current, async state =>
                            {
                                approvals++;
                                state.IsApproval.Should().BeTrue();
                                state.Question.Spec.Text.Should().Contain("after permission");
                                var window = new QuestionWindow(state,
                                    new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance));
                                try
                                {
                                    await HeadlessSession.ShowActivatedAsync(window);
                                    await state.ReviewAsync();
                                    if (spoken)
                                    {
                                        var target = native.CaptureSpokenToolApprovals().Should().ContainSingle().Subject;
                                        target.Question.Spec.Text.Should().Contain(review.Subject.Metadata?.Name.Value
                                            ?? review.Subject.Authority.SessionId.Value.ToString("D"));
                                        target.Question.Spec.Options.Select(option => option.Id).Should().Contain(scope);
                                        await target.ReviewAsync(RequestOrigin.ActivatedVoice, static () => true);
                                        (await target.AnswerAsync(new(deny ? SpokenApprovalReply.Operation.Deny
                                            : scope is "perpetual" ? SpokenApprovalReply.Operation.Always
                                            : scope is "session" ? SpokenApprovalReply.Operation.Session : SpokenApprovalReply.Operation.Once),
                                            RequestOrigin.ActivatedVoice, static () => true))
                                            .Outcome.Should().Be(deny ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Approved);
                                    }
                                    else
                                    {
                                        state.Edit(new(["once"]));
                                        state.CanSubmit.Should().BeTrue();
                                        await state.SubmitAsync();
                                    }
                                    state.Completion.IsCompleted.Should().BeTrue();
                                }
                                finally { window.Close(); }
                            }, token, metadataReview: review))));
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "What work is happening in this conversation?";
            await model.SubmitConversationAsync();
            approvals.Should().Be(approveAll ? 0 : 1, model.ConversationStatus);
            var retained = model.ConversationMessages.Should().ContainSingle().Subject;
            retained.Outcome.Should().Be(deny ? ModelTurnOutcome.Denied : ModelTurnOutcome.Succeeded, model.ConversationStatus);
            if (deny)
            {
                retained.AssistantResponse.Should().BeNull();
                retained.ResourceLineage.Should().BeNull();
            }
            else
            {
                retained.AssistantResponse!.Body.Should().Be("The observed session is active.");
                retained.ResourceLineage.Should().NotBeNull();
            }
            retained.Observations.Should().BeNull();
            (await f.Store.ReadConversationMessageAsync(retained.Request.SessionId, retained.Request.RequestId, f.Token))
                .Should().Be(retained);
            transport.Calls.Should().Be(deny ? 1 : 2);
            var questions = await f.Store.ReadQuestionsAsync(retained.Request.SessionId, f.Token);
            if (approveAll)
            {
                questions.Should().BeEmpty();
                (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEmpty();
            }
            else
            {
                var question = questions.Should().ContainSingle().Subject;
                question.AnswerChannel.Should().Be(spoken ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                var grants = await f.Store.ReadGrantsAsync(f.Token);
                if (deny) { grants.Should().BeEmpty(); }
                else
                {
                    var grant = grants.Should().ContainSingle().Subject;
                    grant.CreatorChannel.Should().Be(spoken ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                    grant.Scope.Should().Be(scope switch { "perpetual" => Kora.Core.Authorization.OperationGrantScope.Perpetual,
                        "session" => Kora.Core.Authorization.OperationGrantScope.Session, _ => Kora.Core.Authorization.OperationGrantScope.Once });
                }
            }
        });
    }

    private sealed class ConversationMetadataTransport : IModelToolTransport
    {
        internal int Calls { get; private set; }

        public Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var message = ModelToolProtocol.ParseAssistant(++Calls == 1
                ? """{"kind":"toolCalls","calls":[{"callId":"metadata","capabilityId":"sessions.get","input":{}}]}"""u8
                : """{"kind":"answer","answer":"The observed session is active."}"""u8, context: request.Context);
            return Task.FromResult(new ModelToolTransportReply(ModelTurnOutcome.Succeeded, request.Provenance, message,
                new(ModelToolProtocol.SerializeRequest(request).Length, ModelToolProtocol.SerializeMessage(message).Length)));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task SessionMetadata_real_unqualified_native_composition_retains_unavailable_caller_without_subject_read_or_review()
    {
        using var storage = new InteractionStorageFixture();
        await storage.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(storage);
        await using var composed = new Composition(storage);
        var caller = await storage.Store.ReadMetadataAsync(storage.Request.SessionId, storage.Token);
        var reviewed = false;
        var receipt = await composed.Conversation.SubmitSessionMetadataAsync(caller, new(Guid.NewGuid()), "Original metadata question",
            Kora.Core.Hosting.RequestOrigin.LocalUi, () => true, (_, _) =>
            {
                reviewed = true;
                throw new InvalidOperationException("Unqualified native host must not inspect the nonexistent subject.");
            }, storage.Token);
        reviewed.Should().BeFalse();
        receipt.Message.Outcome.Should().Be(Kora.Core.Dependencies.ModelTurnOutcome.Unavailable);
        receipt.Message.Request.SessionId.Should().Be(caller.Authority.SessionId);
        receipt.Message.AssistantResponse.Should().BeNull();
        storage.Count("conversation_messages").Should().Be(1);
        storage.Count("scoped_grants").Should().Be(0);
    }
}
