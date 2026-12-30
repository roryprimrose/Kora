using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Testing;
using Kora.Core.Tools;
using Kora.Windows.IntegrationTests.Dependencies;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    private sealed class SignedInConversation : ICopilotConversationToolAdmission
    {
        public Task<ProviderProfileTuple?> ResolveAsync(Kora.Core.Authorization.WorkSessionAuthorization session,
            CancellationToken token) => Task.FromResult<ProviderProfileTuple?>(CopilotCatalogue.Profile);

        public Task<bool> ValidateCapturedAsync(Kora.Core.Authorization.WorkSessionAuthorization session,
            ModelToolContext context, CancellationToken token) => Task.FromResult(session.IsActive
                && session.SessionId == HostActivity.Current?.Request.SessionId
                && context.ToolMode == ModelToolMode.InteractiveConversation);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task RecoveredCopilotReplyAllowsOnlyAnExplicitDifferentMessageWithoutCheckingWork(bool keyboard) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var session = f.Request.SessionId;
            var target = await f.Store.ReadMetadataAsync(session, f.Token);
            await RetainContentCommand(WindowsSqliteSessionWorkspaceTests.Service(f, new()), target,
                "What can you do?", "Built-in commands are ready.", "I can run built-in commands.", f.Token);
            const string original = "What is the time in Melbourne?";
            const string next = "Does this work?";
            var request = WindowsSqliteConversationTests.Fresh(session);
            using (HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
            {
                await f.Store.RetainConversationMessageAsync(request, target.Authority.Generation, 1, original, static () => true, f.Token);
                await f.Store.BeginConversationExecutionAsync(request, new(new(Guid.NewGuid()), request,
                    CopilotCatalogue.PreviousSelection), 1, static () => true, f.Token);
            }
            await WindowsSqliteConversationTests.Save(f, await f.Store.ReadConversationDraftAsync(session, f.Token), "Saved text");
            f.Reopen();
            await f.Store.InitializeAsync(f.Token);
            var recovered = (await new HostTaskCoordinator(f.Tasks).RecoverAsync(100, f.Token)).Single();
            recovered.State.Should().Be(HostTaskState.Unknown);
            f.Reopen();
            await f.Store.InitializeAsync(f.Token);
            var old = await f.Store.ReadConversationMessageAsync(session, request.RequestId, f.Token);
            var runtime = new CopilotConversationRuntime();
            await using var composed = new Composition(f, copilot: runtime,
                localRequestCatalogue: new CopilotCatalogue(f, switchModel: keyboard));
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync(repairTitle: false);
                var editor = HostedSearchFixture.Composer(window);
                var submit = HostedSearchFixture.Submit(window);
                editor.Text.Should().Be("Saved text");
                editor.IsReadOnly.Should().BeFalse();
                if (!keyboard)
                {
                    model.ContinuationInspection.IsCompleted.Should().BeFalse();
                    editor.Text = next;
                    submit.IsEffectivelyEnabled.Should().BeFalse();
                }
                await model.ContinuationInspection.WaitAsync(f.Token);
                window.UpdateLayout();
                editor.Text.Should().Be(keyboard ? "Saved text" : next);
                window.Chat.FindControl<Button>("CheckUncertainWork").Should().BeNull();
                window.Chat.FindControl<Button>("ReloadOriginalMessages")!.IsEffectivelyVisible.Should().BeFalse();
                var issue = window.Chat.GetVisualDescendants().OfType<TextBlock>()
                    .Single(block => string.Equals(block.Name, "MessageOutcome", StringComparison.Ordinal));
                issue.Text.Should().Contain("may have reached").And.Contain("different message").And.NotContain("Check work");
                if (keyboard)
                {
                    await model.OpenChatModelsAsync();
                    var row = model.ChatModelGroups.Single(group => group.Service == ProviderService.Copilot)
                        .Rows.Single(item => string.Equals(item.Model?.Id.Value, "model-2", StringComparison.Ordinal));
                    await model.ApplyChatModelAsync(row);
                    model.ModelChipLabel.Should().Contain("Claude Opus 5.5");
                    editor.Text.Should().Be("Saved text");
                }
                editor.Text = original;
                submit.IsEffectivelyEnabled.Should().BeFalse();
                editor.Text = "  WHAT is the time in Melbourne?  ";
                submit.IsEffectivelyEnabled.Should().BeFalse();
                editor.Text = next;
                window.UpdateLayout();
                submit.IsEffectivelyEnabled.Should().BeTrue(model.UnconfirmedReplyGuidance);
                window.Chat.FindControl<Button>("SubmitOptions")!.IsEffectivelyEnabled.Should().BeTrue();
                runtime.Sends.Should().Be(0);
                if (keyboard)
                {
                    editor.Focus().Should().BeTrue();
                    window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                    window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                }
                else { ClickHostedAction(window.Chat, "SubmitMessage"); }
                await window.Chat.Operation.WaitAsync(f.Token);
                runtime.Sends.Should().Be(1, model.ConversationStatus);
                runtime.Context!.UserRequest.Should().Be(next);
                runtime.Context.Evidence.Should().BeEmpty();
                Encoding.UTF8.GetString(runtime.Context.Wire.AsSpan()).Should().NotContain(original)
                    .And.NotContain("Built-in commands are ready.").And.NotContain("I can run built-in commands.");
                runtime.Profile!.Model.Value.Should().Be(keyboard ? "model-2" : "model-1");
                var page = await f.Store.ReadConversationPageAsync(session, null, 25, f.Token);
                page.Messages.Select(item => item.Body).Should().Equal(original, next);
                page.Messages[0].Should().Be(old);
                page.Messages[1].Request.Should().Be(runtime.Request);
                page.Messages[1].Outcome.Should().Be(ModelTurnOutcome.Succeeded);
                page.Messages[1].AssistantResponse!.Body.Should().Be("genuine hosted boundary answer");
                (await f.Tasks.ReadTaskAsync(request.TaskId, f.Token)).Should().Be(recovered);
                (await f.Store.ReadAttemptSettlementAsync(session, request.RequestId, f.Token)).Should().BeNull();
                (await f.Store.ReadSessionPermissionAsync(session, f.Token)).Level.Should().Be(SessionPermissionLevel.ReviewAll);
                (await f.Store.ReadRetentionObservationAsync(session, f.Token)).WorkHoldObserved.Should().BeTrue();
                editor.Text.Should().BeEmpty();
            }
            finally { window.ClosePrivate(); model.Close(); }
        });

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task CopilotRpcFailureRetainsOneExactTerminalAndNeverReplaysOnRecovery(bool tools, bool opening)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var sdk = new CopilotSdkTurnRuntimeTests.Fixture(profile: CopilotCatalogue.Profile, time: f.Time);
            var failure = new Microsoft.Copilot.RemoteRpcException("private SDK text", -32603, null, null);
            if (opening) { sdk.Client.CreateFailure = failure; }
            else if (tools) { CopilotSdkTurnRuntimeTests.UseResponsesSession(sdk, failAfterSend: true); }
            else { sdk.Client.Send = _ => Task.FromException<string?>(failure); }
            await using var runtime = sdk.Runtime;
            await using var composed = new Composition(f, copilot: runtime,
                copilotToolAdmission: tools ? new SignedInConversation() : null);
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.ComposerBody = "a routine question";
                ClickHostedAction(window.Chat, "SubmitMessage");
                await window.Chat.Operation;
                window.UpdateLayout();
                var stored = (await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token)).Messages.Single();
                stored.Body.Should().Be("a routine question");
                stored.Outcome.Should().Be(opening ? ModelTurnOutcome.Unavailable : ModelTurnOutcome.Unknown, model.ConversationStatus);
                stored.Reason.Should().Be(opening ? ModelTurnReason.CopilotSessionUnavailable : ModelTurnReason.ProviderOutcome);
                stored.AssistantResponse.Should().BeNull();
                stored.Execution!.Selection.Provider.Should().Be(ModelProviderIdentity.Copilot);
                var task = await f.Store.ReadTaskAsync(f.Request.SessionId, stored.Request.TaskId, f.Token);
                task!.Task.State.Should().Be(opening ? HostTaskState.Unavailable : HostTaskState.Unknown);
                sdk.Client.Configuration!.Tools.AvailableTools!.Contains(ModelToolProtocol.AskUserToolName, StringComparer.Ordinal)
                    .Should().Be(tools);
                sdk.Client.Stops.Should().Be(1);
                sdk.Client.Disposals.Should().Be(1);
                runtime.IsQuiescent.Should().BeTrue();
                sdk.Client.Sent.Should().Be(!opening);
                sdk.Network.Sends.Should().Be(opening ? 0 : 1);
                var visuals = window.Chat.GetVisualDescendants().ToArray();
                var outcome = visuals.OfType<TextBlock>().Single(block => block.Name is "MessageOutcome" && block.IsEffectivelyVisible);
                outcome.Text.Should().Contain("GitHub Copilot").And.Contain(opening ? "Not sent" : "may have reached")
                    .And.Contain(opening ? "Settings > Models" : "the model").And.NotContain("private SDK text");
                visuals.OfType<Button>().Where(button => button.IsEffectivelyVisible)
                    .Should().NotContain(button => button.Name == "ShowClarificationExchange" || button.Name == "HoldDispatch"
                        || button.Name == "ReleaseDispatch");
                window.Chat.FindControl<Button>("CheckUncertainWork").Should().BeNull();
                window.Chat.FindControl<Border>("ConversationStatusLine")!.IsEffectivelyVisible.Should().BeFalse();
                model.ShowsRunningConversationStatus.Should().BeFalse();
                model.CanCompose.Should().BeTrue();
                model.CanResumePendingConversation.Should().Be(opening);
                model.ComposerBody = "new unsent draft";
                await model.ReadConversationAsync();
                model.CanResumePendingConversation.Should().Be(opening);
                if (opening)
                {
                    await model.ResumePendingConversationAsync();
                    var resumed = await composed.Conversation.ReadPendingConversationAsync(model.SelectedSessionRecord!,
                        static () => true, f.Token);
                    resumed.Paused.Should().BeFalse(model.ConversationStatus);
                    await WhenModelAsync(model, () => !model.CanResumePendingConversation);
                }
                else
                {
                    await model.ContinuationInspection.WaitAsync(f.Token);
                    model.CanSubmitConversation.Should().BeTrue(model.UnconfirmedReplyGuidance);
                    model.ComposerBody = stored.Body;
                    model.CanSubmitConversation.Should().BeFalse();
                    model.ComposerBody = "new unsent draft";
                    var pending = await composed.Conversation.ReadPendingConversationAsync(model.SelectedSessionRecord!,
                        static () => true, f.Token);
                    pending.Paused.Should().BeTrue("checking work must not resume an uncertain request");
                }
                model.CanResumePendingConversation.Should().BeFalse();
                model.ComposerBody.Should().Be("new unsent draft");
                sdk.Network.Sends.Should().Be(opening ? 0 : 1);
                f.Count("conversation_messages").Should().Be(1);
                f.Count("host_questions").Should().Be(0);
                WindowsSqliteConversationTests.AuditText(f).Should().NotContain("private SDK text");
            }
            finally { model.Close(); window.ClosePrivate(); }
        });
    }

    [Fact]
    public async Task CopilotResponsesChatUsesOneReviewedHttpRequestAndRetainsItsAnswer()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var sdk = new CopilotSdkTurnRuntimeTests.Fixture(profile: CopilotCatalogue.Profile, time: f.Time, permissions: f.Store);
            CopilotSdkTurnRuntimeTests.RequireCatalogue(sdk);
            CopilotSdkTurnRuntimeTests.UseResponsesSession(sdk, failAfterSend: false);
            await using var runtime = sdk.Runtime;
            await using var composed = new Composition(f, copilot: runtime, copilotToolAdmission: new SignedInConversation());
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.ComposerBody = "a routine question";
                ClickHostedAction(window.Chat, "SubmitMessage");
                await window.Chat.Operation.WaitAsync(f.Token);
                var stored = (await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token)).Messages.Single();
                stored.Outcome.Should().Be(ModelTurnOutcome.Succeeded, model.ConversationStatus);
                stored.Execution!.Selection.Provider.Should().Be(ModelProviderIdentity.Copilot);
                stored.AssistantResponse!.Body.Should().Be("bounded-answer");
                var task = await f.Store.ReadTaskAsync(f.Request.SessionId, stored.Request.TaskId, f.Token);
                task!.Task.State.Should().Be(HostTaskState.Succeeded);
                composed.Audit.Events.Where(item => item.ActionId is "model.copilot.transmission")
                    .Select(item => item.Outcome).Should().Equal(Kora.Core.Auditing.SecurityAuditOutcome.Requested,
                        Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
                await model.ReadConversationAsync();
                model.ConversationMessages.Should().ContainSingle().Which.Should().Be(stored);
                model.CanResumePendingConversation.Should().BeFalse();
                sdk.Network.Sends.Should().Be(3, "two catalogue reads and one reviewed Responses POST");
                sdk.Client.Stops.Should().Be(1);
                sdk.Client.Disposals.Should().Be(1);
                runtime.IsQuiescent.Should().BeTrue();
            }
            finally { model.Close(); window.ClosePrivate(); }
        });
    }

    internal static ProviderProfileTuple SelectedCopilotProfile => CopilotCatalogue.Profile;
    internal sealed class SelectedCopilotComposition(InteractionStorageFixture storage, ICopilotTurnRuntime runtime) : IAsyncDisposable
    {
        private readonly Composition inner = new(storage, copilot: runtime);
        internal Kora.Application.Hosting.SessionWorkspaceService Workspace => inner.Workspace;
        internal Kora.Application.Hosting.SessionConversationService Conversation => inner.Conversation;
        internal ModelTurnHost Turns => inner.Turns;
        internal HostedTransmissionReviewService Reviews => inner.Reviews;
        internal Kora.Core.Auditing.ISecurityAuditLog Audit => inner.Audit;
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    [Fact]
    public async Task CopilotMissingTerminalNeverShowsAPauseOrResumeThatCannotClearTheHold()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var sdk = new CopilotSdkTurnRuntimeTests.Fixture(profile: CopilotCatalogue.Profile, time: f.Time);
            sdk.Client.Send = _ => Task.FromException<string?>(new IOException("unconfirmed transport"));
            await using var runtime = sdk.Runtime;
            await using var composed = new Composition(f, copilot: runtime);
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.ComposerBody = "original request";
                await model.SubmitConversationAsync();
                window.UpdateLayout();
                model.CanCompose.Should().BeFalse();
                model.IsConversationStatusFailure.Should().BeTrue();
                model.ConversationStatus.Should().Contain("avoid a duplicate").And.NotContain("original conversation");
                model.ShowsRunningConversationStatus.Should().BeFalse();
                window.Chat.FindControl<Button>("CheckUncertainWork").Should().BeNull();
                window.Chat.FindControl<Button>("ReloadOriginalMessages")!.IsEffectivelyVisible.Should().BeTrue();
                await model.CheckConversationWorkAsync(static () => true);
                await model.ReadConversationAsync();
                window.UpdateLayout();
                model.ConversationMessages.Single().Outcome.Should().BeNull();
                model.CanCompose.Should().BeFalse();
                model.ShowsPendingConversation.Should().BeFalse();
                var controls = window.Chat.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible);
                controls.Should().NotContain(control => control.Name == "MessageOutcome" || control.Name == "HoldDispatch"
                    || control.Name == "ResumePending" || control.Name == "ShowClarificationExchange");
                sdk.Network.Sends.Should().Be(1);
                f.Count("conversation_messages").Should().Be(1);
            }
            finally { model.Close(); window.ClosePrivate(); }
        });
    }

    [Theory]
    [InlineData("complete")]
    [InlineData("cancel")]
    public async Task Native_single_Submit_streams_settings_selected_copilot_previews_with_final_only_retention(string terminal)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var sdk = new CopilotSdkTurnRuntimeTests.Fixture(profile: CopilotCatalogue.Profile, time: f.Time);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            sdk.Client.Stream = async (publish, token) =>
            {
                await publish(0, "safe preview", token);
                entered.TrySetResult();
                await release.Task;
                return "safe preview complete";
            };
            await using var runtime = sdk.Runtime;
            await using var composed = new Composition(f, copilot: runtime);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var window = new ChatTestWindow(model, owner);
            window.Show();
            Task operation = Task.CompletedTask;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.ComposerBody = "original native Copilot stream";
                window.FindControl<Button>("SubmitCopilotAnswerStream").Should().BeNull();
                window.FindControl<Button>("SubmitCopilotConversation").Should().BeNull();
                window.Chat.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                operation = window.Chat.Operation;
                (await Task.WhenAny(entered.Task, operation).WaitAsync(f.Token)).Should().BeSameAs(entered.Task,
                    model.ConversationStatus);
                model.ProvisionalAnswer.Should().Be("safe preview");
                operation.IsCompleted.Should().BeFalse();
                if (terminal is "cancel")
                {
                    await model.CancelRunningConversationAsync();
                    model.ProvisionalAnswer.Should().BeEmpty();
                    operation.IsCompleted.Should().BeFalse();
                    runtime.IsQuiescent.Should().BeFalse();
                }
                release.TrySetResult();
                await operation;
                model.ProvisionalAnswer.Should().BeEmpty();
                var stored = (await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token)).Messages.Single();
                stored.Body.Should().Be("original native Copilot stream");
                stored.AssistantResponse?.Body.Should().Be(terminal is "complete" ? "safe preview complete" : null);
                stored.Outcome.Should().Be(terminal is "complete" ? ModelTurnOutcome.Succeeded : ModelTurnOutcome.Cancelled);
                sdk.Network.Sends.Should().Be(1);
                sdk.Client.Configuration!.Events.Streaming.Should().BeTrue();
                composed.Turns.IsQuiescent.Should().BeTrue();
                runtime.IsQuiescent.Should().BeTrue();
            }
            finally
            {
                release.TrySetResult();
                await operation;
                owner.Revoke();
                window.ClosePrivate();
            }
        });
    }

    [Theory]
    [InlineData(61, ModelTurnOutcome.Succeeded)]
    [InlineData(119, ModelTurnOutcome.Succeeded)]
    // Ordinary hosted turns use check-ins instead of the former two-minute ceiling.
    [InlineData(120, ModelTurnOutcome.Succeeded)]
    [InlineData(240, ModelTurnOutcome.Succeeded)]
    public async Task Native_copilot_send_beyond_sdk_default_wait_preserves_exact_request_and_durable_answer(
        int seconds, ModelTurnOutcome expected)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var sdk = new CopilotSdkTurnRuntimeTests.Fixture(profile: CopilotCatalogue.Profile, time: f.Time);
        var clock = new CopilotSdkTurnRuntimeTests.SdkWaitClock();
        sdk.Client.WaitClock = clock;
        await using var runtime = sdk.Runtime;
        await using var composed = new Composition(f, copilot: runtime);
        var send = sdk.Client.BeforeSend;
        sdk.Client.BeforeSend = token =>
        {
            sdk.Network.Sends.Should().Be(0);
            clock.Advance(TimeSpan.FromSeconds(seconds));
            f.Time.Now += TimeSpan.FromSeconds(seconds);
            f.Time.MonotonicTicks += TimeSpan.FromSeconds(seconds).Ticks;
            return send(token);
        };
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var receipt = await composed.Conversation.SubmitAsync(target, "original hosted request", () => true, f.Token);
        var message = receipt.Message;
        message.Body.Should().Be("original hosted request");
        message.Request.SessionId.Should().Be(f.Request.SessionId);
        var succeeds = expected == ModelTurnOutcome.Succeeded;
        message.Outcome.Should().Be(expected);
        if (succeeds) { message.AssistantResponse!.Body.Should().Be("genuine-sdk-boundary-answer"); }
        else { message.AssistantResponse.Should().BeNull(); }
        var stored = await f.Store.ReadConversationMessageAsync(message.Request.SessionId, message.Request.RequestId, f.Token);
        stored.Should().Be(message);
        sdk.Client.Prompt.Should().Contain("original hosted request");
        sdk.Client.WaitTimeout.Should().Be(Timeout.InfiniteTimeSpan);
        sdk.Network.Sends.Should().Be(succeeds ? 1 : 0);
        composed.Turns.IsQuiescent.Should().BeTrue();
        runtime.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task Ordinary_submit_retains_original_request_and_settings_selected_copilot_answer_tool_free()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var runtime = new CopilotConversationRuntime();
        await using var composed = new Composition(f, copilot: runtime);
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var receipt = await composed.Conversation.SubmitAsync(target, "original hosted request", () => true, f.Token);
        var message = receipt.Message;
        message.Body.Should().Be("original hosted request");
        message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        message.AssistantResponse!.Body.Should().Be("genuine hosted boundary answer");
        var stored = await f.Store.ReadConversationMessageAsync(message.Request.SessionId, message.Request.RequestId, f.Token);
        stored.Should().Be(message);
        runtime.Request.Should().Be(message.Request);
        runtime.Profile.Should().Be(CopilotCatalogue.Profile);
        runtime.Context!.UserRequest.Should().Be("original hosted request");
        runtime.Context.ToolMode.Should().Be(ModelToolMode.None);
        runtime.Context.SystemPolicy.Should().Be(Kora.Core.Conversation.HostedConversationHistoryContext.Policy);
        runtime.Context.Tools.Should().BeEmpty();
        runtime.Sends.Should().Be(1);
        composed.Turns.IsQuiescent.Should().BeTrue();
    }

    private sealed class CopilotConversationRuntime : ICopilotTurnRuntime
    {
        public bool IsQuiescent => true;
        internal HostRequest? Request { get; private set; }
        internal ProviderProfileTuple? Profile { get; private set; }
        internal ModelToolContext? Context { get; private set; }
        internal int Sends { get; private set; }
        public async Task<CopilotTurnReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ReadOnlyMemory<byte> context, Func<CancellationToken, ValueTask<bool>> current,
            Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admitTransmission, CancellationToken token)
        {
            Request = provenance.Request;
            Profile = profile;
            Context = ModelToolProtocol.ReadContext(context.Span, provenance);
            if (!await admitTransmission(new(provenance, profile, new Uri("https://api.githubcopilot.com/chat/completions"),
                context), token)) { return new(ModelTurnOutcome.DeniedEgress); }
            Sends++;
            return new(ModelTurnOutcome.Succeeded, "genuine hosted boundary answer");
        }
    }

    private sealed class CopilotCatalogue(InteractionStorageFixture fixture, bool switchModel = false) : IProviderCapabilityCatalogue
    {
        internal static ModelProviderSelection PreviousSelection { get; } =
            new(ModelProviderIdentity.Copilot, new(Guid.NewGuid()), new(1));
        internal static ProviderProfileTuple Profile { get; } = new(ProviderService.Copilot, new("explicit-account"), new(1),
            new("model-1"), new("default"), new("default"));
        private static ProviderCatalogueModel Model(ProviderChoiceId id, string label, ModelProviderSelection selection) =>
            new(id, label, selection, [new(Profile.Reasoning, "Default", true)], [new(Profile.Context, "Default", true)],
                TestModelBindings.For(id.Value));

        public Task<ProviderCatalogueObservation> ObserveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new ProviderCatalogueObservation(LocalProviderInstallation.Missing,
                Enum.GetValues<ProviderService>().Where(service => service != ProviderService.Unset).Select(service =>
                    new ProviderCapabilityCatalogue(service, service == ProviderService.Copilot
                        ? ProviderCatalogueStatus.Current : ProviderCatalogueStatus.Unavailable,
                        service == ProviderService.Copilot ? Profile.Account : null, new(1), fixture.Time.Now,
                        fixture.Time.Now.AddMinutes(5), service == ProviderService.Copilot
                            ? switchModel
                                ? [Model(Profile.Model, "Previous model", PreviousSelection),
                                    Model(new("model-2"), "Claude Opus 5.5", ModelProviderSelection.CopilotCandidate)]
                                : [Model(Profile.Model, "Test model", ModelProviderSelection.CopilotCandidate)]
                            : [])).ToArray()));
    }
}
