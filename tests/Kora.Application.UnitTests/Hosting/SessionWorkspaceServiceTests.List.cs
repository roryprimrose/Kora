using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Hosting;

public sealed partial class SessionWorkspaceServiceTests
{
    [Fact]
    public async Task The_sessions_list_hides_empty_record_keeping_and_unnamed_sessions_but_keeps_conversations()
    {
        var store = new ContentListStore();
        var chat = store.Add("New chat");
        var emptyStartup = store.Add("Startup at sign-in");
        var usedStartup = store.Add("Startup at sign-in", content: true);
        var emptyUnnamed = store.Add(null);
        var usedUnnamed = store.Add(null, content: true);
        var service = Service(store);
        using var listener = Listen();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);

        var page = await service.ReadListAsync(null, 25, CancellationToken.None);

        page.Records.Should().BeEquivalentTo([chat, usedStartup, usedUnnamed]);
        page.Records.Should().NotContain([emptyStartup, emptyUnnamed]);
        page.Next.Should().BeNull();
        store.Checked.Should().BeEquivalentTo(new[] { emptyStartup, usedStartup, emptyUnnamed, usedUnnamed }
            .Select(entry => entry.Authority.SessionId.Value), "only possibly internal sessions are checked for content");
    }

    [Fact]
    public async Task Hidden_sessions_do_not_shorten_a_page_and_the_next_page_continues_after_the_last_listed_session()
    {
        var store = new ContentListStore();
        // Fixed identities order three hidden sessions first, so the third read fills more than a page and is trimmed.
        for (var index = 1; index <= 3; index++) { store.Add(null, id: Fixed(index)); }
        var visible = Enumerable.Range(4, 3).Select(index => store.Add("Chat " + index, id: Fixed(index))).ToArray();
        var service = Service(store);
        using var listener = Listen();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);

        var first = await service.ReadListAsync(null, 2, CancellationToken.None);
        var second = await service.ReadListAsync(first.Next, 2, CancellationToken.None);

        first.Records.Should().Equal(visible[0], visible[1]);
        first.Next.Should().Be(visible[1].Authority.SessionId.Value);
        second.Records.Should().Equal(visible[2]);
        second.Next.Should().BeNull();
    }

    [Fact]
    public async Task Reading_past_hidden_sessions_stops_at_a_bound_and_offers_the_next_page()
    {
        var store = new ContentListStore();
        for (var index = 0; index < 20; index++) { store.Add(null); }
        var service = Service(store);
        using var listener = Listen();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);

        var page = await service.ReadListAsync(null, 1, CancellationToken.None);

        page.Records.Should().BeEmpty();
        page.Next.Should().NotBeNull("more sessions remain beyond the bounded read");
        store.Reads.Should().Be(8);
    }

    [Fact]
    public async Task A_store_that_cannot_report_conversation_content_lists_every_session()
    {
        var store = new ListStore();
        var unnamed = store.Add(null);
        var service = Service(store);
        using var listener = Listen();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);

        (await service.ReadListAsync(null, 25, CancellationToken.None)).Records.Should().Equal(unnamed);
    }

    [Fact]
    public async Task Session_search_leaves_out_the_sessions_the_list_hides()
    {
        var store = new ContentListStore();
        var emptyStartup = store.Add("Startup at sign-in");
        var usedStartup = store.Add("Startup at sign-in", content: true);
        var emptyUnnamed = store.Add(null);
        var chat = store.Add("New chat");
        var service = Service(store);
        using var listener = Listen();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        Task<SessionListSearchPage> Search(SessionListSearchKind kind, string query) =>
            service.SearchListAsync(kind, SessionListFilter.All, query, null, 25, CancellationToken.None);

        (await Search(SessionListSearchKind.Browse, string.Empty)).Records.Should().BeEquivalentTo([usedStartup, chat]);
        (await Search(SessionListSearchKind.ExactName, "Startup at sign-in")).Records.Should().Equal(usedStartup);
        (await Search(SessionListSearchKind.ExactId, emptyUnnamed.Authority.SessionId.Value.ToString("D"))).Records.Should().BeEmpty();
        (await Search(SessionListSearchKind.ExactId, emptyStartup.Authority.SessionId.Value.ToString("D"))).Records.Should().BeEmpty();
        (await Search(SessionListSearchKind.ExactId, chat.Authority.SessionId.Value.ToString("D"))).Records.Should().Equal(chat);
    }

    private static Guid Fixed(int index) => new($"00000000-0000-0000-0000-{index:D12}");

    private static ActivityListener Listen()
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static SessionWorkspaceService Service(AudioControlTestStore store) =>
        new(store, new(store), new FullAccess(), NullLogger<SessionWorkspaceService>.Instance);

    private class ListStore : AudioControlTestStore
    {
        private readonly List<SessionWorkspaceEntry> entries = [];
        protected readonly HashSet<Guid> content = [];
        internal List<Guid> Checked { get; } = [];
        internal int Reads { get; private set; }

        internal SessionWorkspaceEntry Add(string? name, bool content = false, Guid? id = null)
        {
            var session = new HostId<SessionIdentity>(id ?? Guid.NewGuid());
            var entry = new SessionWorkspaceEntry(new WorkSessionAuthorization(session, new(1), true),
                name is null ? null : new SessionMetadata(session, new(1), new SessionName(name)));
            entries.Add(entry);
            if (content) { this.content.Add(session.Value); }
            return entry;
        }

        public override ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit,
            CancellationToken cancellationToken)
        {
            Reads++;
            var ordered = entries.OrderBy(entry => entry.Authority.SessionId.Value.ToString("D"), StringComparer.Ordinal)
                .Where(entry => after is null || string.CompareOrdinal(entry.Authority.SessionId.Value.ToString("D"), after.Value.ToString("D")) > 0)
                .ToArray();
            var records = ordered.Take(limit).ToArray();
            return ValueTask.FromResult(new SessionPage<SessionWorkspaceEntry>([.. records],
                ordered.Length > limit ? records[^1].Authority.SessionId.Value : null));
        }

        public override ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(entries.Single(entry => entry.Authority.SessionId == session));

    }

    private sealed class ContentListStore : ListStore, ISessionConversationPresence
    {
        public ValueTask<IReadOnlySet<Guid>> ReadSessionsWithConversationAsync(
            IReadOnlyCollection<HostId<SessionIdentity>> sessions, CancellationToken cancellationToken)
        {
            Checked.AddRange(sessions.Select(session => session.Value));
            return ValueTask.FromResult<IReadOnlySet<Guid>>(sessions.Select(session => session.Value).Where(content.Contains).ToHashSet());
        }
    }
}
