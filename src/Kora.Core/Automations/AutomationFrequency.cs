namespace Kora.Core.Automations;

/// <summary>Whether the schedule denotes a single instant or a local wall time.</summary>
public enum AutomationFrequency
{
    Once,
    Daily,
    Weekdays,
}
