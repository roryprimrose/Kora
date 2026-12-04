namespace Kora.Core.Scripts;

/// <summary>The complete reviewed text of one script run, its display name and its time limit.</summary>
public sealed class ScriptRunDefinition
{
    public const int MaximumTextLength = 262_144;
    public static readonly TimeSpan MaximumTimeLimit = TimeSpan.FromMinutes(30);

    public ScriptRunDefinition(string name, string text, TimeSpan timeLimit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        if (name.Length > 200 || name.Any(char.IsControl) || text.Length > MaximumTextLength
            || timeLimit <= TimeSpan.Zero || timeLimit > MaximumTimeLimit)
        { throw new InvalidDataException("The script name, text or time limit is outside its bounds."); }
        Name = name;
        Text = text;
        TimeLimit = timeLimit;
    }

    public string Name { get; }
    public string Text { get; }
    public TimeSpan TimeLimit { get; }
}
