using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Hosting;

public sealed partial class SessionWorkspaceServiceTests
{
    [Fact]
    public async Task Chat_command_admission_uses_a_fresh_native_request_for_the_exact_session_and_writes_nothing()
    {
        using var f = new KoraEntryFixture();
        var target = new SessionWorkspaceEntry(f.Session, null);
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);

        var admission = await f.Service.AdmitKoraEntryAsync(target, "Kora, show status", f.Token);

        admission.Request.SessionId.Should().Be(f.Session.SessionId);
        admission.Request.Origin.Should().Be(RequestOrigin.LocalUi);
        admission.Request.InvocationId.Should().BeNull();
        admission.Request.RequestId.Should().NotBe(f.Request.RequestId);
        admission.Command.Should().Be("Kora, show status");
        (await f.Service.ReadKoraEntriesAsync(f.Session.SessionId, f.Token)).Should().BeEmpty();
        f.TaskWrites.Should().BeEmpty("admission and reads never record work");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_store_without_Kora_entries_truthfully_has_none_to_read(bool conversationStore)
    {
        using var f = conversationStore ? new ConversationOnlyFixture() : new Fixture();
        (await f.Service.ReadKoraEntriesAsync(f.Session.SessionId, f.Token)).Should().BeEmpty();
        f.TaskWrites.Should().BeEmpty();
    }

    [Theory]
    [InlineData("content", KoraEntryRetention.Content)]
    [InlineData("marker", KoraEntryRetention.Marker)]
    [InlineData("credential", KoraEntryRetention.Marker)]
    [InlineData("oversized", KoraEntryRetention.Marker)]
    public async Task Reply_content_is_kept_only_when_it_can_be_stored(string reply, KoraEntryRetention expected)
    {
        using var f = new KoraEntryFixture();
        var admission = new KoraEntryAdmission(new(new(Guid.NewGuid()), f.Session.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi),
            f.Session.Generation, 0, 0, DateTimeOffset.UtcNow, "Kora, show status");
        var title = reply is "oversized" ? new string('t', ConversationText.MaximumUtf16Characters + 1) : "Status";
        var body = reply is "credential" ? "-----BEGIN PRIVATE KEY-----\n" + new string('A', 64) + "\n-----END PRIVATE KEY-----" : "Ready";

        var entry = await f.Service.RetainKoraEntryAsync(admission,
            reply is "marker" ? KoraEntryRetention.Marker : KoraEntryRetention.Content,
            KoraEntryOutcome.Information, title, body, () => true, f.Token);

        entry.Retention.Should().Be(expected);
        f.AdmissionObserved.Should().BeTrue("the store's commit fence combines host control and the caller's admission");
        f.TaskWrites.Should().ContainSingle("the store commits the terminal receipt with the entry")
            .Which.Request.Should().Be(admission.Request);
    }

    // A conversation store that keeps the default: it has no Kora entries.
    private sealed class ConversationOnlyFixture : Fixture, ISessionConversationStore
    {
        public ValueTask<HostTaskRecord> RecordConversationCredentialRejectionAsync(HostRequest request, HostRevision generation, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationDraftSnapshot> ReadConversationDraftAsync(HostId<SessionIdentity> session, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationDraftSnapshot> CommitConversationDraftAsync(HostRequest control, ConversationDraftSnapshot expected, string? body, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationSubmissionReceipt> RetainConversationMessageAsync(HostRequest request, HostRevision generation, long expectedMetadataRevision, string body, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationSubmissionReceipt> CompleteConversationSubmissionAsync(HostRequest request, Kora.Core.Dependencies.ModelTurnOutcome outcome, Kora.Core.Dependencies.ModelTurnReason reason, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationPage> ReadConversationPageAsync(HostId<SessionIdentity> session, ConversationCursor? cursor, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationMessage> ReadConversationMessageAsync(HostId<SessionIdentity> session, HostId<RequestIdentity> request, CancellationToken token) => throw new NotSupportedException();
    }

    private sealed class KoraEntryFixture : Fixture, ISessionConversationStore
    {
        internal bool AdmissionObserved { get; private set; }
        public bool SupportsKoraEntries => true;

        public ValueTask<KoraEntryAdmission> AdmitKoraEntryAsync(HostRequest request, SessionWorkspaceEntry target,
            string command, CancellationToken token) =>
            ValueTask.FromResult(new KoraEntryAdmission(request, target.Authority.Generation, 0, 0, DateTimeOffset.UtcNow, command));

        public ValueTask<System.Collections.Immutable.ImmutableArray<KoraConversationEntry>> ReadKoraEntriesAsync(
            HostId<SessionIdentity> session, CancellationToken token) =>
            ValueTask.FromResult(System.Collections.Immutable.ImmutableArray<KoraConversationEntry>.Empty);

        public ValueTask<KoraConversationEntry> RetainKoraEntryAsync(KoraEntryAdmission admission, KoraEntryRetention retention,
            KoraEntryOutcome outcome, string title, string body, Func<bool> admitted, CancellationToken token)
        {
            AdmissionObserved = admitted();
            return ValueTask.FromResult(KoraConversationEntry.Create(admission, 1, admission.SubmittedAt, retention, outcome, title, body));
        }

        public ValueTask<HostTaskRecord> RecordConversationCredentialRejectionAsync(HostRequest request, HostRevision generation, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationDraftSnapshot> ReadConversationDraftAsync(HostId<SessionIdentity> session, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationDraftSnapshot> CommitConversationDraftAsync(HostRequest control, ConversationDraftSnapshot expected, string? body, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationSubmissionReceipt> RetainConversationMessageAsync(HostRequest request, HostRevision generation, long expectedMetadataRevision, string body, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationSubmissionReceipt> CompleteConversationSubmissionAsync(HostRequest request, Kora.Core.Dependencies.ModelTurnOutcome outcome, Kora.Core.Dependencies.ModelTurnReason reason, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationPage> ReadConversationPageAsync(HostId<SessionIdentity> session, ConversationCursor? cursor, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationMessage> ReadConversationMessageAsync(HostId<SessionIdentity> session, HostId<RequestIdentity> request, CancellationToken token) => throw new NotSupportedException();
    }
}
