using Avalonia.Controls;
using Avalonia.Input;

using AwesomeAssertions;

using Kora.Core.Authorization;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task CompactSearchPagesByKeyboardWithoutChangingChatSearchOrSavedBaseline(bool done, bool compactFirst)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            for (var index = 0; index < 26; index++)
            { await WindowsSqliteConversationTests.Submit(f, f.Request.SessionId, "marker original " + index); }
            var saved = await WindowsSqliteConversationTests.Save(f,
                await f.Store.ReadConversationDraftAsync(f.Request.SessionId, f.Token), "saved baseline");
            await using var composed = new Composition(f);
            if (done)
            {
                await composed.Workspace.ChangeLifecycleAsync(f.Request.SessionId, new(1), false, RequestOrigin.LocalUi, f.Token);
            }
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var workspace = new ChatTestWindow(model, owner);
            var compact = new CompactSessionWindow(model, owner);
            workspace.Show();
            compact.Show();
            try
            {
                model.SelectedSessionRecord.Should().BeNull();
                model.ConversationSearchMessages.Should().BeEmpty();
                await model.RefreshAsync();
                var target = model.Sessions.Single();
                await model.SelectAsync(target);
                await model.ReadConversationAsync();
                target.Authority.IsActive.Should().Be(!done);
                model.CanCompose.Should().Be(!done);
                model.ComposerBody.Should().Be(done ? string.Empty : "saved baseline");
                model.ComposerDirty.Should().Be(!done, "opening an Active conversation restores its saved unsent text; a Done one keeps it until resumed");
                model.ComposerBody = "dirty independent";
                var expectedInput = done ? string.Empty : "dirty independent";
                model.ComposerBody.Should().Be(expectedInput, "Done conversations reject edits");
                var before = await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token);
                var audit = WindowsSqliteConversationTests.AuditText(f);
                var field = compact.FindControl<TextBox>("ConversationQuery")!;
                field.Text = "marker";
                model.ContentQuery.Should().BeEmpty();
                model.ConversationSearchMessages.Should().BeEmpty();
                Click(compact, "SearchConversation");
                await compact.ConversationOperation;
                model.ConversationSearchMessages.Should().HaveCount(25);
                compact.FindControl<ListBox>("ConversationSearchResults")!.ItemsSource!.Cast<ConversationMessage>()
                    .Should().Equal(model.ConversationSearchMessages);
                model.CanNextConversationSearch.Should().BeTrue();
                compact.FindControl<Button>("NextConversationSearch")!.IsEnabled.Should().BeTrue();
                Click(compact, "NextConversationSearch");
                await compact.ConversationOperation;
                model.ConversationSearchMessages.Single().Sequence.Should().Be(26);
                model.CanNextConversationSearch.Should().BeFalse();
                model.ConversationSearchStatus.Should().BeEmpty("a search with matches is routine");
                model.ComposerBody.Should().Be(expectedInput);
                model.ComposerDirty.Should().Be(!done);
                model.CanSubmitConversation.Should().Be(!done);
                field.Focus();
                var escape = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape };
                field.RaiseEvent(escape);
                escape.Handled.Should().BeTrue();
                field.IsFocused.Should().BeTrue();
                compact.IsVisible.Should().BeTrue();
                workspace.IsVisible.Should().BeTrue();
                model.ConversationQuery.Should().BeEmpty();
                model.ConversationSearchMessages.Should().BeEmpty();
                model.ConversationQuery = "Unavailable";
                field.Text.Should().Be("Unavailable");
                field.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
                await compact.ConversationOperation;
                model.ConversationSearchMessages.Should().HaveCount(25);
                Click(compact, "ClearConversationSearch");
                model.ConversationQuery.Should().BeEmpty();
                field.Text = "marker";
                field.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
                await compact.ConversationOperation;
                var first = compactFirst ? (Window)compact : workspace;
                first.Close();
                model.ConversationSearchMessages.Should().HaveCount(25);
                model.ConversationQuery.Should().Be("marker");
                model.ContentQuery.Should().BeEmpty();
                if (compactFirst) { model.ClearConversationSearch(); }
                else { Click(compact, "ClearConversationSearch"); }
                model.SelectedSessionRecord.Should().Be(target);
                model.ComposerBody.Should().Be(expectedInput);
                model.CanCompose.Should().Be(!done);
                if (!done)
                {
                    model.ComposerBody = "saved baseline";
                    model.ComposerDirty.Should().BeTrue("nonempty unsent text is never treated as saved");
                }
                (await f.Store.ReadConversationDraftAsync(f.Request.SessionId, f.Token))
                    .Should().Be(saved with { Session = target.Authority });
                (await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token)).Should().Be(before);
                WindowsSqliteConversationTests.AuditText(f).Should().Be(audit);
                f.Count("host_questions").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
                if (done)
                {
                    await model.ChangeNativeLifecycleAsync(target, true, static () => true);
                    model.SelectedSessionRecord!.Authority.SessionId.Should().Be(target.Authority.SessionId);
                    model.CanCompose.Should().BeTrue(model.Status);
                    model.ComposerBody.Should().Be("saved baseline");
                    model.ComposerDirty.Should().BeTrue();
                }
            }
            finally { owner.Revoke(); }
        });
    }

    [Theory]
    [InlineData("private")]
    [InlineData("control")]
    [InlineData("lifecycle")]
    [InlineData("metadata")]
    public async Task CompletedSharedSearchClearsOnObservedPrivateOrExactSourceRevocation(string revoke)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await WindowsSqliteConversationTests.Submit(f, f.Request.SessionId, "marker original");
            await using var composed = new Composition(f);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var compact = new CompactSessionWindow(model, owner);
            compact.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ConversationQuery = "marker";
                model.ConversationSubmittedFrom = f.Time.Now.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
                model.ConversationSubmittedThrough = model.ConversationSubmittedFrom;
                model.ConversationTaskStateChoice = model.ConversationTaskStates.Single(option => option.Value == HostTaskState.Unavailable);
                await model.SearchConversationAsync();
                model.ConversationSearchMessages.Should().ContainSingle();
                switch (revoke)
                {
                    case "private": composed.Access.CanInspect = false; break;
                    case "control": composed.Access.ControlRevision++; break;
                    case "lifecycle":
                        await composed.Workspace.ChangeLifecycleAsync(f.Request.SessionId, new(1), false, RequestOrigin.LocalUi, f.Token);
                        break;
                    case "metadata":
                        await composed.Workspace.RenameAsync(f.Request.SessionId, new(1), 1, new SessionName("changed"), RequestOrigin.LocalUi, f.Token);
                        break;
                }
                await model.RefreshWorkAsync();
                model.ConversationQuery.Should().BeEmpty(model.Status);
                model.ConversationSubmittedFrom.Should().BeEmpty();
                model.ConversationSubmittedThrough.Should().BeEmpty();
                model.ConversationTaskStateChoice.Value.Should().BeNull();
                model.ConversationSearchMessages.Should().BeEmpty();
                compact.FindControl<TextBox>("ConversationQuery")!.Text.Should().BeNullOrEmpty();
                compact.FindControl<ListBox>("ConversationSearchResults")!.ItemCount.Should().Be(0);
            }
            finally { owner.Revoke(); }
        });
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("escape")]
    [InlineData("edit")]
    [InlineData("role")]
    [InlineData("from")]
    [InlineData("through")]
    [InlineData("task-state")]
    [InlineData("private")]
    [InlineData("control")]
    [InlineData("owner")]
    [InlineData("selection")]
    [InlineData("lifecycle")]
    public async Task SharedSearchFencesDelayedReaderAfterCancellationOrExactPrivateSourceLoss(string revoke)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await WindowsSqliteConversationTests.Submit(f, f.Request.SessionId, "marker original");
            var original = f.Request.SessionId;
            var snapshot = await f.Store.ReadConversationPageAsync(original, null, 50, f.Token);
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            await WindowsSqliteConversationTests.FinishInitial(f);
            var release = new TaskCompletionSource<ConversationPage>();
            CancellationToken observed = default;
            var reader = new SearchReader((session, cursor, limit, token) =>
                {
                    session.Should().Be(original);
                    cursor.Should().BeNull();
                    limit.Should().Be(50);
                    observed = token;
                    return new ValueTask<ConversationPage>(release.Task);
                });
            await using var composed = new Composition(f, conversationReader: reader);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var compact = new CompactSessionWindow(model, owner);
            compact.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
                model.ComposerBody = "dirty independent";
                compact.FindControl<TextBox>("ConversationQuery")!.Text = "marker";
                reader.Reads.Should().Be(0, "opening and typing never read bodies");
                Click(compact, "SearchConversation");
                var pending = compact.ConversationOperation;
                pending.IsCompleted.Should().BeFalse();
                compact.FindControl<Button>("CancelConversationSearch")!.IsEnabled.Should().BeTrue();
                switch (revoke)
                {
                    case "cancel": Click(compact, "CancelConversationSearch"); break;
                    case "escape": compact.FindControl<TextBox>("ConversationQuery")!.RaiseEvent(
                        new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape }); break;
                    case "edit": compact.FindControl<TextBox>("ConversationQuery")!.Text = "new query"; break;
                    case "role": model.ConversationRole = ConversationSearchRole.HOST; break;
                    case "from": model.ConversationSubmittedFrom = "2026-10-01T00:00:00.0000000+00:00"; break;
                    case "through": compact.FindControl<TextBox>("ConversationSubmittedThrough")!.Text = "2026-10-31T00:00:00.0000000+00:00"; break;
                    case "task-state": model.ConversationTaskStateChoice =
                        model.ConversationTaskStates.Single(option => option.Value == HostTaskState.Unavailable); break;
                    case "private": composed.Access.CanInspect = false; break;
                    case "control": composed.Access.ControlRevision++; break;
                    case "owner": owner.Revoke(); break;
                    case "selection":
                        model.DecideComposerDraft = () => Task.FromResult(ComposerDraftDecision.Discard);
                        await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId != original));
                        break;
                    case "lifecycle":
                        await composed.Workspace.ChangeLifecycleAsync(original, new(1), false, RequestOrigin.LocalUi, f.Token);
                        await model.RefreshWorkAsync();
                        break;
                }
                if (revoke is "cancel" or "escape" or "edit" or "role" or "from" or "through" or "task-state" or "owner" or "selection" or "lifecycle")
                { observed.IsCancellationRequested.Should().BeTrue(); }
                reader.Reads.Should().Be(1, "query/filter edits must never schedule another read");
                release.SetResult(snapshot);
                await pending;
                model.ConversationSearchMessages.Should().BeEmpty();
                model.CanNextConversationSearch.Should().BeFalse();
                model.CanCancelConversationSearch.Should().BeFalse();
                model.ConversationQuery.Should().Be(revoke switch
                { "edit" => "new query", "role" or "from" or "through" or "task-state" => "marker", _ => string.Empty });
                model.ConversationRole.Should().Be(revoke is "role" ? ConversationSearchRole.HOST : ConversationSearchRole.All);
                compact.FindControl<ComboBox>("ConversationRole")!.SelectedItem.Should().Be(model.ConversationRole);
                compact.FindControl<TextBox>("ConversationQuery")!.Text.Should().Be(model.ConversationQuery);
                if (revoke is "cancel" or "escape" or "edit" or "role" or "from" or "through" or "task-state" or "lifecycle")
                { model.ComposerBody.Should().Be("dirty independent"); }
            }
            finally { owner.Revoke(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedSearchRevokesQueryOnUnavailableOrChangedConversationSource(bool snapshotChanged)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var reader = new SearchReader((_, _, _, _) =>
            throw (snapshotChanged ? new ConversationSnapshotChangedException() : new IOException("private unavailable marker")));
        await using var composed = new Composition(f, conversationReader: reader);
        await composed.Model.RefreshAsync();
        await composed.Model.SelectAsync(composed.Model.Sessions.Single());
        composed.Model.ComposerBody = "dirty independent";
        composed.Model.ConversationQuery = "marker";
        await composed.Model.SearchConversationAsync();
        composed.Model.ConversationSearchMessages.Should().BeEmpty();
        composed.Model.ConversationQuery.Should().BeEmpty();
        composed.Model.ConversationSearchStatus.Should().Contain(snapshotChanged ? "conversation changed while Kora was searching" : "couldn't search this conversation");
        composed.Model.ComposerBody.Should().Be("dirty independent");
    }

    private sealed partial class SearchReader(
        Func<HostId<SessionIdentity>, ConversationCursor?, int, CancellationToken, ValueTask<ConversationPage>> read,
        Func<HostId<SessionIdentity>, CancellationToken, ValueTask<ConversationDraftSnapshot>>? readDraft = null,
        Func<HostId<SessionIdentity>, CancellationToken, ValueTask<SessionWorkspaceEntry>>? readMetadata = null,
        Func<HostId<SessionIdentity>, HostId<RequestIdentity>, CancellationToken, ValueTask<ConversationMessage>>? readMessage = null)
        : ISessionWorkspaceStore, ISessionConversationStore
    {
        // Opening and closing a conversation also read and save its unsent text; a reader over the real store uses that store for it.
        private readonly object? source = read.Target;
        private readonly Func<HostId<SessionIdentity>, CancellationToken, ValueTask<ConversationDraftSnapshot>>? readDraft =
            readDraft ?? (read.Target is ISessionConversationStore store ? store.ReadConversationDraftAsync : null);
        private readonly Func<HostId<SessionIdentity>, CancellationToken, ValueTask<SessionWorkspaceEntry>>? readMetadata =
            readMetadata ?? (read.Target is ISessionWorkspaceStore store ? store.ReadMetadataAsync : null);
        internal int Reads { get; private set; }
        internal int DraftReads { get; private set; }
        internal bool DenyReads { get; set; }
        internal bool DenyDraftReads { get; set; }
        internal Func<Task>? AfterDraftRead { get; set; }
        public ValueTask<ConversationPage> ReadConversationPageAsync(HostId<SessionIdentity> session, ConversationCursor? cursor,
            int limit, CancellationToken token)
        {
            Reads++;
            if (DenyReads) { throw new IOException("Synthetic source-read denial."); }
            return read(session, cursor, limit, token);
        }

        public async ValueTask<ConversationDraftSnapshot> ReadConversationDraftAsync(HostId<SessionIdentity> session, CancellationToken token)
        {
            DraftReads++;
            if (DenyReads || DenyDraftReads) { throw new IOException("Synthetic draft-read denial."); }
            var result = await (readDraft ?? throw new NotSupportedException())(session, token);
            if (AfterDraftRead is { } after) { await after(); }
            return result;
        }
        public ValueTask<ConversationMessage> ReadConversationMessageAsync(HostId<SessionIdentity> session, HostId<RequestIdentity> request, CancellationToken token) =>
            (readMessage ?? throw new NotSupportedException())(session, request, token);
        public ValueTask<HostTaskRecord> RecordConversationCredentialRejectionAsync(HostRequest request, HostRevision generation, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationDraftSnapshot> CommitConversationDraftAsync(HostRequest control, ConversationDraftSnapshot expected, string? body, Func<bool> admitted, CancellationToken token) =>
            (source as ISessionConversationStore ?? throw new NotSupportedException()).CommitConversationDraftAsync(control, expected, body, admitted, token);
        public ValueTask<ConversationSubmissionReceipt> RetainConversationMessageAsync(HostRequest request, HostRevision generation, long expectedMetadataRevision, string body, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationSubmissionReceipt> CompleteConversationSubmissionAsync(HostRequest request, ModelTurnOutcome outcome, ModelTurnReason reason, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionDispositionPreview> PreviewDispositionAsync(HostId<SessionIdentity> session, HostRevision expectedGeneration, long expectedMetadataRevision, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview, Func<bool> canControl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<HostTaskRecord> RecordControlIntentAsync(HostRequest request, CancellationToken cancellationToken) =>
            (source as ISessionWorkspaceStore ?? throw new NotSupportedException()).RecordControlIntentAsync(request, cancellationToken);
        public ValueTask<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken cancellationToken) =>
            (readMetadata ?? throw new NotSupportedException())(session, cancellationToken);
        public ValueTask<HostTaskObservation?> ReadTaskAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<HostTaskObservation> CancelWaitingTaskAsync(HostRequest control, HostTaskCancellationTarget target, Func<bool> canControl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> CreateNamedSessionAsync(HostRequest request, SessionName name, Func<bool> canControl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> RenameSessionAsync(HostRequest request, HostRevision expectedGeneration, long expectedMetadataRevision, SessionName name, Func<bool> canControl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionPage<HostQuestionRecord>> ReadQuestionPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionPage<HostTaskRecord>> ReadTaskPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<WorkSessionAuthorization> ChangeIdleLifecycleAsync(HostRequest request, HostRevision expectedGeneration, bool active, Func<bool> canControl, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
