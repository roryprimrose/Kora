using AwesomeAssertions;

using Kora.Application.Interaction;
using Kora.Application.Scripts;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Scripts;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.Storage;

using static Kora.Windows.IntegrationTests.Storage.WindowsSqliteAuditPrefixRetentionTests;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed class WindowsSqliteGrantRetentionTests
{
    [WindowsFact]
    public async Task User_removed_grant_and_its_due_proofs_leave_together_after_both_sessions_are_purged()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync("perpetual");
        await FinishAsync(f);
        await RemoveAsync(f, grant);
        var through = f.Count("security_audit_events");
        through.Should().BeLessThan(WindowsSqliteHostInteractionStore.MaximumAuditRetentionRecords);
        await PurgeDueSessionsAsync(f, 2);
        var before = Rows(f);
        (await Prune(f)).PrunedThrough.Should().Be(through);
        Rows(f).Should().Equal(before.Skip(checked((int)through)));
        f.Count("perpetual_grants").Should().Be(0);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.InspectExactGrantAsync(grant.Id, f.Token)).Should().BeNull();
        (await Prune(f)).Removed.Should().Be(0);
    }

    [WindowsFact]
    public async Task Earlier_purged_origin_tombstone_is_never_unpinned_to_reach_a_later_removal()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync("perpetual");
        await FinishAsync(f);
        await PurgeDueSessionsAsync(f, 1);
        var tombstone = f.Count("security_audit_events");
        (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant.Should().Be(grant);
        await RemoveAsync(f, grant);
        await PurgeDueSessionsAsync(f, 1);
        var result = await Prune(f);
        result.ReferenceHeld.Should().BeTrue();
        result.PrunedThrough.Should().Be(tombstone - 1);
        (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant.Status.Should().Be(OperationGrantStatus.Revoked);
    }

    [WindowsFact]
    public async Task Redacted_history_still_holds_its_audit_until_session_purge()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync("perpetual");
        var approval = f.Count("security_audit_events");
        await FinishAsync(f);
        await RemoveAsync(f, grant);
        var session = f.Request.SessionId;
        var preview = await f.Store.PreviewDispositionAsync(session, new(1), 1, f.Token);
        f.Request = InteractionStorageFixture.NewRequest(session);
        await f.RunAsync(async () =>
        {
            await f.Store.RecordControlIntentAsync(f.Request, f.Token);
            await f.Store.DisposeSessionAsync(f.Request, preview, static () => true, f.Token);
        });
        f.Time.Now = f.Time.Now.AddDays(90);
        (await f.Store.ReadRetentionAsync(session, f.Token)).Purged.Should().BeFalse();
        (await Prune(f)).PrunedThrough.Should().BeLessThan(approval);
        f.Count("perpetual_grants").Should().Be(1);
    }

    [WindowsFact]
    public async Task Retained_cross_session_use_holds_a_shared_batch_without_dropping_its_other_member()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var first = await f.GrantAsync("perpetual");
        await FinishAsync(f);
        f.Request = InteractionStorageFixture.NewRequest(f.Request.SessionId);
        await f.AdmitAsync(newSession: false);
        var second = await f.GrantAsync("perpetual");
        await FinishAsync(f);
        f.Request = InteractionStorageFixture.NewRequest();
        await f.AdmitAsync(newSession: true);
        var use = await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, first.Id, first.Revision, f.Token));
        use.Outcome.Should().Be(HostInteractionOutcome.Consumed);
        await f.RunAsync(() => f.Store.SetPerpetualAsync(f.Request, new(1), true, static () => true, f.Token).AsTask());
        await FinishAsync(f);
        await RemoveBatchAsync(f, first, second);
        await PurgeDueSessionsAsync(f, 2);
        (await Prune(f)).ReferenceHeld.Should().BeTrue();
        f.Count("perpetual_grants").Should().Be(2);
        (await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token)).Purged.Should().BeFalse();
    }

    [WindowsFact]
    public async Task Whole_batch_with_cross_session_use_is_reclaimed_only_after_all_sessions_and_deadlines()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var first = await f.GrantAsync("perpetual");
        await FinishAsync(f);
        f.Request = InteractionStorageFixture.NewRequest();
        await f.AdmitAsync(newSession: true);
        var use = await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, first.Id, first.Revision, f.Token));
        use.Outcome.Should().Be(HostInteractionOutcome.Consumed);
        await FinishAsync(f);
        f.Request = InteractionStorageFixture.NewRequest(f.Request.SessionId);
        await f.AdmitAsync(newSession: false);
        var second = await f.GrantAsync("perpetual");
        await FinishAsync(f);
        await RemoveBatchAsync(f, first, second);
        await PurgeDueSessionsAsync(f, 3, days: 45);
        (await Prune(f)).Removed.Should().Be(0);
        f.Count("perpetual_grants").Should().Be(2);
        f.Time.Now = f.Time.Now.AddDays(45);
        (await Prune(f)).Removed.Should().BePositive();
        f.Count("perpetual_grants").Should().Be(0);
    }

    [WindowsFact]
    public async Task Later_unexpired_conflict_holds_the_complete_grant_proof_until_its_own_deadline()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync("perpetual");
        await FinishAsync(f);
        var exact = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        await using (var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization))
        {
            (await control.RevokeAsync(exact, static () => true, f.Token)).Outcome.Should().Be(HostInteractionOutcome.Revoked);
            f.Time.Now = f.Time.Now.AddDays(10);
            (await control.RevokeAsync(exact, static () => true, f.Token)).Outcome.Should().Be(HostInteractionOutcome.Conflict);
        }
        await PurgeDueSessionsAsync(f, 2, days: 80);
        (await Prune(f)).ReferenceHeld.Should().BeTrue();
        f.Count("perpetual_grants").Should().Be(1);
        f.Time.Now = f.Time.Now.AddDays(10);
        (await Prune(f)).Removed.Should().BePositive();
        f.Count("perpetual_grants").Should().Be(0);
    }

    [WindowsFact]
    public async Task Missing_issuance_never_becomes_proof_when_the_control_session_is_purged_later()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync("perpetual");
        await FinishAsync(f);
        var issued = f.Count("security_audit_events");
        f.Time.Now = f.Time.Now.AddDays(65);
        await RemoveAsync(f, grant);
        await PurgeDueSessionsAsync(f, 1, days: 25);
        (await Prune(f)).PrunedThrough.Should().Be(issued);
        await PurgeDueSessionsAsync(f, 1);
        (await Prune(f)).ReferenceHeld.Should().BeTrue();
        (await Prune(f)).Removed.Should().Be(0);
        f.Count("perpetual_grants").Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Never_refusal_survives_source_deletion_unless_explicitly_removed(bool remove)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var access = new ScriptAccessRequest(ScriptResource.Create(ScriptResourceKind.Program, @"C:\Tools\example.exe"), ScriptOperation.Run);
        var review = ScriptPermissionReview.ForAccess(f.Request, "Example", access);
        f.Proposal = review.Proposal;
        await f.PublishAsync();
        var question = (await f.RunAsync(() => f.Authorization.RequestScriptPermissionAsync(review, f.Token))).Question!;
        var grant = (await f.RunAsync(() => f.Authorization.ApproveAsync(question.Key, new(["never"]), RequestOrigin.LocalUi, f.Token))).Grant!;
        await FinishAsync(f);
        f.Request = InteractionStorageFixture.NewRequest();
        await f.AdmitAsync(newSession: true);
        var repeated = ScriptPermissionReview.ForAccess(f.Request, "Example", access);
        f.Proposal = repeated.Proposal;
        await f.PublishAsync();
        (await f.RunAsync(() => f.Authorization.RequestScriptPermissionAsync(repeated, f.Token))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        await FinishAsync(f);
        if (remove) { await RemoveAsync(f, grant); }
        await PurgeDueSessionsAsync(f, remove ? 3 : 2);
        await Prune(f);
        var retained = await f.Store.InspectExactGrantAsync(grant.Id, f.Token);
        (retained?.Grant).Should().Be(remove ? null : grant);
        f.Count("perpetual_grants").Should().Be(remove ? 0 : 1);
    }

    [WindowsFact]
    public async Task Observed_content_change_is_not_a_user_removal()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync("perpetual");
        f.Proposal = new(f.Request, new(Guid.NewGuid()), new(1), InteractionStorageFixture.Binding(changed: 0),
            HostOperationEffect.BoundedRead, f.Time.Now.AddHours(1));
        await f.PublishAsync();
        await FinishAsync(f);
        await PurgeDueSessionsAsync(f, 1);
        (await Prune(f)).ReferenceHeld.Should().BeTrue();
        (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant.RevocationReason.Should().Be("observed-content-change");
    }

    [WindowsFact]
    public async Task Precommit_failure_rolls_back_grant_and_proofs_then_restart_retries_from_the_same_anchor()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync("perpetual");
        await FinishAsync(f);
        await RemoveAsync(f, grant);
        await PurgeDueSessionsAsync(f, 2);
        var original = Rows(f);
        var checkpoint = new InteractionTransactionCheckpoint();
        f.Reopen(checkpoint);
        await f.Store.InitializeAsync(f.Token);
        checkpoint.Commit = (connection, transaction) =>
        {
            using var check = connection.CreateCommand();
            check.Transaction = transaction;
            check.CommandText = "SELECT count(*) FROM perpetual_grants;";
            check.ExecuteScalar().Should().Be(0L);
            throw new IOException("Synthetic rollback.");
        };
        await FluentActions.Awaiting(() => Prune(f)).Should().ThrowAsync<IOException>().WithMessage("Synthetic rollback.");
        Rows(f).Should().Equal(original);
        f.Count("perpetual_grants").Should().Be(1);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await Prune(f)).Removed.Should().BePositive();
        f.Count("perpetual_grants").Should().Be(0);
    }

    private static async Task RemoveBatchAsync(InteractionStorageFixture f, OperationGrant first, OperationGrant second)
    {
        var a = (await f.Store.InspectExactGrantAsync(first.Id, f.Token))!;
        var b = (await f.Store.InspectExactGrantAsync(second.Id, f.Token))!;
        var preview = await f.Store.PreviewExactGrantBatchAsync(new(Guid.NewGuid(), [a, b]), f.Token);
        await using var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
        (await control.RevokeBatchAsync(preview, static () => true, f.Token)).Outcome.Should().Be(HostInteractionOutcome.Revoked);
    }

    private static Task FinishAsync(InteractionStorageFixture f) =>
        WindowsSqliteSessionWorkspaceTests.FinishAsync(f, HostTaskState.Succeeded);

    private static async Task RemoveAsync(InteractionStorageFixture f, OperationGrant grant)
    {
        var exact = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        await using var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
        var decision = await control.RevokeAsync(exact, static () => true, f.Token);
        decision.Outcome.Should().Be(HostInteractionOutcome.Revoked);
    }

    private static async Task PurgeDueSessionsAsync(InteractionStorageFixture f, int expected, int days = 90)
    {
        f.Time.Now = f.Time.Now.AddDays(days);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        using var owner = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Application, HostOperation.Retention);
        var result = await f.Store.ApplyRetentionAsync(static () => true, static (_, _) => ValueTask.CompletedTask, f.Token);
        result.Deleted.Should().Be(expected);
        result.Held.Should().Be(0);
    }
}
