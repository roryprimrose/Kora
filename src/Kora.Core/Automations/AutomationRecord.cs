using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Core.Automations;

/// <summary>Private state. The occurrence cursor survives clock rollback and is independent of retained session links.</summary>
public sealed record AutomationRecord(AutomationEntry Entry, DateTimeOffset? ConsumedUtc, Guid? ClaimId,
    HostId<SessionIdentity>? BlockedSessionId)
{
    public void Validate()
    {
        if (Entry is not { Draft: not null, History: not null, Revision: > 0 } || Entry.Id == Guid.Empty
            || Entry.Draft.Model is not { ModelBinding: not null } model || ProviderProfileRules.IsSnapshotBound(model)
            || Entry.Paused && (Entry.NextUtc is not null || Entry.MissedUtc is not null)
            || Entry.NextUtc is { Offset.Ticks: not 0 } || Entry.MissedUtc is { Offset.Ticks: not 0 }
            || ConsumedUtc is { Offset.Ticks: not 0 } || Entry.NextUtc <= ConsumedUtc
            || Entry.MissedUtc is not null && Entry.MissedUtc != ConsumedUtc
            || ClaimId == Guid.Empty
            || (ClaimId is not null) != (Entry.History.Count > 0 && Entry.History[0]?.Status == AutomationRunStatus.Running))
        { throw new InvalidDataException("The saved automation or occurrence cursor is invalid."); }
        Entry.Draft.Validate();
        BlockedSessionId?.Validate();
        for (var i = 0; i < Entry.History.Count; i++)
        {
            var run = Entry.History[i];
            if (run is null || !Enum.IsDefined(run.Status) || run.DueUtc.Offset != TimeSpan.Zero
                || i != 0 && run.Status == AutomationRunStatus.Running)
            { throw new InvalidDataException("The saved automation run is invalid."); }
            run.SessionId?.Validate();
        }
    }
}
