using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData("generated")]
    [InlineData("malformed")]
    [InlineData("unavailable")]
    public async Task NewChatStagesItsTitleThroughOneRealHostSendAndBothRenderedCaptions(string scenario)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new StagedTitleAdapter(f, scenario);
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.NewChatAsync();
            var initial = model.SelectedSessionRecord!;
            initial.Metadata!.Name.Value.Should().Be("New session");
            initial.Metadata.NameSource.Should().Be(SessionNameSource.AutomaticPlaceholder);
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1100, Height = 800 };
            window.Show();
            try
            {
                view.FindControl<TextBox>("SessionComposer")!.Text = "Plan my autumn trip\nKeep the exact second line.";
                view.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await view.Operation;
                Dispatcher.UIThread.RunJobs();
                var current = await f.Store.ReadMetadataAsync(initial.Authority.SessionId, f.Token);
                current.Authority.Should().Be(initial.Authority);
                current.Metadata!.Name.Value.Should().Be(scenario is "generated" ? "Autumn itinerary" : "Plan my autumn trip");
                current.Metadata.NameSource.Should().Be(scenario is "generated" ? SessionNameSource.Model : SessionNameSource.FirstPrompt);
                model.SelectedSessionRecord.Should().Be(current);
                model.Sessions.Should().Contain(current);
                model.ConversationMessages.Should().ContainSingle();
                var message = model.ConversationMessages[0];
                message.Body.Should().Be("Plan my autumn trip\nKeep the exact second line.");
                if (scenario is "unavailable") { message.AssistantResponse.Should().BeNull(); }
                else { message.AssistantResponse!.Body.Should().Be("Exact genuine answer"); }
                adapter.Calls.Should().Be(1);
                adapter.ObservedSources.Should().Equal(SessionNameSource.FirstPrompt);
                model.ComposerBody.Should().BeEmpty();
                var heading = view.FindControl<TextBlock>("ConversationHeading")!;
                heading.Text.Should().Be(current.Metadata.Name.Value);
                heading.IsEffectivelyVisible.Should().BeTrue();
                view.SetCompactPresentation(true);
                Dispatcher.UIThread.RunJobs();
                view.FindControl<TextBlock>("SessionSwitcherTitle")!.Text.Should().Be(current.Metadata.Name.Value);
                view.FindControl<TextBlock>("SessionSwitcherTitle")!.IsEffectivelyVisible.Should().BeTrue();
                await model.ReadConversationAsync();
                await model.ReadConversationAsync();
                (await f.Store.ReadMetadataAsync(initial.Authority.SessionId, f.Token)).Should().Be(current);
                adapter.Calls.Should().Be(1, "explicit reads never start title inference");
                f.Count("host_questions").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
                composed.Turns.IsQuiescent.Should().BeTrue();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task RevokedGeneratedNameCommitLeavesTheAlreadyRetainedAnswerUsable()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new StagedTitleAdapter(f, "generated");
            WindowsSqliteSessionWorkspaceTests.Access? access = null;
            var checkpoint = new InteractionTransactionCheckpoint
            {
                Commit = (connection, _) =>
                {
                    using var read = connection.CreateCommand();
                    read.CommandText = "SELECT json_extract(envelope,'$.Audit.ActionId') FROM security_audit_events ORDER BY sequence DESC LIMIT 1;";
                    if (string.Equals(read.ExecuteScalar() as string, "session.title.generated", StringComparison.Ordinal))
                    { access!.ControlRevision++; }
                },
            };
            f.Reopen(checkpoint);
            await using var composed = new Composition(f, adapter: adapter);
            access = composed.Access;
            var model = composed.Model;
            await model.RefreshAsync();
            await model.NewChatAsync();
            var target = model.SelectedSessionRecord!;
            model.ComposerBody = "Plan my autumn trip";
            await model.SubmitConversationAsync(PromptSubmissionMode.Queue);
            var page = await f.Store.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Token);
            page.Messages.Should().ContainSingle().Which.AssistantResponse!.Body.Should().Be("Exact genuine answer");
            var current = await f.Store.ReadMetadataAsync(target.Authority.SessionId, f.Token);
            current.Metadata!.NameSource.Should().Be(SessionNameSource.FirstPrompt);
            adapter.Calls.Should().Be(1);
        });
    }

    [Fact]
    public async Task AConfirmedUncommittedInterimNameFailureNeverBlocksOrReplaysTheUsableAnswer()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var checkpoint = new InteractionTransactionCheckpoint();
            f.Reopen(checkpoint);
            var adapter = new AnswerAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.NewChatAsync();
            var target = model.SelectedSessionRecord!;
            checkpoint.Audit = (_, _) =>
            {
                checkpoint.Audit = null;
                throw new IOException("Synthetic naming audit failure");
            };
            model.ComposerBody = "Original user request";
            await model.SubmitConversationAsync(PromptSubmissionMode.Queue);
            var messages = (await f.Store.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Token)).Messages;
            messages.Should().ContainSingle().Which.AssistantResponse!.Body.Should().Be("Host version: 1.0.0");
            adapter.Calls.Should().Be(1);
            await model.ReadConversationAsync();
            model.SelectedSessionRecord!.Metadata!.Name.Value.Should().Be("Original user request");
            model.SelectedSessionRecord.Metadata.NameSource.Should().Be(SessionNameSource.FirstPrompt);
            adapter.Calls.Should().Be(1);
        });
    }

    [Theory]
    [InlineData("manual")]
    [InlineData("delete-review")]
    public async Task UserControlStartingAtTheTitleCommitWinsWithoutRepeatingTheAnswer(string control)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new StagedTitleAdapter(f, "generated");
            SessionWorkspaceService? workspace = null;
            Task? manual = null;
            Task<SessionDispositionPreview>? preview = null;
            var started = false;
            var checkpoint = new InteractionTransactionCheckpoint
            {
                Commit = (connection, _) =>
                {
                    using var read = connection.CreateCommand();
                    read.CommandText = "SELECT json_extract(envelope,'$.Audit.ActionId') FROM security_audit_events ORDER BY sequence DESC LIMIT 1;";
                    if (started || !string.Equals(read.ExecuteScalar() as string, "session.title.generated", StringComparison.Ordinal)) { return; }
                    started = true;
                    var target = adapter.ObservedTargets[0];
                    if (control is "manual")
                    {
                        manual = workspace!.RenameAsync(target.Authority.SessionId, target.Authority.Generation,
                            target.Metadata!.Revision.Value, target.Metadata.Name, RequestOrigin.LocalUi, f.Token);
                    }
                    else
                    {
                        preview = workspace!.PreviewDispositionAsync(target.Authority.SessionId,
                            target.Authority.Generation, target.Metadata!.Revision.Value, f.Token);
                    }
                },
            };
            f.Reopen(checkpoint);
            await using var composed = new Composition(f, adapter: adapter);
            workspace = composed.Workspace;
            var model = composed.Model;
            await model.RefreshAsync();
            await model.NewChatAsync();
            var original = model.SelectedSessionRecord!;
            model.ComposerBody = "Original user prompt";
            await model.SubmitConversationAsync(PromptSubmissionMode.Queue);
            started.Should().BeTrue();
            if (manual is not null) { await manual; }
            var review = preview is null ? null : await preview;
            var current = await f.Store.ReadMetadataAsync(original.Authority.SessionId, f.Token);
            current.Metadata!.Name.Value.Should().Be("Original user prompt");
            current.Metadata.NameSource.Should().Be(control is "manual" ? SessionNameSource.Protected : SessionNameSource.FirstPrompt);
            (await f.Store.ReadConversationPageAsync(original.Authority.SessionId, null, 25, f.Token)).Messages
                .Should().ContainSingle().Which.AssistantResponse!.Body.Should().Be("Exact genuine answer");
            if (review is not null)
            {
                workspace.DiscardDispositionPreview(review);
                await model.ReadConversationAsync();
                (await f.Store.ReadMetadataAsync(original.Authority.SessionId, f.Token)).Metadata!.NameSource.Should().Be(SessionNameSource.Model);
            }
            adapter.Calls.Should().Be(1);
        });
    }

    private sealed class StagedTitleAdapter(InteractionStorageFixture storage, string scenario) : IModelTurnAdapter
    {
        internal int Calls { get; private set; }
        internal List<SessionNameSource> ObservedSources { get; } = [];
        internal List<SessionWorkspaceEntry> ObservedTargets { get; } = [];
        public async Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            CancellationToken token)
        {
            Calls++;
            var target = await storage.Store.ReadMetadataAsync(provenance.Request.SessionId, token);
            ObservedTargets.Add(target);
            ObservedSources.Add(target.Metadata!.NameSource);
            var captured = ModelToolProtocol.ReadContext(context.Span, provenance);
            captured.SessionTitleNonce.Should().NotBeNull();
            if (scenario is "unavailable") { return new(ModelTurnOutcome.Unavailable, provenance.Selection); }
            var answer = "Exact genuine answer\n<KoraSessionTitle v=1 id=" + captured.SessionTitleNonce
                + ">\n\"Autumn itinerary\"" + (scenario is "generated" ? "\n</KoraSessionTitle>" : "");
            return new(ModelTurnOutcome.Succeeded, provenance.Selection, new(answer, null));
        }
    }

    [Fact]
    public async Task NativeSessionsRunsOneQualifiedFakeThroughActualHostRegistryAndPrivateSqliteThenPresentsSeparateAssistant()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new AnswerAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            var window = new SessionsWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                model.ComposerBody = "What version did this host actually report?";
                window.FindControl<Button>("SubmitConversation")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.ConversationOperation;
                adapter.Calls.Should().Be(1);
                adapter.ToolCalls.Should().Be(1);
                var message = model.ConversationMessages.Single();
                message.Body.Should().Be("What version did this host actually report?");
                message.AssistantResponse!.Body.Should().Be("Host version: 1.0.0");
                model.ConversationStatus.Should().Be("Kora answered your message.");
                model.ShowsConversationStatus.Should().BeFalse("a completed answer is shown by the conversation itself");
                var stored = await f.Store.ReadConversationMessageAsync(f.Request.SessionId, message.Request.RequestId, f.Token);
                stored.Should().Be(message);
                model.ComposerBody.Should().BeEmpty();
                model.ComposerDirty.Should().BeFalse();
                f.Count("host_questions").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
                model.ConversationQuery = "1.0.0";
                await model.SearchConversationAsync();
                model.ConversationSearchMessages.Should().BeEmpty("All searches original USER / typed HOST fields and must not claim assistant-body search");
                model.ConversationRole = ConversationSearchRole.USER;
                await model.SearchConversationAsync();
                model.ConversationSearchMessages.Should().BeEmpty("USER search must not claim assistant-body search");
                model.ConversationRole = ConversationSearchRole.HOST;
                await model.SearchConversationAsync();
                model.ConversationSearchMessages.Should().BeEmpty("typed HOST search must not claim assistant-body search");
                model.ConversationRole = ConversationSearchRole.ASSISTANT;
                await model.SearchConversationAsync();
                model.ConversationSearchMessages.Should().ContainSingle("only explicit ASSISTANT search reads the retained answer body")
                    .Which.AssistantResponse!.Body.Should().Be("Host version: 1.0.0");
                window.ClosePrivate();
                model.ConversationMessages.Should().BeEmpty("private closure retires the immediate terminal projection as well as pages");
            }
            finally { window.ClosePrivate(); }
        });
    }

    [Fact]
    public async Task NewRequestUsesSameActualExecutionAndKeepsGenuineAnswerDistinctUntilPrivateClose()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var adapter = new AnswerAdapter();
        await using var composed = new Composition(f, adapter: adapter);
        using var composer = composed.NewComposer();
        composer.Body = "New original request";
        await composer.Create();
        composer.Review();
        await composer.Submit();
        composer.AssistantResponse!.Body.Should().Be("Host version: 1.0.0");
        composer.Body.Should().BeEmpty();
        composer.Submission.Should().NotBeNull();
        var retained = await f.Store.ReadConversationMessageAsync(composer.Target!.Authority.SessionId,
            composer.Submission!.RequestId, f.Token);
        retained.Body.Should().Be("New original request");
        retained.AssistantResponse.Should().Be(composer.AssistantResponse);
        adapter.Calls.Should().Be(1);
        composer.Dispose();
        composer.AssistantResponse.Should().BeNull();
        composer.CanSubmit.Should().BeFalse();
    }

    private sealed class AnswerAdapter : IModelTurnAdapter
    {
        internal int Calls { get; private set; }
        internal int ToolCalls { get; private set; }
        internal ProviderProfileTuple? Profile { get; private set; }
        public async Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            CancellationToken token)
        {
            Calls++;
            Profile = profile;
            var result = await invokeTool(ReadOnlyCapabilityCatalog.Version, "{}", token);
            result.Outcome.Should().Be(CapabilityOutcome.Succeeded);
            ToolCalls++;
            return new(ModelTurnOutcome.Succeeded, provenance.Selection, new("Host version: " + result.Version!.Version, null));
        }
    }
}
