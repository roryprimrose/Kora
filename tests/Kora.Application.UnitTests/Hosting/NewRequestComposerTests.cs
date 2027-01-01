using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Authorization;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Application.Voice;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Hosting;

[Collection("Host tracing")]
public sealed partial class NewRequestComposerTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    public NewRequestComposerTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();

    [Fact]
    public async Task FreshChatDoesNotReturnAnotherSessionsReceiptOrAnUnconfirmedCreation()
    {
        using var f = new Fixture { ForeignCreation = true };
        Task<NewChatReceipt> Create() => f.Workspace.CreateAutomaticChatWithReceiptAsync(RequestOrigin.LocalUi,
            TestContext.Current.CancellationToken);
        await FluentActions.Awaiting(Create).Should().ThrowAsync<InvalidDataException>();
        f.ForeignCreation = false;
        f.TerminalFailure = true;
        await FluentActions.Awaiting(Create).Should().ThrowAsync<IOException>();
        f.Records.Values.Should().HaveCount(2).And.OnlyContain(record => record.State == HostTaskState.IntentRecorded);
        f.ModelAdmissions.Should().Be(0);
    }

    [Fact]
    public async Task AutomaticChatIsCreatedOnlyWhenNoActiveChatIsListedAndRefusalIsRecordedAsDenied()
    {
        using var f = new Fixture { ListedActive = true };
        var token = TestContext.Current.CancellationToken;
        async Task<bool> Listed()
        {
            using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Request);
            return await f.Workspace.HasListedActiveChatAsync(token);
        }

        (await Listed()).Should().BeTrue();
        (await f.Workspace.CreateAutomaticChatIfNoActiveAsync(RequestOrigin.LocalUi, static () => true, token)).Should().BeNull();
        f.Creates.Should().Be(0);
        f.Records.Values.Should().ContainSingle().Which.State.Should().Be(HostTaskState.Denied);

        f.ListedActive = false;
        (await Listed()).Should().BeFalse();
        var receipt = await f.Workspace.CreateAutomaticChatIfNoActiveAsync(RequestOrigin.LocalUi, static () => true, token);
        receipt.Should().NotBeNull();
        receipt!.Session.Should().Be(f.Entry);
        f.Creates.Should().Be(1);
        f.Records.Values.Should().HaveCount(2).And.ContainSingle(record => record.State == HostTaskState.Succeeded)
            .Which.Request.SessionId.Should().Be(receipt.Session.Authority.SessionId);
    }

    [Fact]
    public async Task AutomaticChatIfNoneActiveRejectsAnotherSessionsReceiptAndARevokedAdmission()
    {
        using var f = new Fixture { ForeignCreation = true };
        var token = TestContext.Current.CancellationToken;

        await FluentActions.Awaiting(() => f.Workspace.CreateAutomaticChatIfNoActiveAsync(RequestOrigin.LocalUi,
            static () => true, token)).Should().ThrowAsync<InvalidDataException>();
        f.ForeignCreation = false;
        await FluentActions.Awaiting(() => f.Workspace.CreateAutomaticChatIfNoActiveAsync(RequestOrigin.LocalUi,
            static () => false, token)).Should().ThrowAsync<InvalidOperationException>();
        f.Creates.Should().Be(1);
        f.Records.Values.Should().NotContain(record => record.State == HostTaskState.Succeeded);
    }

    private sealed class Fixture : IDisposable, ISessionWorkspaceStore, ISessionConversationStore, IHostTaskStore, IModelTurnAdmission
    {
        internal AccessState Access { get; } = new();
        public bool IsQuiescent { get; set; } = true;
        internal DictationTestBuffer Buffer { get; } = new();
        internal SessionWorkspaceService Workspace { get; }
        internal SessionConversationService Conversation { get; }
        internal Dictionary<HostId<TaskIdentity>, HostTaskRecord> Records { get; } = [];
        internal SessionWorkspaceEntry? Entry { get; set; }
        internal ConversationMessage? Retained { get; private set; }
        internal HostRequest? Attempted { get; private set; }
        internal int Creates { get; private set; }
        internal int Retentions { get; private set; }
        internal int ModelAdmissions { get; private set; }
        internal int Rejections { get; private set; }
        internal int Writes { get; private set; }
        internal bool TerminalFailure { get; set; }
        internal bool CompletionFailure { get; set; }
        internal bool RejectionFailure { get; set; }
        internal bool ForeignCreation { get; set; }
        internal bool ForeignObservation { get; set; }
        internal Action? BeforeCreate { get; set; }
        internal Action? AfterCreate { get; set; }
        internal Action? BeforeRetain { get; set; }
        internal Action? AfterComplete { get; set; }
        internal Action? AfterRead { get; set; }
        internal Func<Task>? CreateWait { get; set; }
        internal Func<Task>? RetainWait { get; set; }
        internal string? ReadFault { get; set; }
        internal List<string> Messages { get; } = [];
        internal ConversationDraftSnapshot? Draft { get; set; }
        internal int Saves { get; private set; }
        internal Action? OnDraftRead { get; set; }
        internal Action? BeforeSave { get; set; }
        internal Action? AfterSave { get; set; }
        internal Func<Task>? SaveWait { get; set; }
        internal string? SaveFault { get; set; }
        internal ConversationMessage? ReuseOriginal { get; set; }
        internal int OriginalReads { get; private set; }
        internal Action? BeforeOriginalRead { get; set; }
        internal Func<Task>? OriginalReadWait { get; set; }

        internal Fixture()
        {
            var workspace = new SessionWorkspaceService(this, new(this), Access, NullLogger<SessionWorkspaceService>.Instance);
            Workspace = workspace;
            var conversation = new SessionConversationService(this, this, workspace, Access, this,
                TimeProvider.System, NullLogger<SessionConversationService>.Instance);
            Conversation = conversation;
        }

        internal Task<SessionWorkspaceEntry> CreateSession() =>
            Workspace.CreateAutomaticChatAsync(RequestOrigin.LocalUi, TestContext.Current.CancellationToken);

        internal ComposerDictationTarget CaptureDictationTarget(ComposerDictationDestination destination = ComposerDictationDestination.SessionComposer)
        {
            var control = Access.ControlRevision;
            return Buffer.Capture(destination, () => Access.CanInspect && Access.CanControl && Access.ControlRevision == control);
        }

        public Task<ModelTurnAdmission> AdmitAsync(ModelTurnChoice choice, ModelContextEnvelope context, ModelHandoffReview? review, CancellationToken token)
        {
            ModelAdmissions++;
            return Task.FromResult(new ModelTurnAdmission(new(ModelTurnOutcome.Unavailable, ModelTurnReason.UnregisteredModel)));
        }

        public ValueTask<HostTaskRecord> RecordControlIntentAsync(HostRequest request, CancellationToken token)
        {
            var intent = new HostTaskRecord(request, new(1), HostTaskState.IntentRecorded);
            Records.Add(request.TaskId, intent);
            Writes++;
            return ValueTask.FromResult(intent);
        }

        public ValueTask CommitAsync(HostTaskRecord record, long revision, CancellationToken token)
        {
            if (TerminalFailure) { throw new IOException("terminal receipt unavailable"); }
            Records[record.Request.TaskId] = record;
            Writes++;
            return ValueTask.CompletedTask;
        }

        public ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken token)
        {
            AfterRead?.Invoke();
            if (ReadFault is "readback-cancel") { throw new OperationCanceledException("readback cancellation"); }
            if (ReadFault is "readback-metadata") { return ValueTask.FromResult(Entry! with { Metadata = Entry!.Metadata! with { Revision = new(2) } }); }
            return ValueTask.FromResult(Entry ?? throw new IOException("No exact durable target"));
        }

        public ValueTask<HostTaskObservation?> ReadTaskAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task, CancellationToken token)
        {
            AfterRead?.Invoke();
            var record = Records.GetValueOrDefault(task);
            if (ForeignObservation) { record = new(HostRequest.Create(RequestOrigin.LocalUi), new(2), HostTaskState.Succeeded); }
            if (ReadFault is "readback-task") { record = null; }
            if (ReadFault is "readback-state") { record = new(record!.Request, record.Revision, HostTaskState.Denied); }
            if (ReadFault is "readback-revision") { record = new(record!.Request, new(3), record.State); }
            return ValueTask.FromResult<HostTaskObservation?>(record is null ? null : new(record, new(1), "host", true, null));
        }

        public ValueTask<HostTaskRecord> RecordConversationCredentialRejectionAsync(HostRequest request, HostRevision generation, Func<bool> admitted, CancellationToken token)
        {
            if (RejectionFailure) { throw new IOException("required rejection audit unavailable"); }
            Rejections++;
            return ValueTask.FromResult(new HostTaskRecord(request, new(2), HostTaskState.Denied));
        }

        public ValueTask<ConversationSubmissionReceipt> CompleteConversationSubmissionAsync(HostRequest request,
            ModelTurnOutcome outcome, ModelTurnReason reason, Func<bool> admitted, CancellationToken token)
        {
            if (CompletionFailure) { throw new IOException("terminal audit unavailable"); }
            Retained = Retained! with { Revision = 2, Outcome = outcome, Reason = reason };
            var task = Records[Retained.Request.TaskId].Next(Retained.ExpectedTaskState);
            Records[task.Request.TaskId] = task;
            AfterComplete?.Invoke();
            return ValueTask.FromResult(new ConversationSubmissionReceipt(Retained, task));
        }

        public ValueTask<SessionWorkspaceEntry> CreateNamedSessionAsync(HostRequest request, SessionName name, Func<bool> admitted, CancellationToken token) =>
            CreateEntry(request, name, SessionNameSource.Protected, admitted);

        public async ValueTask<NewChatReceipt> CreateAutomaticSessionAsync(HostRequest request, Func<bool> admitted, CancellationToken token)
        {
            var entry = await CreateEntry(request, new(SessionName.Default), SessionNameSource.AutomaticPlaceholder, admitted);
            return new(entry, new(entry.Authority, 0, 0, [], null), Kora.Core.Authorization.SessionPermission.SessionPermissionPolicy.Default(entry.Authority));
        }

        internal bool ListedActive { get; set; }

        public ValueTask<bool> HasListedActiveConversationAsync(CancellationToken token) => ValueTask.FromResult(ListedActive);

        public async ValueTask<NewChatReceipt?> CreateAutomaticSessionIfNoActiveAsync(HostRequest request, Func<bool> admitted,
            CancellationToken token) =>
            ListedActive ? null : await CreateAutomaticSessionAsync(request, admitted, token);

        private async ValueTask<SessionWorkspaceEntry> CreateEntry(HostRequest request, SessionName name, SessionNameSource source,
            Func<bool> admitted)
        {
            Creates++;
            if (CreateWait is { } wait) { await wait(); }
            BeforeCreate?.Invoke();
            if (!admitted()) { throw new InvalidOperationException("commit admission revoked"); }
            var id = ForeignCreation ? new HostId<SessionIdentity>(Guid.NewGuid()) : request.SessionId;
            Entry = new(new(id, new(1), true), new(id, new(1), name) { NameSource = source });
            AfterCreate?.Invoke();
            return Entry;
        }

        public ValueTask<SessionWorkspaceEntry> SetAutomaticSessionNameAsync(HostRequest request, SessionWorkspaceEntry expected,
            SessionName name, SessionNameSource source, string? prompt, ConversationMessage? answer, Func<bool> admitted, CancellationToken token)
        {
            if (Entry != expected || !admitted()) { throw new InvalidOperationException("Automatic name source changed."); }
            Entry = expected with { Metadata = new(expected.Authority.SessionId, new(expected.Metadata!.Revision.Value + 1), name)
                { NameSource = source } };
            Records[request.TaskId] = Records[request.TaskId].Next(HostTaskState.Succeeded);
            return ValueTask.FromResult(Entry);
        }

        public async ValueTask<ConversationSubmissionReceipt> RetainConversationMessageAsync(HostRequest request, HostRevision generation,
            long revision, string body, Func<bool> admitted, CancellationToken token)
        {
            Retentions++;
            Attempted = request;
            if (RetainWait is { } wait) { await wait(); }
            BeforeRetain?.Invoke();
            if (!admitted()) { throw new InvalidOperationException("commit admission revoked"); }
            Retained = new(Attempted, generation, 1, 1, DateTimeOffset.UnixEpoch, body, null, null);
            var task = new HostTaskRecord(Attempted, new(1), HostTaskState.IntentRecorded);
            Records.Add(task.Request.TaskId, task);
            return new(Retained, task);
        }

        public void Dispose() => Buffer.Dispose();
        public ValueTask<IReadOnlyList<HostTaskRecord>> ReadIncompleteAsync(int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<HostTaskRecord?> ReadTaskAsync(HostId<TaskIdentity> task, CancellationToken token) => ValueTask.FromResult(Records.GetValueOrDefault(task));
        public ValueTask<SessionDispositionPreview> PreviewDispositionAsync(HostId<SessionIdentity> session, HostRevision generation, long revision, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<HostTaskObservation> CancelWaitingTaskAsync(HostRequest request, HostTaskCancellationTarget target, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> RenameSessionAsync(HostRequest request, HostRevision generation, long revision, SessionName name, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<Kora.Core.Interaction.HostQuestionRecord>> ReadQuestionPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<HostTaskRecord>> ReadTaskPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<WorkSessionAuthorization> ChangeIdleLifecycleAsync(HostRequest request, HostRevision generation, bool active, Func<bool> admitted, CancellationToken token)
        {
            Entry = Entry! with { Authority = Entry!.Authority with { Generation = new(generation.Value + 1), IsActive = active } };
            return ValueTask.FromResult(Entry.Authority);
        }
        public ValueTask<ConversationDraftSnapshot> ReadConversationDraftAsync(HostId<SessionIdentity> session, CancellationToken token)
        {
            OnDraftRead?.Invoke();
            Draft ??= new(Entry!.Authority, new(session, 0, null));
            return ValueTask.FromResult(Draft);
        }
        public async ValueTask<ConversationDraftSnapshot> CommitConversationDraftAsync(HostRequest request, ConversationDraftSnapshot expected, string? body, Func<bool> admitted, CancellationToken token)
        {
            Saves++;
            if (SaveWait is { } wait) { await wait(); }
            BeforeSave?.Invoke();
            if (!admitted() || Draft?.Draft != expected.Draft || Entry != expected.ExpectedTarget)
            { throw new InvalidOperationException("Exact Save admission revoked"); }
            if (SaveFault is "audit") { throw new IOException("mandatory save audit unavailable"); }
            Draft = new(Entry!.Authority, new(request.SessionId, checked(expected.Draft.Revision + 1), body));
            Records[request.TaskId] = Records[request.TaskId].Next(HostTaskState.Succeeded);
            AfterSave?.Invoke();
            if (SaveFault is "readback") { throw new IOException("physical commit readback unconfirmed"); }
            var receipt = Draft with { ExpectedTarget = expected.ExpectedTarget };
            return SaveFault switch
            {
                "session" => receipt with { Session = receipt.Session with { Generation = new(2) } },
                "target" => receipt with { ExpectedTarget = null },
                "draft-session" => receipt with { Draft = receipt.Draft with { SessionId = new(Guid.NewGuid()) } },
                "revision" => receipt with { Draft = receipt.Draft with { Revision = receipt.Draft.Revision + 1 } },
                "body" => receipt with { Draft = receipt.Draft with { Body = "wrong receipt" } },
                _ => receipt,
            };
        }
        public ValueTask<ConversationPage> ReadConversationPageAsync(HostId<SessionIdentity> session, ConversationCursor? cursor, int limit, CancellationToken token) => throw new NotSupportedException();
        public async ValueTask<ConversationMessage> ReadConversationMessageAsync(HostId<SessionIdentity> session,
            HostId<RequestIdentity> request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (Retained is { } retained && retained.Request.SessionId == session && retained.Request.RequestId == request)
            { return retained; }
            OriginalReads++;
            if (OriginalReadWait is { } wait) { await wait(); }
            BeforeOriginalRead?.Invoke();
            token.ThrowIfCancellationRequested();
            var original = ReuseOriginal ?? Retained
                ?? throw new InvalidDataException("Original is omitted, private, tombstoned or unavailable.");
            if (original.Request.SessionId != session || original.Request.RequestId != request)
            { throw new InvalidDataException("The requested exact original is not retained."); }
            return original;
        }
    }

    private sealed class AccessState : ISessionWorkspaceAccess
    {
        public bool CanInspect { get; set; } = true;
        public bool CanControl { get; set; } = true;
        public long ControlRevision { get; set; } = 1;
    }
}
