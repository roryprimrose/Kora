namespace Kora.Core.Automations;

/// <summary>A compare-and-swap against the last inspected version. Only a reviewed delete removes the row.</summary>
public sealed record AutomationWrite(Guid Id, long ExpectedRevision, AutomationRecord? Replacement, string Action)
{
    public const string ControlSessionAction = "session.create.automation-control";

    public static bool IsSystemAction(string action) =>
        action is "automation.claim" or "automation.missed" or "automation.bind" or "automation.finish" or "automation.interrupted";

    public static bool IsManagementAction(string action) =>
        action is "automation.create" or "automation.edit" or "automation.pause" or "automation.resume"
            or "automation.skip" or "automation.runnow" or "automation.delete";

    public void Validate()
    {
        if (Id == Guid.Empty || ExpectedRevision < 0 || !IsSystemAction(Action) && !IsManagementAction(Action)
            || (ExpectedRevision == 0) != string.Equals(Action, "automation.create", StringComparison.Ordinal)
            || (Replacement is null) != string.Equals(Action, "automation.delete", StringComparison.Ordinal))
        { throw new InvalidDataException("The automation action does not match the inspected revision."); }
        if (Replacement is not null)
        {
            Replacement.Validate();
            if (Replacement.Entry.Id != Id || Replacement.Entry.Revision != checked(ExpectedRevision + 1))
            { throw new InvalidDataException("The automation revision does not advance the inspected record."); }
        }
    }
}
