using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Tools;

namespace Kora.Application.UnitTests.Presentation;

public sealed class SessionQueueTextTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
    private readonly HostId<SessionIdentity> session = new(Guid.NewGuid());

    [Fact]
    public void MissingStatusRecordWithoutPauseRecordPointsToTheQueueList()
    {
        var task = Guid.NewGuid();
        var command = new SessionCommand(SessionCommandOperation.QueueStatus, session.Value) { TaskId = task };
        var result = new SessionCommandResult("not-found", "") { Queue = Snapshot([]) };

        SessionQueueText.Format(command, result).Split('\n').Should().Equal(
            $"Session {session.Value:D} | generation 1 | queue revision 4",
            "Pause status not recorded.",
            $"No queue record found for task {task:D}. Use queue list {session.Value:D} to check the ID.");
    }

    [Fact]
    public void SavedStatusRecordShowsBothPauseAndHoldForTheRecordedRun()
    {
        var run = Guid.NewGuid();
        var entry = Entry(null, run);
        entry.Validate();
        var command = new SessionCommand(SessionCommandOperation.QueueStatus, session.Value) { TaskId = entry.Request.TaskId.Value };
        var result = new SessionCommandResult("found", "")
        {
            Queue = Snapshot([entry]) with { DispatchControl = new(run, new(1), 3, 2, Paused: true, Held: true) },
            QueueEntry = entry,
        };

        var lines = SessionQueueText.Format(command, result).Split('\n');

        lines[1].Should().Be($"Run {run:D} | pause revision 3");
        lines[2].Should().StartWith("Paused: new queue work won't start in this run.");
        lines[3].Should().StartWith("On hold: ");
        lines[4].Should().StartWith($"{entry.Request.TaskId.Value:D} | Pending | revision 1 | ");
        lines[5].Should().Be(Timing(entry));
        lines.Should().HaveCount(6).And.NotContain(line => line.StartsWith("No queue record", StringComparison.Ordinal));
    }

    [Fact]
    public void SelectedConfirmWithReceiptListsOnlyTheReceiptMembersAsCancelled()
    {
        var run = Guid.NewGuid();
        var first = Entry(null, run);
        var second = Entry(null, run);
        var untouched = Entry(null, run);
        var receipt = new SessionQueueCancelReceipt(Guid.NewGuid(), 5, run, 2, 0, [first, second], Now);
        receipt.Validate();
        var command = new SessionCommand(SessionCommandOperation.QueueCancelSelectedConfirm, session.Value, 1);
        var result = new SessionCommandResult("cancelled", "")
        {
            Queue = Snapshot([untouched]) with { DispatchControl = new(run, new(1), 3, 2, Paused: false, Held: false) },
            QueueCancelReceipt = receipt,
        };

        var lines = SessionQueueText.Format(command, result).Split('\n');

        lines[2].Should().Be("Not paused or on hold.");
        lines[3].Should().StartWith("Cancelled the reviewed tasks together.").And.Contain("No running work was stopped.");
        lines[4..].Should().Equal(
            $"Cancelled task {first.Request.TaskId.Value:D} | request {first.Request.RequestId.Value:D}",
            $"Cancelled task {second.Request.TaskId.Value:D} | request {second.Request.RequestId.Value:D}");
        lines.Should().NotContain(line => line.Contains(untouched.Request.TaskId.Value.ToString("D"), StringComparison.Ordinal));
    }

    [Fact]
    public void NumberedChoiceWithSavedRecordShowsThatEntryUnderItsNumberWithoutListGuidance()
    {
        var other = Entry(null);
        var chosen = Entry(null);
        chosen.Validate();
        var result = new SessionCommandResult("found", "") { Queue = Snapshot([other, chosen]), QueueEntry = chosen };

        var lines = SessionQueueText.Selected(result, [other, chosen], 2).Split('\n');

        lines[2].Should().StartWith($"2: {chosen.Request.TaskId.Value:D} | Pending | revision 1 | ");
        lines[3].Should().Be(Timing(chosen));
        lines.Should().HaveCount(4);
    }

    [Theory]
    [InlineData(SessionQueueReadProfile.Version)]
    [InlineData(SessionQueueReadProfile.Capabilities)]
    [InlineData(SessionQueueReadProfile.Readiness)]
    [InlineData(SessionQueueReadProfile.Runtimes)]
    [InlineData(SessionQueueReadProfile.Capability)]
    [InlineData(SessionQueueReadProfile.RuntimeStatus)]
    public void SavedReadShowsTheResultItsReadProfileOwns(SessionQueueReadProfile profile)
    {
        var entry = Succeeded(profile, Reply(profile));
        entry.ValidateStoredResult();

        var lines = Status(entry).Split('\n');

        lines[2].Should().StartWith($"{entry.Request.TaskId.Value:D} | Succeeded | revision 3 | {SessionQueueReadProfiles.Describe(profile, entry.Target)}");
        lines[3].Should().StartWith(Timing(entry) + " | active deadline ");
        var descriptor = ReadOnlyCapabilityCatalog.FindExact(ReadOnlyCapabilityCatalog.Version)!;
        var capability = $"{descriptor.Id}: {descriptor.Availability}, {descriptor.Effect}, {descriptor.Input} to {descriptor.Output}. ";
        var runtime = $"{ReadOnlyCapabilityCatalog.LocalRuntimeId}: Local, Available, Ready - observed {LocalTimeDisplay.Format(Now)}. Tool loop qualified: False.";
        string[] expected = profile switch
        {
            SessionQueueReadProfile.Version => ["1.0.0: fixed"],
            SessionQueueReadProfile.Capabilities => ["Capabilities (1 of 1):", capability],
            SessionQueueReadProfile.Readiness => ["Readiness (1 of 1):", $"voice: Unavailable, Missing - not installed {LocalTimeDisplay.Format(Now)}"],
            SessionQueueReadProfile.Runtimes => ["Runtimes (1 of 1):", runtime],
            SessionQueueReadProfile.Capability => [capability],
            _ => [runtime],
        };
        lines[4..].Should().HaveCount(expected.Length);
        lines[4..].Zip(expected).Should().OnlyContain(pair => pair.First.StartsWith(pair.Second, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(SessionQueueReadProfile.Version, CapabilityOutcome.Failed)]
    [InlineData(SessionQueueReadProfile.Version, CapabilityOutcome.Succeeded)]
    [InlineData(SessionQueueReadProfile.RuntimeStatus, CapabilityOutcome.Succeeded)]
    public void SavedResultThatTheReadWouldNotAcceptFailsInsteadOfShowingIt(SessionQueueReadProfile profile, CapabilityOutcome outcome)
    {
        var other = profile == SessionQueueReadProfile.Version ? SessionQueueReadProfile.Readiness : SessionQueueReadProfile.Capability;
        var reply = outcome == CapabilityOutcome.Succeeded ? Reply(other) : Reply(profile) with { Outcome = outcome, Reason = "provider said no" };
        var entry = Succeeded(profile, reply);
        entry.Invoking(item => item.ValidateStoredResult()).Should().Throw<InvalidDataException>("the store rejects the same entry");

        var format = () => Status(entry);

        format.Should().Throw<InvalidDataException>().WithMessage("The saved queue result doesn't match its read.");
    }

    [Fact]
    public void SelectedConfirmWithoutCancellationReceiptFailsInsteadOfClaimingCancellation()
    {
        var command = new SessionCommand(SessionCommandOperation.QueueCancelSelectedConfirm, session.Value, 1);
        var result = new SessionCommandResult("cancelled", "") { Queue = Snapshot([]) };

        var format = () => SessionQueueText.Format(command, result);

        format.Should().Throw<InvalidDataException>().WithMessage("The cancellation receipt is missing.");
    }

    [Fact]
    public void NumberedChoiceWithoutSavedRecordAsksForTheCurrentNumbers()
    {
        var result = new SessionCommandResult("not-found", "") { Queue = Snapshot([]) };

        SessionQueueText.Selected(result, [Entry(null)], 1).Split('\n')[^1].Should()
            .Be("No saved record for this item. Use queue list selected to check the current numbers.");
    }

    [Fact]
    public void SelectedListShowsADependencyOnlyForTheEntryThatHasOne()
    {
        var dependency = new HostId<TaskIdentity>(Guid.NewGuid());
        var dependent = Entry(dependency);
        var independent = Entry(null);
        dependent.Validate();
        independent.Validate();
        var result = new SessionCommandResult("listed", "") { Queue = Snapshot([dependent, independent]) };

        var lines = SessionQueueText.Selected(result, [dependent, independent], null).Split('\n');

        lines[2].Should().StartWith($"1: {dependent.Request.TaskId.Value:D} | Pending | revision 1 | ");
        lines[3].Should().Be(Timing(dependent) + $" | depends on {dependency.Value:D}");
        lines[4].Should().StartWith($"2: {independent.Request.TaskId.Value:D} | Pending | revision 1 | ");
        lines[5].Should().Be(Timing(independent));
        lines[^1].Should().StartWith("Use queue status, queue cancel or queue remove");
        lines.Should().HaveCount(7);
    }

    private static string Timing(SessionQueueEntry entry) =>
        $"Request {entry.Request.RequestId.Value:D} | queued {LocalTimeDisplay.Format(entry.EnqueuedAt)}"
        + $" | waiting deadline {LocalTimeDisplay.Format(entry.ExpiresAt)}";

    private SessionQueueSnapshot Snapshot(IReadOnlyList<SessionQueueEntry> entries) => new(session, new(1), 4, entries);

    private string Status(SessionQueueEntry entry) => SessionQueueText.Format(
        new SessionCommand(SessionCommandOperation.QueueStatus, session.Value) { TaskId = entry.Request.TaskId.Value },
        new SessionCommandResult("found", "") { Queue = Snapshot([entry]), QueueEntry = entry });

    private SessionQueueEntry Succeeded(SessionQueueReadProfile profile, CapabilityReply reply)
    {
        var targeted = profile is SessionQueueReadProfile.Capability or SessionQueueReadProfile.RuntimeStatus;
        var pending = Entry(null) with
        {
            RecordVersion = targeted ? SessionQueueEntry.TargetedReadRecordVersion : SessionQueueEntry.FixedReadRecordVersion,
            PendingLifetimeMinutes = SessionQueueLimits.DefaultPendingLifetimeMinutes,
            Profile = profile,
            Target = profile == SessionQueueReadProfile.Capability ? new(ReadOnlyCapabilityCatalog.Version) : null,
        };
        return pending.Admit(new(2), 2, Now, 5) with { State = SessionQueueState.Succeeded, Revision = new(3), Result = reply };
    }

    private static CapabilityReply Reply(SessionQueueReadProfile profile)
    {
        var descriptor = ReadOnlyCapabilityCatalog.FindExact(ReadOnlyCapabilityCatalog.Version)!;
        var runtime = new RuntimeObservation(ReadOnlyCapabilityCatalog.LocalRuntimeId, RuntimeLocality.Local,
            CapabilityAvailability.Available, DependencyReadiness.Ready, "observed", Now, false);
        return profile switch
        {
            SessionQueueReadProfile.Version => new(CapabilityOutcome.Succeeded, "observed", Version: new("1.0.0", "fixed")),
            SessionQueueReadProfile.Capabilities => new(CapabilityOutcome.Succeeded, "catalogue", Capabilities: new([descriptor], 1, null)),
            SessionQueueReadProfile.Readiness => new(CapabilityOutcome.Succeeded, "recorded", Readiness: new(
                [new ReadinessObservation("voice", DependencyReadiness.Missing, CapabilityAvailability.Unavailable, "not installed", Now)], 1, null)),
            SessionQueueReadProfile.Runtimes => new(CapabilityOutcome.Succeeded, "recorded", Runtimes: new([runtime], 1, null)),
            SessionQueueReadProfile.Capability => new(CapabilityOutcome.Succeeded, "admitted-read-only", Descriptor: descriptor),
            _ => new(CapabilityOutcome.Succeeded, "recorded", Runtime: runtime),
        };
    }

    private SessionQueueEntry Entry(HostId<TaskIdentity>? dependency, Guid? run = null) =>
        new(new(new(Guid.NewGuid()), session, new(Guid.NewGuid()), RequestOrigin.LocalUi), new(1), new(1), 1,
            SessionQueueState.Pending, run ?? Guid.NewGuid(), 0, Now, Now.AddMinutes(SessionQueueLimits.DefaultPendingLifetimeMinutes),
            dependency);
}
