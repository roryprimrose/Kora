namespace Kora.Core.Scripts;

public enum ScriptRunOutcome
{
    Completed,
    CompletedWithErrors,
    /// <summary>The user chose not to run the script, or it is set to Never.</summary>
    Declined,
    /// <summary>The script has mistakes, so it never started.</summary>
    Invalid,
    Cancelled,
    TimedOut,
    Failed,
    /// <summary>PowerShell 7 isn't ready, so nothing started.</summary>
    Unavailable,
}
