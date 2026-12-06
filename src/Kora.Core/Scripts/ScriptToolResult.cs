namespace Kora.Core.Scripts;

/// <summary>
/// What the model is told about one run of the script it wrote: a plain outcome sentence and the start of the run's
/// output. Output is user content: never log or audit it.
/// </summary>
public sealed record ScriptToolResult(ScriptRunOutcome Outcome, string Message, string Output, bool Truncated)
{
    public static string Describe(ScriptRunOutcome outcome) => outcome switch
    {
        ScriptRunOutcome.Completed => "The script ran.",
        ScriptRunOutcome.CompletedWithErrors => "The script ran, but some commands failed. Their errors are in the output.",
        ScriptRunOutcome.Declined => "The user chose not to run the script, so nothing ran. Don't run it again; answer without it.",
        ScriptRunOutcome.Invalid => "PowerShell found mistakes in the script, so it didn't run. The mistakes are in the output.",
        ScriptRunOutcome.Cancelled => "The user stopped the script while it was running. Anything it changed before then stays changed.",
        ScriptRunOutcome.TimedOut => "The script took too long, so Kora stopped it. Anything it changed before then stays changed.",
        ScriptRunOutcome.Unavailable => "PowerShell 7 isn't ready on this PC, so nothing ran. Tell the user to open Settings > Readiness to set it up.",
        ScriptRunOutcome.Failed => "Kora's script host stopped unexpectedly, so the script couldn't finish.",
        _ => throw new InvalidDataException("A script outcome must be known."),
    };
}
