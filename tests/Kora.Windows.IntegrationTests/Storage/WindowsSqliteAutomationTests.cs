using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Automations;
using Kora.Core.Providers;
using Kora.Windows.IntegrationTests.Audio;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed class WindowsSqliteAutomationTests
{
    [WindowsFact]
    public async Task OverflowHistoryKeepsEverySkippedRunAndTheLiveClaimAcrossRestart()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        AutomationLedger Ledger() => new(f.Store, f.Store, f.Store, new(f.Tasks), new Audit());
        var ledger = Ledger();
        var model = new ProviderProfileTuple(ProviderService.Local, new("account"), default,
            new("model"), new("effort"), new("context"), new(new string('a', 64)), new string('b', 64));
        var due = f.Time.Now;
        var draft = new AutomationDraft("Daily report", "Review the latest report.",
            new(AutomationFrequency.Daily, "UTC", LocalTime: TimeOnly.FromDateTime(due.UtcDateTime)), model);
        var id = Guid.NewGuid();
        var record = new AutomationRecord(new(id, 1, draft, false, due, null, []), null, null, null);
        var create = new AutomationChange(AutomationAction.Create, Draft: draft, ReviewedNextUtc: due, Eligible: () => true);
        await ledger.CommitAsync(new(id, 0, record, "automation.create"), create, () => true, f.Token);
        var latest = due.AddDays(2048);
        var claim = AutomationOccurrences.Reconcile(record, latest)!;
        System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(claim.Entry.History).Length.Should().BeGreaterThan(131072);
        await ledger.CommitAsync(new(id, 1, claim, "automation.claim"), null, () => true, f.Token);
        f.Count("automations").Should().BeGreaterThan(1);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        ledger = Ledger();
        var recovered = (await ledger.ReadAsync(f.Token)).Single();
        recovered.ClaimId.Should().Be(claim.ClaimId);
        recovered.ConsumedUtc.Should().Be(latest);
        recovered.Entry.History.Should().Equal(claim.Entry.History);
        recovered.Entry.History.Skip(1).Should().HaveCount(2048).And.OnlyContain(run => run.Status == AutomationRunStatus.Skipped);
        var outcome = await ledger.RecoverAsync(recovered.Entry.History[0], f.Token);
        outcome.Should().Be(AutomationRunStatus.NotSubmitted);
        var finished = AutomationOccurrences.Finish(recovered, outcome, sameModel: true);
        await ledger.CommitAsync(new(id, 2, finished, "automation.interrupted"), null, () => true, f.Token);
        var terminal = (await ledger.ReadAsync(f.Token)).Single();
        terminal.ClaimId.Should().BeNull();
        terminal.Entry.History.Should().Equal(finished.Entry.History);
        AutomationOccurrences.Reconcile(terminal, latest).Should().BeNull();
        var next = AutomationOccurrences.Reconcile(terminal, latest.AddDays(1))!;
        await ledger.CommitAsync(new(id, 3, next, "automation.claim"), null, () => true, f.Token);
        (await ledger.ReadAsync(f.Token)).Single().Entry.History.Should().Equal(next.Entry.History);
        f.Mutate("DELETE FROM automations WHERE page=1;");
        await Assert.ThrowsAsync<InvalidDataException>(() => ledger.ReadAsync(f.Token));
    }

    [WindowsFact]
    public async Task EncryptedDefinitionAndClaimSurviveReopenAndDeletionRejectsAStaleRevision()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        AutomationLedger Ledger() => new(f.Store, f.Store, f.Store, new(f.Tasks), new Audit());
        var ledger = Ledger();
        var model = new ProviderProfileTuple(ProviderService.Local, new("account"), default,
            new("model"), new("effort"), new("context"), new(new string('a', 64)), new string('b', 64));
        var due = f.Time.Now.AddHours(1);
        var draft = new AutomationDraft("Daily report", "private-schedule-body", new(AutomationFrequency.Once, "UTC", due), model);
        var id = Guid.NewGuid();
        var record = new AutomationRecord(new(id, 1, draft, false, due, null, []), null, null, null);
        var change = new AutomationChange(AutomationAction.Create, Draft: draft, ReviewedNextUtc: due, Eligible: () => true);
        await ledger.CommitAsync(new(id, 0, record, "automation.create"), change, () => true, f.Token);
        var claim = AutomationOccurrences.Reconcile(record, due)!;
        await ledger.CommitAsync(new(id, 1, claim, "automation.claim"), null, () => true, f.Token);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        ledger = Ledger();
        (await ledger.ReadAsync(f.Token)).Single().Should().BeEquivalentTo(claim);
        using (var connection = f.OpenRaw())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT instr(ciphertext,CAST('private-schedule-body' AS BLOB)) FROM automations
                UNION ALL SELECT instr(envelope,'private-schedule-body') FROM security_audit_events;
                """;
            using var rows = command.ExecuteReader();
            while (rows.Read()) { rows.GetInt64(0).Should().Be(0); }
        }
        var delete = new AutomationChange(AutomationAction.Delete, id, 1, Eligible: () => true);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ledger.CommitAsync(new(id, 1, null, "automation.delete"), delete, () => true, f.Token));
        (await ledger.ReadAsync(f.Token)).Single().ClaimId.Should().Be(claim.ClaimId);
        await ledger.CommitAsync(new(id, 2, null, "automation.delete"), delete with { Revision = 2 }, () => true, f.Token);
        (await ledger.ReadAsync(f.Token)).Should().BeEmpty();
    }

    private sealed class Audit : ISecurityAuditLog
    {
        public void Write(SecurityAuditEvent auditEvent) => auditEvent.ActionId.Should().StartWith("automation.");
    }
}
