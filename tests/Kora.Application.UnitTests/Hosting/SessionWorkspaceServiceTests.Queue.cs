using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.Configuration;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Configuration;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Tools;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Hosting;

public sealed partial class SessionWorkspaceServiceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedControlDeliveryHoldsOnlyItsCommittedReceiptWithoutClaimingRollback(bool cancellation)
    {
        using var f = new Fixture();
        using var cancel = new CancellationTokenSource();
        await using var queue = f.QueueService();
        f.AfterPauseControl = () => { if (cancellation) { cancel.Cancel(); } else { f.CanControl = false; } };
        var control = () => queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueResume) with { QueueRunId = f.QueueRun },
            RequestOrigin.LocalUi, () => true, cancel.Token);
        await control.Should().ThrowAsync<Exception>();
        (await f.ReadQueueAsync(f.Request.SessionId, f.Token)).DispatchControl!.Held.Should().BeTrue();
        f.TaskWrites.Last().State.Should().Be(HostTaskState.Succeeded, "the physical control commit remains truthful; failed delivery does not certify rollback");
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, true)]
    [InlineData(RequestOrigin.ActivatedVoice, false)]
    public async Task OriginalQueuePauseAndResumeRouteToSharedHostControlWithoutDispatchOrDuplicateTerminalReceipt(RequestOrigin origin, bool paused)
    {
        using var f = new Fixture();
        await using var queue = f.QueueService();
        var workspace = new SessionWorkspaceService(f, new(f), f, f.Logger, queue);
        var operation = paused ? SessionCommandOperation.QueuePause : SessionCommandOperation.QueueResume;
        var command = f.QueueCommand(operation) with { QueueRunId = f.QueueRun };
        var result = await queue.ExecuteCommandAsync(command, origin, () => true, f.Token);
        result.Outcome.Should().Be("committed");
        result.Queue!.DispatchControl!.Paused.Should().Be(paused);
        result.Queue.DispatchControl.ControlRevision.Should().Be(f.ControlRevision);
        f.TaskWrites.Should().HaveCount(2);
        f.TaskWrites.Last().State.Should().Be(HostTaskState.Succeeded);
        f.TaskWrites.Should().OnlyContain(task => task.Request.Origin == origin);
        f.QueueActions.Should().Be(0);
        var status = await workspace.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueuePauseStatus),
            origin, () => true, f.Token);
        status.Outcome.Should().Be("observed");
        status.Work!.Queue.DispatchControl.Should().Be(result.Queue.DispatchControl);
        f.TaskWrites.Should().HaveCount(2);
        var missingRun = () => queue.ExecuteCommandAsync(command with { QueueRunId = null }, origin, () => true, f.Token);
        await missingRun.Should().ThrowAsync<InvalidOperationException>();
        f.TaskWrites.Last().State.Should().Be(HostTaskState.Denied);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationOrPrivacyChangeDuringReceiptCannotPassFinalCommitAdmission(bool privacy)
    {
        using var f = new Fixture();
        using var cancellation = new CancellationTokenSource();
        using var dispatcherPastCancellationCheck = new ManualResetEventSlim();
        // A second slot makes the dispatcher look for more ready work after admitting the callback. That lookup follows
        // its last cancellation check before it joins the callback, so holding the callback until then makes the refused
        // receipt, not the dispatcher's own cancellation check, the first failure. Observing cancellation first is the
        // equally fail-closed OperationCanceledException outcome covered by EarlyCancellationDrainsHeldCallback...
        await using var queue = f.QueueService(slots: 2);
        await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue), RequestOrigin.LocalUi, () => true, f.Token);
        f.BeforeFindReady = call => { if (call == 2) { dispatcherPastCancellationCheck.Set(); } };
        f.OnObserve = () => dispatcherPastCancellationCheck.Wait(f.Token);
        f.BeforeComplete = () => { if (privacy) { f.CanControl = false; } else { cancellation.Cancel(); } };
        var committed = false;
        f.AfterComplete = () => committed = true;
        var dispatch = () => queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = 1 },
            RequestOrigin.LocalUi, () => true, cancellation.Token);
        (await dispatch.Should().ThrowExactlyAsync<InvalidOperationException>()).WithMessage("Private receipt admission changed.");
        committed.Should().BeFalse("the final receipt admission refused the commit");
        f.QueueActions.Should().Be(1);
        f.QueueRows.Single().State.Should().Be(SessionQueueState.Running, "the executed callback remains for Unknown recovery");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingOrMismatchedCommittedActiveAuthorityNeverExecutesOrReportsSuccess(bool mismatch)
    {
        using var f = new Fixture();
        await using var queue = f.QueueService();
        await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue), RequestOrigin.LocalUi, () => true, f.Token);
        f.AdmissionReceipt = entry => mismatch ? entry with { ActiveBudgetMinutes = 60,
            ActiveDeadlineAt = entry.AdmittedAt!.Value.AddMinutes(60) }
            : entry with { RecordVersion = 2, ActiveBudgetMinutes = null, AdmittedAt = null, ActiveDeadlineAt = null };
        var dispatch = () => queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = 1 },
            RequestOrigin.LocalUi, () => true, f.Token);
        await dispatch.Should().ThrowAsync<InvalidDataException>();
        f.QueueActions.Should().Be(0);
        f.QueueRows.Single().State.Should().Be(SessionQueueState.Running);
    }

    [Fact]
    public async Task AdmissionRacingActiveBudgetEditCapturesOneCompletePolicyThenFutureDispatchUsesNewBudget()
    {
        using var f = new Fixture();
        await using var settings = new SessionQueueConfigurationTestFixture();
        settings.Service.Observe();
        await using var queue = f.QueueService(configuration: settings.Service);
        await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue), RequestOrigin.LocalUi, () => true, f.Token);
        var original = f.QueueRows.Single();
        await settings.Refresh();
        await settings.Set("1", SessionQueueOption.ActiveBudgetMinutes);
        f.QueueRows.Single().Should().Be(original);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.BeforeAdmitAsync = async limits =>
        {
            limits.ActiveBudgetMinutes.Should().Be(1);
            entered.SetResult();
            await release.Task;
        };
        var dispatch = queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = 1 },
            RequestOrigin.LocalUi, () => true, f.Token);
        await entered.Task;
        var edit = settings.Set("60", SessionQueueOption.ActiveBudgetMinutes);
        edit.IsCompleted.Should().BeFalse();
        f.QueueRows.Single().Should().Be(original);
        release.SetResult();
        var first = (await dispatch).QueueDispatch!.Single();
        await edit;
        f.BeforeAdmitAsync = null;
        first.Entry.ActiveBudgetMinutes.Should().Be(1);
        first.Entry.ActiveDeadlineAt.Should().Be(first.Entry.AdmittedAt!.Value.AddMinutes(1));
        first.Entry.EnqueuedAt.Should().Be(original.EnqueuedAt);
        first.Entry.ExpiresAt.Should().Be(original.ExpiresAt);
        first.Version!.Version.Should().Be("1.0.0");
        await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue) with { QueueRevision = f.QueueRevision },
            RequestOrigin.LocalUi, () => true, f.Token);
        var second = await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = f.QueueRevision },
            RequestOrigin.LocalUi, () => true, f.Token);
        second.QueueDispatch!.Single().Entry.ActiveBudgetMinutes.Should().Be(60);
        f.QueueRows.First().Should().Be(first.Entry);
    }

    [Theory]
    [InlineData(1, 60, true)]
    [InlineData(60, 1, false)]
    public async Task ActiveBudgetEditDuringHeldCurrentCallbackCannotAlterDeadlineOrResult(
        int originalBudget, int futureBudget, bool late)
    {
        using var f = new Fixture();
        await using var settings = new SessionQueueConfigurationTestFixture();
        await settings.Refresh();
        await settings.Set(originalBudget.ToString(System.Globalization.CultureInfo.InvariantCulture), SessionQueueOption.ActiveBudgetMinutes);
        await using var queue = f.QueueService(configuration: settings.Service);
        await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue), RequestOrigin.LocalUi, () => true, f.Token);
        var pending = f.QueueRows.Single();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        f.OnObserve = () => { entered.Set(); release.Wait(f.Token); };
        var dispatch = queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = 1 },
            RequestOrigin.LocalUi, () => true, f.Token);
        await Task.Run(() => entered.Wait(f.Token), f.Token);
        var active = f.QueueRows.Single();
        await settings.Refresh();
        await settings.Set(futureBudget.ToString(System.Globalization.CultureInfo.InvariantCulture), SessionQueueOption.ActiveBudgetMinutes);
        f.QueueRows.Single().Should().Be(active);
        f.QueueTime.Ticks += TimeSpan.FromMinutes(late ? originalBudget : 2).Ticks;
        dispatch.IsCompleted.Should().BeFalse();
        release.Set();
        var receipt = (await dispatch).QueueDispatch!.Single();
        receipt.Entry.ActiveDeadlineAt.Should().Be(active.ActiveDeadlineAt);
        receipt.Entry.ActiveBudgetMinutes.Should().Be(originalBudget);
        receipt.Entry.ExpiresAt.Should().Be(pending.ExpiresAt);
        receipt.Entry.State.Should().Be(late ? SessionQueueState.Failed : SessionQueueState.Succeeded);
        if (late) { receipt.Version.Should().BeNull(); }
        else { receipt.Version!.Version.Should().Be("1.0.0"); }
    }

    [Fact]
    public async Task EarlyCancellationDrainsHeldCallbackWithoutLateReceiptOrAnotherAdmission()
    {
        using var f = new Fixture();
        await using var queue = f.QueueService();
        await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue), RequestOrigin.LocalUi, () => true, f.Token);
        await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue) with { QueueRevision = 1 },
            RequestOrigin.LocalUi, () => true, f.Token);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();
        f.OnObserve = () => { entered.Set(); release.Wait(f.Token); };
        var dispatch = queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = 2 },
            RequestOrigin.LocalUi, () => true, cancellation.Token);
        await Task.Run(() => entered.Wait(f.Token), f.Token);
        cancellation.Cancel();
        dispatch.IsCompleted.Should().BeFalse();
        f.QueueRows.Should().ContainSingle(entry => entry.IsCurrent).And.ContainSingle(entry => entry.IsPending);
        f.QueueActions.Should().Be(1);
        release.Set();
        var outcome = () => dispatch;
        await outcome.Should().ThrowAsync<OperationCanceledException>();
        f.QueueRows.Should().NotContain(entry => entry.State == SessionQueueState.Succeeded);
        f.QueueActions.Should().Be(1);
    }

    [Fact]
    public async Task Enqueue_racing_confirmed_lifetime_edit_captures_exactly_one_policy_without_dispatch_or_rewriting_old_work()
    {
        using var f = new Fixture();
        await using var settings = new SessionQueueConfigurationTestFixture();
        settings.Service.Observe();
        await using var queue = f.QueueService(configuration: settings.Service);
        await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue), RequestOrigin.LocalUi, () => true, f.Token);
        var original = f.QueueRows.Single();
        await settings.Refresh();
        await settings.Set("1", SessionQueueOption.PendingLifetimeMinutes);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.BeforeEnqueue = async current =>
        {
            current.PendingLifetimeMinutes.Should().Be(1);
            entered.SetResult();
            await release.Task;
        };
        var enqueue = queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue) with { QueueRevision = 1 },
            RequestOrigin.LocalUi, () => true, f.Token);
        await entered.Task;
        var edit = settings.Set("120", SessionQueueOption.PendingLifetimeMinutes);
        edit.IsCompleted.Should().BeFalse();
        f.QueueRows.Should().ContainSingle().Which.Should().Be(original);
        release.SetResult();
        await enqueue;
        await edit;
        f.BeforeEnqueue = null;
        var raced = f.QueueRows.Last();
        raced.PendingLifetimeMinutes.Should().Be(1);
        raced.ExpiresAt.Should().Be(raced.EnqueuedAt.AddMinutes(1));
        await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue) with { QueueRevision = 2 },
            RequestOrigin.LocalUi, () => true, f.Token);
        var following = f.QueueRows.Last();
        following.PendingLifetimeMinutes.Should().Be(120);
        following.ExpiresAt.Should().Be(following.EnqueuedAt.AddMinutes(120));
        await settings.Refresh();
        await settings.Set(null, SessionQueueOption.PendingLifetimeMinutes);
        f.QueueRows.Should().Equal(original, raced, following);
        var observed = await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueList),
            RequestOrigin.LocalUi, () => true, f.Token);
        observed.Work!.QueueRecords.Select(row => row.Entry).Should().Equal(original, raced, following);
        f.QueueActions.Should().Be(0);
    }

    [Fact]
    public async Task NaturalSettingsNeverExecuteOrRewriteRowsAndOnlyFutureEnqueueAdmissionCapturesConfirmedValues()
    {
        using var f = new Fixture();
        await using var settings = new SessionQueueConfigurationTestFixture();
        settings.Service.Observe();
        await using var queue = f.QueueService(configuration: settings.Service);
        await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue), RequestOrigin.LocalUi, () => true, f.Token);
        var original = f.QueueRows.Single();
        foreach (var input in new[] { "set fixed read pending capacity to 2", "set fixed read execution slots to 2",
            "set fixed read pending lifetime to 120 minutes", "set fixed read active budget to 60 minutes" })
        {
            var command = SessionQueueConfigurationCommand.Parse(input, "Kora")!;
            await settings.Refresh();
            await settings.Set(command.Value, command.Option!.Value);
            f.QueueRows.Should().Equal(original);
            f.QueueActions.Should().Be(0);
        }
        await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue) with { QueueRevision = f.QueueRevision },
            RequestOrigin.LocalUi, () => true, f.Token);
        var following = f.QueueRows.Last();
        original.ExpiresAt.Should().Be(original.EnqueuedAt.AddMinutes(30));
        following.ExpiresAt.Should().Be(following.EnqueuedAt.AddMinutes(120));
        f.QueueActions.Should().Be(0);
        var dispatched = await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = f.QueueRevision },
            RequestOrigin.LocalUi, () => true, f.Token);
        dispatched.QueueDispatch.Should().HaveCount(2).And.OnlyContain(result => result.Entry.ActiveBudgetMinutes == 60
            && result.Entry.ActiveDeadlineAt == result.Entry.AdmittedAt!.Value.AddMinutes(60));
        var terminal = f.QueueRows.ToArray();
        var actions = f.QueueActions;
        foreach (var phrase in new[] { "pending capacity", "execution slots", "pending lifetime", "active budget" })
        {
            var command = SessionQueueConfigurationCommand.Parse("reset fixed read " + phrase, "Kora")!;
            await settings.Refresh();
            await settings.Set(null, command.Option!.Value);
            f.QueueRows.Should().Equal(terminal);
            f.QueueActions.Should().Be(actions);
        }
        settings.Service.Get().Saved!.IsDefault.Should().BeTrue();
    }

    [Fact]
    public async Task Configured_pending_capacity_feeds_admission_and_native_exact_observation_without_eviction_or_deadline_change()
    {
        using var f = new Fixture();
        await using var settings = new SessionQueueConfigurationTestFixture();
        settings.Service.Observe();
        await using var queue = f.QueueService(configuration: settings.Service);
        var first = await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue), RequestOrigin.LocalUi, () => true, f.Token);
        await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue) with { QueueRevision = 1 }, RequestOrigin.LocalUi, () => true, f.Token);
        var original = f.QueueRows.ToArray();
        await settings.Refresh();
        await settings.Set("1");
        var full = () => queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue) with { QueueRevision = 2 }, RequestOrigin.LocalUi, () => true, f.Token);
        await full.Should().ThrowAsync<InvalidOperationException>();
        f.QueueRows.Should().Equal(original);
        var workspace = new SessionWorkspaceService(f, new(f), f, f.Logger, queue);
        using var activity = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        var native = await workspace.ReadWorkAsync(f.Request.SessionId, f.Token);
        native.PendingCapacity.Should().Be(1);
        native.Queue.Entries.Should().HaveCount(2);
        var typed = await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueList), RequestOrigin.LocalUi, () => true, f.Token);
        typed.Work!.PendingCapacity.Should().Be(1);
        typed.Queue!.Entries[0].ExpiresAt.Should().Be(first.Queue!.Entries[0].ExpiresAt);
        var result = await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = 2 }, RequestOrigin.LocalUi, () => true, f.Token);
        result.QueueDispatch.Should().HaveCount(2);
        f.QueueRows.Should().OnlyContain(entry => entry.State == SessionQueueState.Succeeded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Configuration_retirement_or_external_change_at_commit_cannot_stale_admit_dispatch(bool external)
    {
        using var f = new Fixture();
        await using var settings = new SessionQueueConfigurationTestFixture();
        settings.Service.Observe();
        await using var queue = f.QueueService(configuration: settings.Service);
        await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue), RequestOrigin.LocalUi, () => true, f.Token);
        f.BeforeAdmit = () =>
        {
            if (external) { settings.PreferencesStore.Value = new(1); }
            else { settings.Service.HoldUnavailable(); }
        };
        var dispatch = () => queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = 1 },
            RequestOrigin.LocalUi, () => true, f.Token);
        await dispatch.Should().ThrowAsync<InvalidOperationException>();
        f.QueueActions.Should().Be(0);
        f.QueueRows.Single().State.Should().Be(SessionQueueState.Pending);
    }

    [Fact]
    public async Task Lowering_slots_while_two_fixed_reads_are_active_preserves_admissions_and_future_fair_dispatch()
    {
        using var f = new Fixture();
        await using var settings = new SessionQueueConfigurationTestFixture();
        await settings.Refresh();
        await settings.Set("2", SessionQueueOption.ExecutionSlots);
        await using var queue = f.QueueService(configuration: settings.Service);
        await queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueEnqueue), RequestOrigin.LocalUi, () => true, f.Token);
        var other = f.QueueRows.Single() with { Request = HostRequest.Create(RequestOrigin.LocalUi), Position = 2 };
        f.QueueRows.Add(other);
        f.QueueRows.Add(other with { Request = HostRequest.Create(RequestOrigin.LocalUi), Position = 3 });
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var observed = 0;
        f.OnObserve = () =>
        {
            if (Interlocked.Increment(ref observed) <= 2)
            {
                if (Volatile.Read(ref observed) == 2) { entered.Set(); }
                release.Wait(f.Token);
            }
        };
        var dispatch = queue.ExecuteCommandAsync(f.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = 1 },
            RequestOrigin.LocalUi, () => true, f.Token);
        await Task.Run(() => entered.Wait(f.Token), f.Token);
        var active = f.QueueRows.Where(entry => entry.IsCurrent).ToArray();
        active.Should().HaveCount(2);
        await settings.Refresh();
        await settings.Set("1", SessionQueueOption.ExecutionSlots);
        await settings.Refresh();
        await settings.Set("1", SessionQueueOption.PendingLifetimeMinutes);
        f.QueueRows.Where(entry => entry.IsCurrent).Should().Equal(active);
        settings.Service.Get().Effective!.ExecutionSlots.Should().Be(1);
        release.Set();
        var completed = await dispatch;
        completed.QueueDispatch.Should().HaveCount(3);
        f.QueueRows.Should().OnlyContain(entry => entry.State == SessionQueueState.Succeeded);
        f.LastAdmittedLimits!.ExecutionSlots.Should().Be(1);
        f.QueueRows.Select(entry => entry.ExpiresAt).Should().OnlyContain(expiry => expiry == active[0].ExpiresAt);
    }

    [Fact]
    public async Task Queue_commands_and_native_calls_share_exact_service_without_inference_or_content_logging()
    {
        using var fixture = new Fixture();
        await using var queue = fixture.QueueService();
        var workspace = new SessionWorkspaceService(fixture, new(fixture), fixture, fixture.Logger, queue);
        var command = fixture.QueueCommand(SessionCommandOperation.QueueEnqueue);
        var accepted = await queue.ExecuteCommandAsync(command, RequestOrigin.LocalUi, () => true, fixture.Token);
        accepted.Queue!.Entries.Should().ContainSingle().Which.Request.TaskId.Value.Should().Be(command.TaskId!.Value);
        accepted.Queue.Revision.Should().Be(1);
        var listed = await workspace.ExecuteCommandAsync(fixture.QueueCommand(SessionCommandOperation.QueueList),
            RequestOrigin.LocalUi, () => true, fixture.Token);
        listed.Queue.Should().BeEquivalentTo(accepted.Queue);
        var observed = await queue.ExecuteCommandAsync(command with { Operation = SessionCommandOperation.QueueStatus },
            RequestOrigin.ActivatedVoice, () => true, fixture.Token);
        observed.QueueEntry.Should().Be(accepted.Queue.Entries.Single());
        var completed = await queue.ExecuteCommandAsync(fixture.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = 1 },
            RequestOrigin.LocalUi, () => true, fixture.Token);
        completed.QueueDispatch.Should().ContainSingle().Which.Version!.Version.Should().Be("1.0.0");
        completed.Queue!.Entries.Should().BeEmpty();
        fixture.QueueActions.Should().Be(1);
        fixture.ActionRequests.Should().ContainSingle().Which.TaskId.Value.Should().Be(command.TaskId.Value);
        fixture.ActionLinks.Should().ContainSingle().Which.Should().BeGreaterThan(0);
        var unsupported = () => fixture.Service.ExecuteCommandAsync(command, RequestOrigin.LocalUi, () => true, fixture.Token);
        await unsupported.Should().ThrowAsync<InvalidOperationException>().WithMessage("*retired*");
    }

    [Theory]
    [InlineData(SessionCommandOperation.QueueCancel)]
    [InlineData(SessionCommandOperation.QueueRemove)]
    [InlineData(SessionCommandOperation.QueueClear)]
    public async Task Pending_removal_preserves_identity_and_audit_while_never_executing(SessionCommandOperation operation)
    {
        using var fixture = new Fixture();
        await using var queue = fixture.QueueService();
        var enqueue = fixture.QueueCommand(SessionCommandOperation.QueueEnqueue);
        await queue.ExecuteCommandAsync(enqueue, RequestOrigin.LocalUi, () => true, fixture.Token);
        var result = await queue.ExecuteCommandAsync(enqueue with { Operation = operation, QueueRevision = 1, TaskRevision = 1 },
            RequestOrigin.LocalUi, () => true, fixture.Token);
        result.Queue!.Entries.Should().BeEmpty();
        fixture.QueueActions.Should().Be(0);
        fixture.QueueRows.Single().State.Should().Be(operation == SessionCommandOperation.QueueCancel
            ? SessionQueueState.Cancelled : SessionQueueState.Removed);
    }

    [Theory]
    [InlineData("read", false)]
    [InlineData("enqueue", false)]
    [InlineData("find", true)]
    [InlineData("admit", true)]
    [InlineData("complete", true)]
    [InlineData("action", true)]
    [InlineData("dispatch-read", true)]
    public async Task Required_persistence_audit_and_callback_failures_stop_further_dispatch(string failure, bool dispatch)
    {
        using var fixture = new Fixture();
        await using var queue = fixture.QueueService();
        if (dispatch)
        {
            await queue.ExecuteCommandAsync(fixture.QueueCommand(SessionCommandOperation.QueueEnqueue), RequestOrigin.LocalUi, () => true, fixture.Token);
        }
        fixture.QueueFailure = failure;
        var command = fixture.QueueCommand(dispatch ? SessionCommandOperation.QueueDispatch : failure is "read"
            ? SessionCommandOperation.QueueList : SessionCommandOperation.QueueEnqueue) with { QueueRevision = dispatch ? 1 : 0 };
        var execute = () => queue.ExecuteCommandAsync(command, RequestOrigin.LocalUi, () => true, fixture.Token);
        await execute.Should().ThrowAsync<IOException>();
        fixture.QueueEvents.Should().ContainSingle().Which.Id.Should().Be(184);
        fixture.QueueMessages.Single().Should().NotContain("1.0.0");
        fixture.QueueRows.Should().NotContain(entry => entry.State == SessionQueueState.Succeeded);
    }

    [Theory]
    [InlineData("initial")]
    [InlineData("read")]
    [InlineData("revision")]
    [InlineData("action")]
    [InlineData("callback")]
    public async Task Ownership_privacy_and_revision_changes_deny_without_replay_or_late_success(string boundary)
    {
        using var fixture = new Fixture();
        await using var queue = fixture.QueueService();
        if (boundary is "action" or "callback")
        {
            await queue.ExecuteCommandAsync(fixture.QueueCommand(SessionCommandOperation.QueueEnqueue), RequestOrigin.LocalUi, () => true, fixture.Token);
            if (boundary is "action") { fixture.BeforeAdmit = () => fixture.CanControl = false; }
            else { fixture.OnObserve = () => fixture.CanControl = false; }
        }
        else if (boundary is "initial") { fixture.CanControl = false; }
        else { fixture.AfterQueueRead = () => { if (boundary is "revision") { fixture.AdvanceRevision(); } else { fixture.CanInspect = false; } }; }
        var command = fixture.QueueCommand(boundary is "action" or "callback" ? SessionCommandOperation.QueueDispatch
            : boundary is "initial" ? SessionCommandOperation.QueueEnqueue : SessionCommandOperation.QueueList)
            with { QueueRevision = boundary is "action" or "callback" ? 1 : 0 };
        var execute = () => queue.ExecuteCommandAsync(command, RequestOrigin.LocalUi, () => true, fixture.Token);
        await execute.Should().ThrowAsync<InvalidOperationException>();
        fixture.QueueRows.Should().NotContain(entry => entry.State == SessionQueueState.Succeeded);
    }

    [Fact]
    public async Task Unsupported_inputs_stale_queue_and_disposal_fail_closed()
    {
        using var fixture = new Fixture();
        var queue = fixture.QueueService();
        var command = fixture.QueueCommand(SessionCommandOperation.QueueEnqueue);
        var nullCommand = () => queue.ExecuteCommandAsync(null!, RequestOrigin.LocalUi, () => true, fixture.Token);
        await nullCommand.Should().ThrowAsync<ArgumentNullException>();
        var nullAdmission = () => queue.ExecuteCommandAsync(command, RequestOrigin.LocalUi, null!, fixture.Token);
        await nullAdmission.Should().ThrowAsync<ArgumentNullException>();
        foreach (var malformed in new[]
        {
            command with { SessionId = null }, command with { WorkRequestId = null }, command with { TaskId = null },
            command with { Operation = SessionCommandOperation.Create },
            command with { Operation = SessionCommandOperation.QueueDispatch, QueueRevision = 100 },
            command with { Operation = SessionCommandOperation.QueueDispatch, Generation = 2 },
        })
        {
            var execute = () => queue.ExecuteCommandAsync(malformed, RequestOrigin.LocalUi, () => true, fixture.Token);
            await execute.Should().ThrowAsync<InvalidOperationException>();
        }
        var system = () => queue.ExecuteCommandAsync(command, RequestOrigin.HostSystem, () => true, fixture.Token);
        await system.Should().ThrowAsync<InvalidOperationException>();
        var unadmitted = () => queue.ExecuteCommandAsync(command, RequestOrigin.LocalUi, () => false, fixture.Token);
        await unadmitted.Should().ThrowAsync<InvalidOperationException>();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var cancel = () => queue.ExecuteCommandAsync(command, RequestOrigin.LocalUi, () => true, cancelled.Token);
        await cancel.Should().ThrowAsync<OperationCanceledException>();
        await queue.DisposeAsync();
        await queue.DisposeAsync();
        var disposed = () => queue.ExecuteCommandAsync(command, RequestOrigin.LocalUi, () => true, fixture.Token);
        await disposed.Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public async Task Foreign_resolved_session_cannot_establish_queue_authority()
    {
        using var fixture = new Fixture { ForeignTaskSession = true };
        await using var queue = fixture.QueueService();
        var inspect = () => queue.ExecuteCommandAsync(fixture.QueueCommand(SessionCommandOperation.QueueList),
            RequestOrigin.LocalUi, () => true, fixture.Token);
        await inspect.Should().ThrowAsync<InvalidDataException>();
        fixture.QueueRows.Should().BeEmpty();
    }

    [Fact]
    public async Task Failed_local_observation_has_truthful_failed_receipt_and_manual_dispatch_is_bounded()
    {
        using var fixture = new Fixture { QueueActionOutcome = CapabilityOutcome.Failed };
        await using var queue = fixture.QueueService();
        await queue.ExecuteCommandAsync(fixture.QueueCommand(SessionCommandOperation.QueueEnqueue), RequestOrigin.ActivatedVoice, () => true, fixture.Token);
        var reply = await queue.ExecuteCommandAsync(fixture.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = 1 },
            RequestOrigin.LocalUi, () => true, fixture.Token);
        reply.QueueDispatch!.Single().Entry.State.Should().Be(SessionQueueState.Failed);
        reply.QueueDispatch!.Single().Version.Should().BeNull();
        var unknown = await queue.ExecuteCommandAsync(fixture.QueueCommand(SessionCommandOperation.QueueStatus),
            RequestOrigin.LocalUi, () => true, fixture.Token);
        unknown.QueueEntry.Should().BeNull();
        var empty = await queue.ExecuteCommandAsync(fixture.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = fixture.QueueRevision },
            RequestOrigin.LocalUi, () => true, fixture.Token);
        empty.QueueDispatch.Should().BeEmpty();
    }

    [Fact]
    public async Task Fresh_dispatch_is_bounded_to_32_and_retained_causes_are_optional_not_authority()
    {
        using var fixture = new Fixture();
        var now = fixture.QueueTime.GetUtcNow();
        for (var index = 0; index < 33; index++)
        {
            fixture.QueueRows.Add(new(HostRequest.Create(RequestOrigin.LocalUi), new(1), new(1), index + 1,
                SessionQueueState.Pending, fixture.QueueRun, 1, now, now.AddMinutes(30)));
        }
        await using var queue = fixture.QueueService();
        var result = await queue.ExecuteCommandAsync(fixture.QueueCommand(SessionCommandOperation.QueueDispatch),
            RequestOrigin.LocalUi, () => true, fixture.Token);
        result.QueueDispatch.Should().HaveCount(32);
        fixture.QueueRows.Should().ContainSingle(entry => entry.IsPending);
        fixture.ActionRequests.Should().HaveCount(32);
    }

    [Theory]
    [InlineData(1, -1)]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    [InlineData(5, -1)]
    [InlineData(5, 0)]
    [InlineData(5, 1)]
    [InlineData(60, -1)]
    [InlineData(60, 0)]
    [InlineData(60, 1)]
    public async Task MonotonicNearEqualAndAfterDeadlineEnforceCapturedBudgetNotPendingWait(int minutes, int offsetTicks)
    {
        using var fixture = new Fixture();
        await using var settings = new SessionQueueConfigurationTestFixture();
        await settings.Refresh();
        await settings.Set(minutes.ToString(System.Globalization.CultureInfo.InvariantCulture), SessionQueueOption.ActiveBudgetMinutes);
        await using var queue = fixture.QueueService(slots: 2, clock: fixture.QueueTime, configuration: settings.Service);
        var command = fixture.QueueCommand(SessionCommandOperation.QueueEnqueue) with { DependencyTaskId = Guid.NewGuid() };
        var accepted = await queue.ExecuteCommandAsync(command, RequestOrigin.LocalUi, () => true, fixture.Token);
        accepted.Queue!.Entries.Single().Dependency!.Value.Value.Should().Be(command.DependencyTaskId!.Value);
        fixture.QueueRows[0] = fixture.QueueRows[0] with { Dependency = null };
        fixture.QueueTime.Ticks = TimeSpan.FromMinutes(4).Ticks;
        fixture.OnObserve = () => fixture.QueueTime.Ticks += TimeSpan.FromMinutes(minutes).Ticks + offsetTicks;
        var result = await queue.ExecuteCommandAsync(fixture.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = 1 },
            RequestOrigin.LocalUi, () => true, fixture.Token);
        var receipt = result.QueueDispatch!.Single();
        receipt.Entry.ActiveBudgetMinutes.Should().Be(minutes);
        receipt.Entry.ActiveDeadlineAt.Should().Be(fixture.QueueTime.GetUtcNow().AddMinutes(minutes));
        receipt.Entry.State.Should().Be(offsetTicks < 0 ? SessionQueueState.Succeeded : SessionQueueState.Failed);
        if (offsetTicks < 0) { receipt.Version!.Version.Should().Be("1.0.0"); }
        else { receipt.Version.Should().BeNull(); }
    }

    [Fact]
    public async Task Drain_keeps_the_first_failure_and_awaits_every_already_admitted_callback()
    {
        using var fixture = new Fixture();
        var now = fixture.QueueTime.GetUtcNow();
        var entry = new SessionQueueEntry(fixture.Request, new(1), new(1), 1, SessionQueueState.Succeeded,
            fixture.QueueRun, 1, now, now.AddMinutes(30));
        var receipt = new SessionQueueDispatchReceipt(entry, null);
        var original = new IOException("Original storage uncertainty.");
        var late = new IOException("Late callback failure.");
        var receipts = new List<SessionQueueDispatchReceipt>();
        (await SessionQueueService.DrainAsync([Task.FromResult(receipt), Task.FromException<SessionQueueDispatchReceipt>(late)],
            receipts, original)).Should().BeSameAs(original);
        receipts.Should().ContainSingle().Which.Should().Be(receipt);
        (await SessionQueueService.DrainAsync([Task.FromException<SessionQueueDispatchReceipt>(late)], [], null))
            .Should().BeSameAs(late);
    }

    [Fact]
    public async Task Disposal_closes_admission_and_awaits_current_callbacks_without_late_success()
    {
        using var fixture = new Fixture();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var queue = fixture.QueueService();
        await queue.ExecuteCommandAsync(fixture.QueueCommand(SessionCommandOperation.QueueEnqueue), RequestOrigin.LocalUi, () => true, fixture.Token);
        fixture.OnObserve = () => { entered.Set(); release.Wait(fixture.Token); };
        var dispatch = queue.ExecuteCommandAsync(fixture.QueueCommand(SessionCommandOperation.QueueDispatch) with { QueueRevision = 1 },
            RequestOrigin.LocalUi, () => true, fixture.Token);
        await Task.Run(() => entered.Wait(fixture.Token), fixture.Token);
        var disposing = queue.DisposeAsync().AsTask();
        disposing.IsCompleted.Should().BeFalse();
        release.Set();
        var outcome = () => dispatch;
        await outcome.Should().ThrowAsync<InvalidOperationException>();
        await disposing;
        fixture.QueueRows.Should().NotContain(entry => entry.State == SessionQueueState.Succeeded);
    }

    private partial class Fixture : ISessionQueueStore, IDeterministicVersionQueueAction
    {
        internal List<SessionQueueEntry> QueueRows { get; } = [];
        internal long QueueRevision { get; private set; }
        internal void AdvanceQueueRevision() => QueueRevision++;
        internal string? QueueFailure { get; set; }
        internal Action? OnObserve { get; set; }
        internal Action? BeforeAdmit { get; set; }
        internal Func<SessionQueueLimits, Task>? BeforeAdmitAsync { get; set; }
        internal Func<SessionQueueEntry, SessionQueueEntry>? AdmissionReceipt { get; set; }
        internal Action? BeforeComplete { get; set; }
        internal Action? AfterComplete { get; set; }
        internal Action<int>? BeforeFindReady { get; set; }
        private int findReadyCalls;
        // Multi-slot dispatch reads ready rows while admitted slots observe and complete on pool threads.
        private readonly Lock concurrentSlotGate = new();
        internal Action? AfterQueueRead { get; set; }
        internal Func<SessionQueueSnapshot, SessionQueueSnapshot>? QueueReadProjection { get; set; }
        internal CapabilityOutcome QueueActionOutcome { get; init; } = CapabilityOutcome.Succeeded;
        internal int QueueActions { get; private set; }
        internal List<HostRequest> ActionRequests { get; } = [];
        internal List<int> ActionLinks { get; } = [];
        internal List<EventId> QueueEvents { get; } = [];
        internal List<string> QueueMessages { get; } = [];
        private readonly Guid queueRun = Guid.NewGuid();
        internal Guid QueueRun => queueRun;
        internal QueueClock QueueTime { get; } = new();
        internal SessionQueueLimits? LastAdmittedLimits { get; private set; }
        internal Func<SessionQueueLimits, Task>? BeforeEnqueue { get; set; }
        internal HostRevision? LastExpectedDependencyRevision { get; private set; }
        private SessionQueueDispatchControl? dispatchControl;
        private SessionQueueOrder? explicitOrder;
        internal Action? BeforeMove { get; set; }
        internal Action? AfterMove { get; set; }
        internal Action? AfterPauseControl { get; set; }
        public ValueTask HoldDispatchControlAsync(SessionQueueSnapshot expected, CancellationToken token)
        {
            if (dispatchControl == expected.DispatchControl) { dispatchControl = dispatchControl! with { Held = true }; }
            return ValueTask.CompletedTask;
        }
        internal SessionQueueService QueueService(int slots = 1, TimeProvider? clock = null, SessionQueueConfigurationService? configuration = null) =>
            new(this, this, new(this), this, this, new(executionSlots: slots), new QueueLogger(this), clock ?? QueueTime, configuration);
        internal SessionCommand QueueCommand(SessionCommandOperation operation) => new(operation, Request.SessionId.Value, 1)
        {
            WorkRequestId = Guid.NewGuid(), TaskId = Guid.NewGuid(), TaskRevision = 1,
        };
        private void QueueCheck(string boundary)
        {
            if (string.Equals(QueueFailure, boundary, StringComparison.Ordinal)) { throw new IOException("Private queue boundary failed."); }
        }
        public ValueTask<SessionQueueSnapshot> ReadQueueAsync(HostId<SessionIdentity> session, CancellationToken token)
        {
            QueueCheck("read");
            QueueCheck("dispatch-read");
            AfterQueueRead?.Invoke();
            var snapshot = QueueSnapshot(session);
            return ValueTask.FromResult(QueueReadProjection?.Invoke(snapshot) ?? snapshot);
        }
        private SessionQueueSnapshot QueueSnapshot(HostId<SessionIdentity> session) =>
            new(session, new(1), QueueRevision, QueueRows.Where(entry => entry.IsPending || entry.IsCurrent)
                .OrderBy(entry => SessionQueueOrdering.Key(entry, explicitOrder is null ? [] : [explicitOrder])).ToArray())
            { DispatchControl = dispatchControl ?? new(queueRun, new(1), 0, ControlRevision, false, false),
                Orders = explicitOrder is null ? [] : [explicitOrder] };
        public ValueTask<SessionQueueSnapshot> MovePendingAsync(HostRequest control, SessionQueueMoveReview review,
            Func<bool> eligible, CancellationToken token)
        {
            BeforeMove?.Invoke();
            if (!eligible() || review.Queue.Revision != QueueRevision) { throw new InvalidOperationException("The exact queue changed."); }
            QueueCheck("move");
            var ids = review.Queue.Entries.Where(entry => entry.IsPending).Select(entry => entry.Request.TaskId).ToArray();
            var selected = Array.IndexOf(ids, review.Selected.Request.TaskId);
            var neighbor = Array.IndexOf(ids, review.Neighbor.Request.TaskId);
            (ids[selected], ids[neighbor]) = (ids[neighbor], ids[selected]);
            explicitOrder = new(1, Guid.NewGuid(), control.SessionId, new(1), queueRun, 1, [.. ids]);
            QueueRevision++;
            dispatchControl = review.Queue.DispatchControl! with { Revision = review.Queue.DispatchControl.Revision + 1 };
            TaskWrites.Add(new(control, new(2), HostTaskState.Succeeded));
            AfterMove?.Invoke();
            return ValueTask.FromResult(QueueSnapshot(control.SessionId) with { MoveReceipt = SessionQueueMoveReceipt.FromReview(review) });
        }
        public ValueTask<SessionQueueRequeueReview> ReviewExpiredAsync(SessionQueueSnapshot expected, HostId<TaskIdentity> task,
            HostRevision entryRevision, HostRequest fresh, long admissionRevision, SessionQueueLimits limits,
            long configurationRevision, Func<bool> eligible, CancellationToken token)
        {
            var original = QueueRows.Single(entry => entry.Request.TaskId == task);
            var originalTask = new HostTaskRecord(original.Request, new(1), HostTaskState.IntentRecorded);
            SessionQueueRequeue.RequireExpired(original, originalTask, queueRun, expected.Generation, admissionRevision, QueueTime.GetUtcNow());
            if (!eligible() || original.Revision != entryRevision) { throw new InvalidOperationException("Stale expiry review."); }
            return ValueTask.FromResult(new SessionQueueRequeueReview(Guid.NewGuid(), expected, original, originalTask,
                fresh, admissionRevision, limits, configurationRevision, QueueTime.GetUtcNow(), QueueTime.GetUtcNow().AddMinutes(limits.PendingLifetimeMinutes)));
        }
        public ValueTask<SessionQueueSnapshot> RequeueExpiredAsync(HostRequest control, SessionQueueRequeueReview review,
            SessionQueueLimits limits, long configurationRevision, Func<bool> eligible, CancellationToken token)
        {
            BeforeMove?.Invoke();
            if (!eligible() || review.Queue.Revision != QueueRevision || review.Limits != limits
                || review.ConfigurationRevision != configurationRevision) { throw new InvalidOperationException("Stale expiry confirmation."); }
            QueueCheck("requeue");
            var index = QueueRows.IndexOf(review.Original);
            QueueRows[index] = review.Original with { State = SessionQueueState.Removed, Revision = new(2) };
            var fresh = review.Original with { Request = review.FreshRequest, Position = QueueRevision + 100,
                EnqueuedAt = review.EnqueuedAt, ExpiresAt = review.ExpiresAt, RecordVersion = 2,
                PendingLifetimeMinutes = limits.PendingLifetimeMinutes };
            QueueRows.Add(fresh);
            explicitOrder = new(1, Guid.NewGuid(), control.SessionId, new(1), queueRun, 1,
                [.. QueueRows.Where(entry => entry.IsPending).Select(entry => entry.Request.TaskId)]);
            QueueRevision++;
            dispatchControl = review.Queue.DispatchControl;
            TaskWrites.Add(new(control, new(2), HostTaskState.Succeeded));
            AfterMove?.Invoke();
            return ValueTask.FromResult(QueueSnapshot(control.SessionId) with
            {
                RequeueReceipt = new(review.Id, review.Queue.Revision, review.Queue.DispatchControl!, review.Original,
                    review.OriginalTask, fresh, configurationRevision),
            });
        }
        public ValueTask<SessionQueueSnapshot> CancelSelectedPendingAsync(HostRequest control, SessionQueueCancelReview review,
            Func<bool> eligible, CancellationToken token)
        {
            BeforeMove?.Invoke();
            if (!eligible() || review.Queue.Revision != QueueRevision || review.Queue.DispatchControl != QueueSnapshot(control.SessionId).DispatchControl)
            { throw new InvalidOperationException("The exact selected queue changed."); }
            QueueCheck("cancel-selected");
            var members = SessionQueueCancellation.Select(QueueSnapshot(control.SessionId),
                [.. review.Entries.Select(entry => new SessionQueueSelection(entry.Request.TaskId, entry.Revision))]);
            foreach (var entry in members)
            {
                var index = QueueRows.IndexOf(entry);
                QueueRows[index] = entry with { State = SessionQueueState.Cancelled, Revision = new(entry.Revision.Value + 1) };
            }
            if (explicitOrder is not null)
            {
                explicitOrder = explicitOrder with { Tasks = [.. explicitOrder.Tasks.Where(id => !members.Any(entry => entry.Request.TaskId == id))] };
            }
            QueueRevision++;
            dispatchControl = review.Queue.DispatchControl;
            TaskWrites.Add(new(control, new(2), HostTaskState.Succeeded));
            AfterMove?.Invoke();
            return ValueTask.FromResult(QueueSnapshot(control.SessionId) with { CancelReceipt = SessionQueueCancelReceipt.FromReview(review) });
        }
        public ValueTask<SessionQueueSnapshot> SetDispatchPausedAsync(HostRequest control, HostRevision generation,
            long expectedQueueRevision, Guid expectedRunId, long expectedControlRevision, long admissionRevision,
            bool paused, Func<bool> eligible, CancellationToken token)
        {
            dispatchControl = new(expectedRunId, generation, expectedControlRevision + 1, admissionRevision, paused, false);
            TaskWrites.Add(new(control, new(2), HostTaskState.Succeeded));
            AfterPauseControl?.Invoke();
            return ValueTask.FromResult(QueueSnapshot(control.SessionId));
        }
        public ValueTask<SessionQueueEntry?> ReadQueueEntryAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task, CancellationToken token) =>
            ValueTask.FromResult(QueueRows.SingleOrDefault(entry => entry.Request.TaskId == task));
        public async ValueTask<SessionQueueSnapshot> EnqueueAsync(HostRequest control, HostRequest work, HostRevision generation,
            long expectedRevision, long admissionRevision, HostId<TaskIdentity>? dependency, SessionQueueLimits limits,
            Func<bool> eligible, CancellationToken token, SessionQueueReadProfile profile = SessionQueueReadProfile.Version,
            HostRevision? expectedDependencyRevision = null, SessionQueueCapabilityTarget? target = null,
            SessionQueueDispatchControl? expectedControl = null)
        {
            SessionQueueReadProfiles.Validate(profile, target);
            LastExpectedDependencyRevision = expectedDependencyRevision;
            QueueCheck("enqueue");
            if (BeforeEnqueue is { } before) { await before(limits); }
            if (!eligible()) { throw new InvalidOperationException("Private admission changed."); }
            if (expectedControl is not null && (expectedRevision != QueueRevision
                || expectedControl != QueueSnapshot(control.SessionId).DispatchControl))
            {
                throw new InvalidOperationException("The reviewed exact queue/control changed.");
            }
            if (QueueRows.Count(entry => entry.IsPending && entry.Request.SessionId == work.SessionId) >= limits.PendingPerSession)
            { throw new InvalidOperationException("The pending queue is full."); }
            var now = QueueTime.GetUtcNow();
            QueueRows.Add(new(work, generation, new(1), ++QueueRevision, SessionQueueState.Pending, queueRun,
                admissionRevision, now, now.AddMinutes(limits.PendingLifetimeMinutes), dependency,
                RecordVersion: profile == SessionQueueReadProfile.Version ? SessionQueueEntry.CapturedLifetimeRecordVersion
                    : profile is SessionQueueReadProfile.Capability or SessionQueueReadProfile.RuntimeStatus
                        ? SessionQueueEntry.TargetedReadRecordVersion : SessionQueueEntry.FixedReadRecordVersion,
                PendingLifetimeMinutes: limits.PendingLifetimeMinutes, Profile: profile == SessionQueueReadProfile.Version ? null : profile, Target: target));
            var snapshot = QueueSnapshot(control.SessionId);
            return snapshot;
        }
        public ValueTask<SessionQueueSnapshot> RemovePendingAsync(HostRequest control, HostRevision generation,
            long expectedRevision, HostId<TaskIdentity>? task, HostRevision? entryRevision, SessionQueueState outcome,
            Func<bool> eligible, CancellationToken token)
        {
            foreach (var entry in QueueRows.Where(entry => entry.IsPending && (task is null || entry.Request.TaskId == task)).ToArray())
            {
                QueueRows[QueueRows.IndexOf(entry)] = entry with { State = outcome, Revision = new(2) };
                QueueRevision++;
            }
            return ValueTask.FromResult(QueueSnapshot(control.SessionId));
        }
        public ValueTask<SessionQueueEntry?> FindReadyAsync(long admissionRevision, SessionQueueLimits limits, CancellationToken token)
        {
            BeforeFindReady?.Invoke(Interlocked.Increment(ref findReadyCalls));
            QueueCheck("find");
            lock (concurrentSlotGate)
            {
                return ValueTask.FromResult(SessionQueuePolicy.SelectReady(QueueRows,
                    new Dictionary<HostId<TaskIdentity>, HostTaskState>(), queueRun, QueueTime.GetUtcNow(), admissionRevision, limits));
            }
        }
        public async ValueTask<SessionQueueAdmissionReceipt> AdmitAsync(SessionQueueEntry expected, long admissionRevision,
            SessionQueueLimits limits, Func<bool> eligible, CancellationToken token)
        {
            QueueCheck("admit");
            if (BeforeAdmitAsync is { } before) { await before(limits); }
            BeforeAdmit?.Invoke();
            if (!eligible()) { throw new InvalidOperationException("Private admission changed."); }
            LastAdmittedLimits = limits;
            SessionQueueEntry next;
            long started;
            lock (concurrentSlotGate)
            {
                QueueRevision = Math.Max(QueueRevision, QueueRows.Max(entry => entry.Position));
                started = QueueTime.GetTimestamp();
                next = expected.Admit(new(2), ++QueueRevision, QueueTime.GetUtcNow(), limits.ActiveBudgetMinutes);
                QueueRows[QueueRows.IndexOf(expected)] = next;
            }
            return new SessionQueueAdmissionReceipt(AdmissionReceipt?.Invoke(next) ?? next, started);
        }
        public ValueTask<SessionQueueEntry> CompleteAsync(SessionQueueEntry expected, SessionQueueState outcome,
            Func<bool> eligible, CancellationToken token, CapabilityReply? result = null)
        {
            QueueCheck("complete");
            BeforeComplete?.Invoke();
            if (!eligible()) { throw new InvalidOperationException("Private receipt admission changed."); }
            var next = expected with { State = outcome, Revision = new(3), Result = result };
            lock (concurrentSlotGate)
            {
                QueueRows[QueueRows.IndexOf(expected)] = next;
                QueueRevision++;
            }
            AfterComplete?.Invoke();
            return ValueTask.FromResult(next);
        }
        public CapabilityReply Observe(SessionQueueReadProfile profile, CancellationToken token, SessionQueueCapabilityTarget? target = null)
        {
            LastObservedTarget = target;
            QueueCheck("action");
            lock (concurrentSlotGate)
            {
                QueueActions++;
                ActionRequests.Add(HostActivity.RequireCurrent().Request);
                ActionLinks.Add(HostActivity.RequireCurrent().Activity!.Links.Count());
            }
            OnObserve?.Invoke();
            if (QueueReply is { } supplied) { return supplied; }
            return new(QueueActionOutcome, "observed", Version: QueueActionOutcome == CapabilityOutcome.Succeeded
                ? new("1.0.0", "Not a provider receipt.") : null);
        }
        internal CapabilityReply? QueueReply { get; set; }
        internal SessionQueueCapabilityTarget? LastObservedTarget { get; private set; }
        private sealed class QueueLogger(Fixture fixture) : ILogger<SessionQueueService>
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                fixture.QueueEvents.Add(eventId);
                fixture.QueueMessages.Add(formatter(state, exception));
            }
        }
        internal sealed class QueueClock : TimeProvider
        {
            internal long Ticks { get; set; }
            public override long TimestampFrequency => TimeSpan.TicksPerSecond;
            public override long GetTimestamp() => Ticks;
            public override DateTimeOffset GetUtcNow() => new(2026, 10, 9, 0, 0, 0, TimeSpan.Zero);
        }
    }
}
