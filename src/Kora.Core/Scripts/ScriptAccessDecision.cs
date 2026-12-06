namespace Kora.Core.Scripts;

public enum ScriptAccessDecision
{
    Allowed,
    /// <summary>The command fails with a plain error; the script keeps running.</summary>
    Denied,
    /// <summary>The user chose to stop the whole run.</summary>
    CancelRun,
}
