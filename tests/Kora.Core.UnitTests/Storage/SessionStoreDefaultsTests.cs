using AwesomeAssertions;

using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Core.UnitTests.Storage;

public sealed class SessionStoreDefaultsTests
{
    [Fact]
    public async Task RecoveryCannotFallBackToAnOrdinaryProfileWrite()
    {
        var backing = new ProfileStore();
        ISessionProviderProfileStore store = backing;
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var expected = new SessionProviderProfile(new(request.SessionId, new(1), true), 1,
            SessionProviderOverrides.Inherit, true) { RequiresFreshPick = true };
        await store.Invoking(value => value.RecoverProviderProfileAsync(request, expected,
            new(new(ProviderService.Local), SessionHostedProcessingAuthorization.ExistingSessionMode),
            static () => true, TestContext.Current.CancellationToken).AsTask()).Should().ThrowAsync<NotSupportedException>();
        backing.Writes.Should().Be(0);
    }

    [Fact]
    public async Task LegacyProfileOverloadsPreserveTheDestinationsProcessingDecision()
    {
        var backing = new ProfileStore();
        ISessionProviderProfileStore store = backing;
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var expected = new SessionProviderProfile(new(request.SessionId, new(1), true), 1,
            SessionProviderOverrides.Inherit, false, SessionHostedProcessingAuthorization.AllowEligibleHistory);
        var desired = new SessionProviderOverrides(ProviderService.Local);
        var result = await store.CommitProviderProfile(request, expected, desired, static () => true,
            TestContext.Current.CancellationToken);
        result.Desired.Serialize().Should().Be(desired.Serialize());
        result.HostedProcessing.Should().Be(expected.HostedProcessing);
        var classified = await store.CommitProviderProfile(request, result,
            new(SessionProviderOverrides.Inherit, result.HostedProcessing), static () => true, null,
            ProviderProfileChangeKind.UserSelection, TestContext.Current.CancellationToken);
        classified.HostedProcessing.Should().Be(expected.HostedProcessing);
        backing.Writes.Should().Be(2);
    }

    [Theory]
    [InlineData(ProviderProfileChangeKind.LegacyOllamaThinkingDefaultV1)]
    [InlineData((ProviderProfileChangeKind)99)]
    public async Task AnUnimplementedOrUnknownMigrationCannotFallBackToAnUnclassifiedWrite(ProviderProfileChangeKind kind)
    {
        var backing = new ProfileStore();
        ISessionProviderProfileStore store = backing;
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var expected = new SessionProviderProfile(new(request.SessionId, new(1), true), 1, SessionProviderOverrides.Inherit, false);
        var commit = () => store.CommitProviderProfile(request, expected,
            new(SessionProviderOverrides.Inherit, expected.HostedProcessing), static () => true, null, kind,
            TestContext.Current.CancellationToken).AsTask();
        if (kind == ProviderProfileChangeKind.LegacyOllamaThinkingDefaultV1)
        { await commit.Should().ThrowAsync<NotSupportedException>(); }
        else { await commit.Should().ThrowAsync<ArgumentOutOfRangeException>(); }
        backing.Writes.Should().Be(0);
    }

    [Fact]
    public async Task AStoreWithoutAutomaticNameProvenanceCannotFallBackToAManualRenameOrCreate()
    {
        var backing = new LegacyWorkspace();
        ISessionWorkspaceStore store = backing;
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        await store.Invoking(value => value.CreateAutomaticSessionAsync(request, static () => true,
            TestContext.Current.CancellationToken).AsTask()).Should().ThrowAsync<InvalidOperationException>();
        await store.Invoking(value => value.SetAutomaticSessionNameAsync(request,
            new(new(request.SessionId, new(1), true), null), new("Title"), SessionNameSource.FirstPrompt,
            "Title", null, static () => true, TestContext.Current.CancellationToken).AsTask())
            .Should().ThrowAsync<InvalidOperationException>();
        backing.ManualWrites.Should().Be(0);
    }

    [Fact]
    public async Task AStoreThatCannotCheckForActiveChatsNeverCreatesOrReportsNone()
    {
        var backing = new LegacyWorkspace();
        ISessionWorkspaceStore store = backing;
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        await store.Invoking(value => value.CreateAutomaticSessionIfNoActiveAsync(request, static () => true,
            TestContext.Current.CancellationToken).AsTask()).Should().ThrowAsync<InvalidOperationException>();
        await store.Invoking(value => value.HasListedActiveConversationAsync(TestContext.Current.CancellationToken).AsTask())
            .Should().ThrowAsync<InvalidOperationException>();
        backing.ManualWrites.Should().Be(0);
    }

    private sealed class ProfileStore : ISessionProviderProfileStore
    {
        internal int Writes { get; private set; }
        public ValueTask<SessionProviderProfile> ReadProviderProfile(HostId<SessionIdentity> session, CancellationToken token) =>
            throw new NotSupportedException();
        public ValueTask<SessionProviderProfile> CommitProviderProfile(HostRequest request, SessionProviderProfile expected,
            SessionProviderProfileUpdate update, Func<bool> admitted, SessionProviderProfile? source, CancellationToken token)
        {
            Writes++;
            return ValueTask.FromResult(expected with
            { Revision = expected.Revision + 1, Desired = update.Desired, HostedProcessing = update.HostedProcessing });
        }
    }

    private sealed class LegacyWorkspace : ISessionWorkspaceStore
    {
        internal int ManualWrites { get; private set; }
        public ValueTask<SessionWorkspaceEntry> CreateNamedSessionAsync(HostRequest request, SessionName name,
            Func<bool> canControl, CancellationToken token) { ManualWrites++; throw new NotSupportedException(); }
        public ValueTask<SessionWorkspaceEntry> RenameSessionAsync(HostRequest request, HostRevision generation, long revision,
            SessionName name, Func<bool> canControl, CancellationToken token) { ManualWrites++; throw new NotSupportedException(); }
        public ValueTask<SessionDispositionPreview> PreviewDispositionAsync(HostId<SessionIdentity> session, HostRevision generation, long revision, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview, Func<bool> canControl, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<HostTaskRecord> RecordControlIntentAsync(HostRequest request, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<HostTaskObservation?> ReadTaskAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<HostTaskObservation> CancelWaitingTaskAsync(HostRequest request, HostTaskCancellationTarget target, Func<bool> canControl, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<HostQuestionRecord>> ReadQuestionPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<HostTaskRecord>> ReadTaskPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<WorkSessionAuthorization> ChangeIdleLifecycleAsync(HostRequest request, HostRevision generation, bool active, Func<bool> canControl, CancellationToken token) => throw new NotSupportedException();
    }
}
