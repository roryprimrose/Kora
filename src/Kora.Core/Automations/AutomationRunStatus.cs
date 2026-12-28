namespace Kora.Core.Automations;

/// <summary>An occurrence is never unclaimed after a dispatch attempt, even if the outcome is unknown.</summary>
public enum AutomationRunStatus
{
    Running,
    Skipped,
    Completed,
    Cancelled,
    Failed,
    Uncertain,
    Blocked,
    NotSubmitted,
}
