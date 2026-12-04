namespace Kora.Windows.Scripts;

/// <summary>A program's exit code and bounded output, returned only to the script that ran it.</summary>
internal sealed record ScriptProgramResult(int ExitCode, string Output, string Error)
{
    public const int MaximumTextLength = 65_536;
}
