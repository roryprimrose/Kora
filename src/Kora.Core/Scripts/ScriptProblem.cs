namespace Kora.Core.Scripts;

/// <summary>A mistake PowerShell found in the script text before it ran.</summary>
public sealed record ScriptProblem
{
    public ScriptProblem(int line, string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (line < 1 || message.Length is 0 or > 300) { throw new InvalidDataException("A script problem needs a line and a short message."); }
        Line = line;
        Message = message;
    }

    public int Line { get; }
    public string Message { get; }
}
