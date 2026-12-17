using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests.Diagnostics;

public sealed partial class DurableEvidenceQueryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Aggregation_returns_an_explicit_lower_bound_when_its_page_or_group_budget_is_exhausted(bool groupBudget)
    {
        using var listener = Listen();
        using var host = Root();
        var fixture = new Fixture();
        var batch = Batch(129);
        fixture.Reader.OnRead = () => fixture.Reader.Batch = batch with
        {
            Candidates = batch.Candidates.Where(candidate =>
                candidate.Position.CommittedTicks > (fixture.Reader.Checkpoint?.After?.CommittedTicks ?? 0))
                .Select(candidate => candidate with { Record = candidate.Record with
                { CommittedUtc = fixture.Clock.Now.AddDays(-candidate.Position.CommittedTicks) } }).ToArray(),
        };
        var result = await new EvidenceAggregation(fixture.Service).ReadAsync(
            new() { Source = EvidenceSource.Log, Limit = groupBudget ? 50 : 1 },
            groupBudget ? EvidenceGrouping.Day : EvidenceGrouping.Level, TestContext.Current.CancellationToken);
        result.Count.Should().Be(128);
        result.Complete.Should().BeFalse();
        result.Status.Should().Be(EvidencePageStatus.ScanLimitReached);
        result.PagesRead.Should().Be(groupBudget ? 3 : EvidenceAggregation.MaximumPages);
        result.Groups.Should().HaveCount(groupBudget ? EvidenceAggregation.MaximumGroups : 1);
        if (groupBudget) { result.Cursor.Should().BeNull(); }
        else { result.Cursor.Should().NotBeNull(); }
    }

    [Fact]
    public async Task Aggregation_keeps_an_earlier_source_gap_visible_after_a_successful_final_page()
    {
        using var listener = Listen();
        using var host = Root();
        var fixture = new Fixture();
        var batch = Batch(2);
        fixture.Reader.OnRead = () => fixture.Reader.Batch = batch with
        {
            Candidates = batch.Candidates.Where(candidate =>
                candidate.Position.CommittedTicks > (fixture.Reader.Checkpoint?.After?.CommittedTicks ?? 0)).ToArray(),
            Status = fixture.Reader.Calls == 1 ? EvidencePageStatus.Partial : EvidencePageStatus.Available,
        };
        var result = await new EvidenceAggregation(fixture.Service).ReadAsync(
            new() { Source = EvidenceSource.Log, Limit = 1 }, EvidenceGrouping.Source, TestContext.Current.CancellationToken);
        result.Count.Should().Be(2);
        result.Groups.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, long>("Log", 2));
        result.Complete.Should().BeFalse();
        result.Status.Should().Be(EvidencePageStatus.Partial);
    }

    [Fact]
    public async Task Aggregation_counts_the_complete_snapshot_not_just_the_first_page()
    {
        using var listener = Listen();
        using var host = Root();
        var fixture = new Fixture();
        var batch = Batch(5);
        fixture.Reader.OnRead = () =>
        {
            var remaining = batch.Candidates.Where(candidate =>
                candidate.Position.CommittedTicks > (fixture.Reader.Checkpoint?.After?.CommittedTicks ?? 0)).ToArray();
            fixture.Reader.Batch = batch with { Candidates = remaining };
        };
        var result = await new EvidenceAggregation(fixture.Service).ReadAsync(
            new() { Source = EvidenceSource.Log, Limit = 2 }, EvidenceGrouping.Level, TestContext.Current.CancellationToken);
        result.Count.Should().Be(5);
        result.PagesRead.Should().Be(3);
        result.Groups.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, long>("Information", 5));
        result.Complete.Should().BeTrue();
        result.Cursor.Should().BeNull();
    }

    [Fact]
    public async Task Aggregation_never_labels_unavailable_or_partial_results_as_exact()
    {
        using var listener = Listen();
        using var host = Root();
        foreach (var status in new[] { EvidencePageStatus.Partial, EvidencePageStatus.Unavailable })
        {
            var fixture = new Fixture();
            fixture.Reader.Batch = Batch(1) with { Status = status };
            var result = await new EvidenceAggregation(fixture.Service).ReadAsync(
                new() { Source = EvidenceSource.Log }, EvidenceGrouping.Action, TestContext.Current.CancellationToken);
            result.Count.Should().Be(1);
            result.Groups.Should().ContainKey("Not recorded");
            result.Complete.Should().BeFalse();
            result.Status.Should().Be(status);
        }
    }

    [Theory]
    [InlineData(EvidenceGrouping.Level, new[] { "Information", "Not recorded", "Not recorded", "Not recorded" })]
    [InlineData(EvidenceGrouping.Action, new[] { "Not recorded", "session.lock", "Not recorded", "Not recorded" })]
    [InlineData(EvidenceGrouping.Outcome, new[] { "Not recorded", "Succeeded", "Failed", "Not recorded" })]
    [InlineData(EvidenceGrouping.Day, new[] { "1970-01-01", "1970-01-02", "1970-01-03", "Not recorded" })]
    public async Task Aggregation_groups_by_recorded_values_and_labels_missing_values_as_not_recorded(
        EvidenceGrouping grouping, string[] expected)
    {
        using var listener = Listen();
        using var host = Root();
        var fixture = new Fixture();
        var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation, "session.lock",
            SecurityAuditOutcome.Succeeded, SecurityAuditInitiator.LocalUser, "session");
        EvidenceRecord[] records =
        [
            Record(),
            Record() with { Level = null, Audit = audit, CommittedUtc = DateTimeOffset.UnixEpoch.AddDays(1) },
            Record() with { Level = null, Outcome = HostOperationOutcome.Failed, CommittedUtc = null,
                ObservedUtc = DateTimeOffset.UnixEpoch.AddDays(2) },
            Record() with { Level = null, CommittedUtc = null },
        ];
        fixture.Reader.Batch = Batch(0) with
        {
            Candidates = records.Select((record, index) => new EvidenceCandidate(
                new(index + 1, EvidenceSource.Log, record.Reference.Id.Value.ToString("D"), -1), record)).ToArray(),
        };
        var result = await new EvidenceAggregation(fixture.Service).ReadAsync(
            new() { Source = EvidenceSource.Log }, grouping, TestContext.Current.CancellationToken);
        result.Count.Should().Be(4);
        result.Complete.Should().BeTrue();
        result.Groups.Should().BeEquivalentTo(expected.GroupBy(key => key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => (long)group.Count(), StringComparer.Ordinal));
    }

    [Fact]
    public async Task Aggregation_rejects_an_unknown_grouping_before_reading_storage()
    {
        using var listener = Listen();
        using var host = Root();
        var fixture = new Fixture();
        fixture.Reader.Batch = Batch(1);
        var read = () => new EvidenceAggregation(fixture.Service).ReadAsync(
            new() { Source = EvidenceSource.Log }, (EvidenceGrouping)99, TestContext.Current.CancellationToken).AsTask();
        await read.Should().ThrowAsync<ArgumentOutOfRangeException>().WithParameterName("grouping");
        fixture.Reader.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Aggregation_rechecks_revoked_access_and_never_returns_a_partial_disclosure()
    {
        using var listener = Listen();
        using var host = Root();
        var fixture = new Fixture();
        fixture.Reader.Batch = Batch(3);
        fixture.Reader.OnRead = () =>
        {
            if (fixture.Reader.Calls == 2) { fixture.Access.CanInspect = false; }
        };
        var read = () => new EvidenceAggregation(fixture.Service).ReadAsync(
            new() { Source = EvidenceSource.Log, Limit = 1 }, EvidenceGrouping.Outcome,
            TestContext.Current.CancellationToken).AsTask();
        await read.Should().ThrowAsync<InvalidOperationException>();
        fixture.Reader.Calls.Should().Be(2);
    }

    [Fact]
    public async Task Application_scope_and_order_are_cursor_bound_and_invalid_combinations_never_reach_storage()
    {
        using var listener = Listen();
        using var host = Root();
        var fixture = new Fixture();
        fixture.Reader.Batch = Batch(2);
        var query = new EvidenceQuery { Source = EvidenceSource.Log, ApplicationOnly = true, Limit = 1 };
        var first = await fixture.Service.QueryAsync(query, null, TestContext.Current.CancellationToken);
        foreach (var changed in new[] { query with { ApplicationOnly = false }, query with { Order = EvidenceOrder.NewestFirst } })
        {
            var read = () => fixture.Service.QueryAsync(changed, first.Cursor, TestContext.Current.CancellationToken).AsTask();
            await read.Should().ThrowAsync<InvalidDataException>();
        }
        fixture.Reader.Calls.Should().Be(1);
        foreach (var invalid in new[] { query with { Order = (EvidenceOrder)99 },
            query with { SessionId = HostRequest.Create(RequestOrigin.LocalUi).SessionId } })
        {
            var read = () => fixture.Service.QueryAsync(invalid, null, TestContext.Current.CancellationToken).AsTask();
            await read.Should().ThrowAsync<ArgumentException>();
        }
        fixture.Reader.Calls.Should().Be(1);
        fixture.Reader.Batch = Batch(1) with
        {
            Candidates = [new(new(1, EvidenceSource.Log, "foreign", -1),
                Record() with { Host = HostRequest.Create(RequestOrigin.LocalUi) })],
        };
        var crossScope = () => fixture.Service.QueryAsync(query, null, TestContext.Current.CancellationToken).AsTask();
        await crossScope.Should().ThrowAsync<InvalidDataException>();
    }
}
