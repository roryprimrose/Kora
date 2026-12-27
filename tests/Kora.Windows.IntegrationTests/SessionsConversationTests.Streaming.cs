using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Configuration;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Core.Mcp;
using Kora.Core.Tools;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData("primary", "complete")]
    [InlineData("sessions", "complete")]
    [InlineData("compact", "complete")]
    [InlineData("primary", "cancel")]
    [InlineData("sessions", "cancel")]
    [InlineData("compact", "cancel")]
    [InlineData("primary", "privacy")]
    [InlineData("sessions", "privacy")]
    [InlineData("compact", "privacy")]
    [InlineData("primary", "control")]
    [InlineData("primary", "revocation")]
    [InlineData("sessions", "revocation")]
    [InlineData("compact", "revocation")]
    public async Task NativeSubmitWithoutEnabledToolsStreamsAndNeverStoresOrKeepsRevokedProvisionalText(string surface, string terminal)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new ProvisionalConversationAdapter
            {
                ProbeRevocation = terminal is "revocation",
                StreamBurst = surface is "primary" && terminal is "complete" or "cancel",
            };
            var directories = new LocalArtifactDirectoryPreferences(f.Paths);
            var settings = new ArtifactDirectoryConfigurationService(directories, new AuditLog());
            var capabilityPreferences = new McpCapabilityPreferences(new ArtifactUsePreferences(f.Paths), directories, settings);
            await f.RunAsync(() =>
            {
                capabilityPreferences.SetServerEnabled(KoraMcpCatalog.ServerId, false);
                return Task.CompletedTask;
            });
            using var mcp = new McpServerConfigurationService(f.Paths, directories, capabilities: capabilityPreferences);
            await using var composed = new Composition(f, adapter: adapter, mcpConfiguration: mcp);
            var model = composed.Model;
            var prefixes = new List<string>();
            var showNotifications = 0;
            var terminalPresented = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void ObserveTerminal(object? sender, PropertyChangedEventArgs args)
            {
                if (adapter.StreamBurst && args.PropertyName is nameof(model.ProvisionalAnswer) or nameof(model.HasProvisionalAnswer)
                    && model.HasProvisionalAnswer)
                {
                    if (args.PropertyName is nameof(model.ProvisionalAnswer)) { prefixes.Add(model.ProvisionalAnswer); }
                    else { showNotifications++; }
                }
                if (string.Equals(args.PropertyName, nameof(model.RunningConversationStatus), StringComparison.Ordinal)
                    && (model.RunningConversationStatus.Contains("Finished: Succeeded", StringComparison.Ordinal)
                        || model.RunningConversationStatus.Contains("Finished: Cancelled", StringComparison.Ordinal)))
                { terminalPresented.TrySetResult(); }
            }
            model.PropertyChanged += ObserveTerminal;
            var owner = new SessionsPresentationOwner(model);
            var view = surface is "primary" ? new SessionInteractionView { DataContext = model } : null;
            Window window = surface switch
            {
                "sessions" => new ChatTestWindow(model, owner),
                "compact" => new CompactSessionWindow(model, owner),
                _ => new Window { Content = view },
            };
            window.Show();
            Task operation = Task.CompletedTask;
            Task physicalJoin = Task.CompletedTask;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.ComposerBody = "original local no-tools question";
                var chat = view ?? (window as ChatTestWindow)?.Chat;
                var controls = (Control?)chat ?? window;
                controls.FindControl<Button>("SubmitLocalAnswer").Should().BeNull();
                controls.FindControl<Button>(chat is null ? "SubmitConversation" : "SubmitMessage")!
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                operation = window switch
                {
                    ChatTestWindow sessions => sessions.Chat.Operation,
                    CompactSessionWindow compact => compact.ConversationOperation,
                    _ => view!.Operation,
                };
                var first = await Task.WhenAny(adapter.Started.Task, operation).WaitAsync(f.Token);
                if (ReferenceEquals(first, operation))
                { throw new InvalidOperationException("Streaming did not start: " + model.ConversationStatus); }
                var provenance = await adapter.Started.Task;
                TextBlock? burstText = null;
                if (adapter.StreamBurst)
                {
                    burstText = controls.GetVisualDescendants().OfType<TextBlock>()
                        .Single(value => value.Text is "provisional");
                    burstText.IsEffectivelyVisible.Should().BeTrue();
                    operation.IsCompleted.Should().BeFalse();
                    adapter.ContinueBurst.TrySetResult();
                    await adapter.BurstPublished.Task.WaitAsync(f.Token);
                    burstText.Text.Should().Be("provisional answer");
                    using var scope = new AwesomeAssertions.Execution.AssertionScope();
                    prefixes.Should().Equal("provisional", "provisional a", "provisional an", "provisional answer");
                    showNotifications.Should().Be(1);
                }
                model.ProvisionalAnswer.Should().Be("provisional answer");
                model.HasProvisionalAnswer.Should().BeTrue();
                model.RunningConversationStatus.Should().Contain("Running");
                if (surface is "compact")
                {
                    window.FindControl<TextBlock>("RunningConversationMessage")!.IsEffectivelyVisible.Should().BeTrue();
                }
                model.CanCancelRunningConversation.Should().BeTrue();
                operation.IsCompleted.Should().BeFalse();
                var stored = await f.Store.ReadConversationMessageAsync(provenance.Request.SessionId,
                    provenance.Request.RequestId, f.Token);
                stored.AssistantResponse.Should().BeNull();
                stored.Outcome.Should().BeNull();
                var originalRetained = stored;
                if (terminal is "cancel")
                {
                    if (chat is not null)
                    {
                        chat.FindControl<Button>("StopLocalAnswer")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await chat.CancellationOperation;
                        chat.Operation.Should().BeSameAs(operation, "Stop must not replace the owned answer join");
                    }
                    else { await model.CancelRunningConversationAsync(); }
                    if (burstText is not null) { burstText.Text.Should().BeEmpty(); }
                    model.ProvisionalAnswer.Should().BeEmpty();
                    model.HasProvisionalAnswer.Should().BeFalse();
                    model.RunningConversationStatus.Should().Contain("Stopping");
                    operation.IsCompleted.Should().BeFalse();
                }
                if (terminal is "privacy")
                {
                    var displayed = controls.GetVisualDescendants().OfType<TextBlock>()
                        .Single(value => string.Equals(value.Text, "provisional answer", StringComparison.Ordinal));
                    composed.Access.CanInspect = false;
                    composed.Access.CanControl = false;
                    owner.Revoke();
                    model.ProvisionalAnswer.Should().BeEmpty();
                    model.HasProvisionalAnswer.Should().BeFalse();
                    displayed.Text.Should().BeEmpty("privacy retirement must withdraw the actual bound text immediately");
                    await adapter.CancellationObserved.Task.WaitAsync(f.Token);
                    await operation;
                    composed.Turns.IsQuiescent.Should().BeFalse("the retired presentation waiter is not the provider join");
                    physicalJoin = composed.Conversation.DisposeAsync().AsTask();
                    physicalJoin.IsCompleted.Should().BeFalse("the host still owns the noncooperative provider and submitted worker");
                }
                if (terminal is "control")
                {
                    composed.Access.ControlRevision++;
                    model.ProvisionalAnswer.Should().BeEmpty();
                }
                if (terminal is "revocation")
                {
                    var displayed = controls.GetVisualDescendants().OfType<TextBlock>()
                        .Single(value => string.Equals(value.Text, "provisional answer", StringComparison.Ordinal));
                    composed.Access.CanControl = false;
                    adapter.Probe.TrySetResult();
                    await adapter.Rejected.Task.WaitAsync(f.Token);
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        displayed.Text.Should().BeEmpty("retirement must invalidate the actual bound text before provider termination");
                    });
                    composed.Access.CanControl = true;
                    model.ProvisionalAnswer.Should().BeEmpty("restored authority cannot revive the original answer");
                    operation.IsCompleted.Should().BeFalse();
                    composed.Turns.IsQuiescent.Should().BeFalse();
                }
                adapter.Release.TrySetResult();
                await operation;
                await physicalJoin;
                await composed.Turns.WaitForQuiescenceAsync(f.Token);
                if (terminal is "complete" or "cancel") { await terminalPresented.Task.WaitAsync(f.Token); }
                stored = await f.Store.ReadConversationMessageAsync(provenance.Request.SessionId, provenance.Request.RequestId, f.Token);
                model.ProvisionalAnswer.Should().BeEmpty();
                if (terminal is "complete")
                {
                    stored.AssistantResponse!.Body.Should().Be("provisional answer completed");
                    stored.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
                    model.ConversationMessages.Single().Should().Be(stored);
                    model.RunningConversationStatus.Should().Contain("Finished: Succeeded");
                    if (surface is "compact")
                    {
                        window.FindControl<TextBlock>("RunningConversationMessage")!.IsEffectivelyVisible.Should().BeFalse();
                        window.FindControl<TextBlock>("ConversationStatusMessage")!.IsEffectivelyVisible.Should().BeFalse();
                    }
                }
                else { stored.AssistantResponse.Should().BeNull(); }
                if (terminal is "cancel")
                {
                    if (burstText is not null) { burstText.Text.Should().BeEmpty(); }
                    stored.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
                    model.RunningConversationStatus.Should().Contain("Finished: Cancelled");
                }
                composed.Turns.IsQuiescent.Should().BeTrue();
                f.Count("conversation_drafts").Should().Be(0);
                f.Count("host_questions").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
                adapter.BufferedCalls.Should().Be(0);
                if (terminal is "revocation") { stored.Outcome.Should().Be(ModelTurnOutcome.Denied); }
                if (terminal is "privacy")
                {
                    stored.Should().Be(originalRetained, "privacy loss cannot authorize a terminal answer or source rewrite");
                    adapter.LatePublicationRejected.Should().BeTrue();
                    composed.Access.CanInspect = true;
                    composed.Access.CanControl = true;
                    await model.SubmitLocalAnswerAsync();
                    model.ProvisionalAnswer.Should().BeEmpty("restored access cannot revive a closed presentation or its original answer");
                    model.ConversationMessages.Should().BeEmpty();
                    model.CanSubmitConversation.Should().BeFalse();
                    (await f.Store.ReadConversationMessageAsync(provenance.Request.SessionId,
                        provenance.Request.RequestId, f.Token)).Should().Be(stored);
                    f.Count("conversation_messages").Should().Be(1);
                    f.Count("reviewed_memory").Should().Be(0);
                    adapter.BufferedCalls.Should().Be(0);
                }
            }
            finally
            {
                if (terminal is "revocation") { composed.Access.CanControl = true; }
                adapter.ContinueBurst.TrySetResult();
                adapter.Probe.TrySetResult();
                adapter.Release.TrySetResult();
                await operation;
                await physicalJoin;
                model.PropertyChanged -= ObserveTerminal;
                owner.Revoke();
                window.Close();
            }
        });
    }

    private sealed class ProvisionalConversationAdapter : IModelTurnAdapter, IModelAnswerTurnAdapter
    {
        internal TaskCompletionSource<ModelTurnProvenance> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Probe { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Rejected { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource CancellationObserved { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool ProbeRevocation { get; init; }
        internal bool StreamBurst { get; init; }
        internal TaskCompletionSource ContinueBurst { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource BurstPublished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool LatePublicationRejected { get; private set; }
        internal int BufferedCalls { get; private set; }
        internal string? BufferedAnswer { get; init; }
        internal byte[]? Wire { get; private set; }

        public Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            CancellationToken cancellationToken)
        {
            BufferedCalls++;
            return Task.FromResult(BufferedAnswer is { } answer
                ? new ModelProviderReply(ModelTurnOutcome.Succeeded, provenance.Selection, new(answer, null))
                : new ModelProviderReply(ModelTurnOutcome.Denied, provenance.Selection));
        }

        public async Task<ModelProviderReply> RunWithAnswerAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            Func<CancellationToken, ValueTask<ModelTurnReason>> validateContinuation,
            Func<ModelAnswerUpdate, CancellationToken, ValueTask> publish, CancellationToken cancellationToken)
        {
            using var cancellation = cancellationToken.Register(() => CancellationObserved.TrySetResult());
            ModelToolProtocol.ReadContext(context.Span, provenance).ToolMode.Should().Be(ModelToolMode.None);
            Wire = context.ToArray();
            await publish(new(provenance, StreamBurst ? "provisional" : "provisional answer"), cancellationToken);
            Started.TrySetResult(provenance);
            if (StreamBurst)
            {
                await ContinueBurst.Task;
                foreach (var text in new[] { "provisional a", "provisional an", "provisional an", "provisional answer" })
                { await publish(new(provenance, text), cancellationToken); }
                BurstPublished.TrySetResult();
            }
            if (ProbeRevocation)
            {
                await Probe.Task;
                (await validateContinuation(CancellationToken.None)).Should().NotBe(ModelTurnReason.None);
                Rejected.TrySetResult();
            }
            await Release.Task;
            try { await publish(new(provenance, "provisional answer completed"), CancellationToken.None); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                LatePublicationRejected = true;
                throw;
            }
            catch (InvalidDataException) when (ProbeRevocation) { LatePublicationRejected = true; }
            return new(ModelTurnOutcome.Succeeded, provenance.Selection, new("provisional answer completed", null));
        }
    }

    [Theory]
    [InlineData("primary", "complete")]
    [InlineData("sessions", "complete")]
    [InlineData("compact", "complete")]
    [InlineData("primary", "cancel")]
    [InlineData("primary", "privacy")]
    [InlineData("primary", "control")]
    [InlineData("primary", "expiry")]
    public async Task ExactSourceReplyStreamsProvisionallyWithoutPlainSubmitFallbackAndRetainsOnlyCurrentFinalAnswer(string surface, string terminal)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new ProvisionalConversationAdapter { BufferedAnswer = "Exact retained ASSISTANT source." };
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var view = surface is "primary" ? new SessionInteractionView { DataContext = model } : null;
            Window window = surface switch
            {
                "sessions" => new ChatTestWindow(model, owner),
                "compact" => new CompactSessionWindow(model, owner),
                _ => new Window { Content = view, Width = 1200, Height = 1000 },
            };
            window.Show();
            Task operation = Task.CompletedTask;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "Earlier USER is not reply evidence.";
                await model.SubmitConversationAsync();
                await model.ReadConversationAsync();
                var source = model.ConversationMessages.Single();
                const string followup = "  expand this exact answer\r\n e\u0301  ";
                model.ComposerBody = followup;
                if (window is CompactSessionWindow) { window.FindControl<ListBox>("AnswerSourceRecords")!.ScrollIntoView(source); }
                window.UpdateLayout();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.GetVisualDescendants().OfType<Button>().Single(button =>
                    string.Equals(button.Name, "ReplyToAssistantAnswer", StringComparison.Ordinal)
                    && ReferenceEquals(button.DataContext, source)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await (view?.Operation ?? (window as ChatTestWindow)?.Chat.Operation ?? owner.ReplyOperation);
                model.HasAssistantReply.Should().BeTrue(model.ConversationStatus);
                await model.SubmitLocalAnswerAsync();
                model.ConversationStatus.Should().Contain("Reply mode requires");
                adapter.BufferedCalls.Should().Be(1);
                adapter.Started.Task.IsCompleted.Should().BeFalse("local answer must not bypass reply review");
                model.ComposerBody.Should().Be(followup);
                await model.SubmitConversationAsync();
                model.CanConfirmAssistantReply.Should().BeTrue(model.ConversationStatus);
                model.ReplyReviewText.Should().Contain(source.AssistantResponse!.Body).And.Contain(followup).And.NotContain(source.Body);
                var panel = window.GetVisualDescendants().OfType<AssistantReplyPanel>().Single();
                panel.GetVisualDescendants().OfType<Button>().Single(button =>
                    string.Equals(button.Name, "ConfirmAssistantReply", StringComparison.Ordinal))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                operation = panel.Operation;
                var first = await Task.WhenAny(adapter.Started.Task, operation).WaitAsync(f.Token);
                first.Should().BeSameAs(adapter.Started.Task, model.ConversationStatus);
                var provenance = await adapter.Started.Task;
                operation.IsCompleted.Should().BeFalse();
                model.ProvisionalAnswer.Should().Be("provisional answer");
                model.HasAssistantReply.Should().BeTrue();
                model.ComposerBody.Should().Be(followup);
                var pending = await f.Store.ReadConversationMessageAsync(provenance.Request.SessionId, provenance.Request.RequestId, f.Token);
                pending.Body.Should().Be(followup);
                pending.AssistantResponse.Should().BeNull();
                pending.Outcome.Should().BeNull();
                using var wire = System.Text.Json.JsonDocument.Parse(adapter.Wire!);
                wire.RootElement.GetProperty("UserRequest").GetString().Should().Be(followup);
                wire.RootElement.GetProperty("Tools").GetArrayLength().Should().Be(0);
                var evidence = wire.RootElement.GetProperty("Evidence").EnumerateArray().Single();
                evidence.GetProperty("Disclosure").GetInt32().Should().Be((int)ModelEvidenceDisclosure.LocalOnly);
                using var content = System.Text.Json.JsonDocument.Parse(evidence.GetProperty("Content").GetString()!);
                content.RootElement.GetProperty("Role").GetString().Should().Be("ASSISTANT");
                content.RootElement.GetProperty("Sequence").GetInt64().Should().Be(source.Sequence);
                content.RootElement.GetProperty("Body").GetString().Should().Be(source.AssistantResponse.Body);
                if (terminal is "cancel") { await model.CancelRunningConversationAsync(); }
                if (terminal is "privacy")
                {
                    composed.Access.CanInspect = false;
                    composed.Access.CanControl = false;
                    owner.Revoke();
                }
                if (terminal is "control") { composed.Access.ControlRevision++; }
                if (terminal is "expiry") { f.Time.Now = f.Time.Now.AddMinutes(1); }
                if (terminal is not "complete") { model.ProvisionalAnswer.Should().BeEmpty(); }
                adapter.Release.TrySetResult();
                await operation;
                await composed.Turns.WaitForQuiescenceAsync(f.Token);
                var retained = await f.Store.ReadConversationMessageAsync(provenance.Request.SessionId, provenance.Request.RequestId, f.Token);
                retained.Body.Should().Be(followup);
                retained.Request.SessionId.Should().Be(source.Request.SessionId);
                retained.Generation.Should().Be(source.Generation);
                if (terminal is "complete")
                {
                    retained.AssistantResponse!.Body.Should().Be("provisional answer completed");
                    retained.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
                    model.HasAssistantReply.Should().BeFalse();
                    model.ComposerBody.Should().BeEmpty();
                }
                else { retained.AssistantResponse.Should().BeNull(); }
                model.ProvisionalAnswer.Should().BeEmpty();
                (await f.Store.ReadConversationMessageAsync(source.Request.SessionId, source.Request.RequestId, f.Token)).Should().Be(source);
                adapter.BufferedCalls.Should().Be(1, "no fallback or automatic retry");
                f.Count("conversation_messages").Should().Be(2);
                f.Count("conversation_drafts").Should().Be(0);
                f.Count("host_questions").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
                f.Count("reviewed_memory").Should().Be(0);
            }
            finally
            {
                adapter.Release.TrySetResult();
                await operation;
                owner.Revoke();
                window.Close();
            }
        });
    }
}
