using Kora.Core.Automations;
using Kora.Core.Hosting;

namespace Kora.Application.Hosting;

internal static class AutomationOccurrences
{
    internal static readonly TimeSpan Grace = TimeSpan.FromMinutes(30);

    public static AutomationRecord? Reconcile(AutomationRecord record, DateTimeOffset now)
    {
        var entry = record.Entry;
        if (entry.Paused || entry.NextUtc is not { } due || due > now) { return null; }
        var skipped = new List<AutomationRun>();
        if (entry.MissedUtc is { } missed) { skipped.Add(new(missed, AutomationRunStatus.Skipped, null)); }
        var next = entry.Draft.Schedule.NextAfter(due);
        while (next is { } later && later <= now)
        {
            skipped.Add(new(due, AutomationRunStatus.Skipped, null));
            due = later;
            next = entry.Draft.Schedule.NextAfter(due);
        }
        skipped.Reverse();
        var advanced = record with
        {
            ConsumedUtc = due,
            Entry = entry with { NextUtc = next, MissedUtc = null, History = [.. skipped, .. entry.History] },
        };
        return now - due <= Grace ? Claim(advanced, due) : advanced with
        {
            Entry = advanced.Entry with { Revision = checked(entry.Revision + 1), MissedUtc = due },
        };
    }

    public static AutomationRecord Claim(AutomationRecord record, DateTimeOffset due) => record with
    {
        ClaimId = Guid.NewGuid(),
        Entry = record.Entry with
        {
            Revision = checked(record.Entry.Revision + 1),
            MissedUtc = null,
            History = [new(due, AutomationRunStatus.Running, null), .. record.Entry.History],
        },
    };

    public static AutomationRecord Skip(AutomationRecord record, DateTimeOffset due)
    {
        var entry = record.Entry;
        var history = entry.History.ToList();
        history.Insert(record.ClaimId is null ? 0 : 1, new(due, AutomationRunStatus.Skipped, null));
        return record with
        {
            ConsumedUtc = due,
            Entry = entry with
            {
                Revision = checked(entry.Revision + 1), MissedUtc = null, History = history,
                NextUtc = entry.MissedUtc is null ? entry.Draft.Schedule.NextAfter(due) : entry.NextUtc,
            },
        };
    }

    public static AutomationRecord Bind(AutomationRecord record, HostId<SessionIdentity> session)
    {
        session.Validate();
        var run = record.Entry.History[0];
        if (run.SessionId is not null) { throw new InvalidOperationException("The run already has a session."); }
        return ReplaceCurrent(record, run with { SessionId = session });
    }

    public static AutomationRecord Finish(AutomationRecord record, AutomationRunStatus outcome, bool sameModel)
    {
        var run = record.Entry.History[0];
        if (outcome == AutomationRunStatus.Blocked && sameModel)
        { run = run with { SessionId = run.SessionId ?? record.BlockedSessionId }; }
        if (!Enum.IsDefined(outcome) || outcome is AutomationRunStatus.Running or AutomationRunStatus.Skipped
            || run.SessionId is null && outcome is AutomationRunStatus.Completed or AutomationRunStatus.Blocked)
        { outcome = AutomationRunStatus.Uncertain; }
        return ReplaceCurrent(record, run with { Status = outcome }) with
        {
            ClaimId = null,
            BlockedSessionId = outcome == AutomationRunStatus.Blocked && sameModel ? run.SessionId : null,
        };
    }

    private static AutomationRecord ReplaceCurrent(AutomationRecord record, AutomationRun run) => record with
    {
        Entry = record.Entry with
        {
            Revision = checked(record.Entry.Revision + 1),
            History = [run, .. record.Entry.History.Skip(1)],
        },
    };
}
