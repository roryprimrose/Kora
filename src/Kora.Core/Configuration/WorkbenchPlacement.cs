namespace Kora.Core.Configuration;

public sealed record WorkbenchPlacement(WorkbenchBounds? Compact, WorkbenchBounds? Expanded, bool ExpandedMaximized,
    bool IsExpanded = false, bool ActiveSessionsExpanded = true, bool DoneSessionsExpanded = true)
{
    public string Serialize() => string.Join("\n", "3", Compact?.Serialize() ?? "-", Expanded?.Serialize() ?? "-",
        ExpandedMaximized ? "Maximized" : "Normal", IsExpanded ? "Expanded" : "Compact",
        ActiveSessionsExpanded ? "Expanded" : "Collapsed", DoneSessionsExpanded ? "Expanded" : "Collapsed");

    public static WorkbenchPlacement Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var lines = value.Split('\n');
        // Version 2 was written in two distinct shapes: window mode only, or both session groups.
        if ((lines[0], lines.Length) is not (("1", 4) or ("2", 5 or 6) or ("3", 7))
            || lines[3] is not ("Normal" or "Maximized"))
        { throw new InvalidDataException("The saved workbench placement format is unknown or malformed."); }
        var expanded = lines.Length is 5 or 7 && lines[4] switch
        {
            "Expanded" => true,
            "Compact" => false,
            _ => throw new InvalidDataException("A saved window mode must be Expanded or Compact."),
        };
        return new(string.Equals(lines[1], "-", StringComparison.Ordinal) ? null : WorkbenchBounds.Parse(lines[1]),
            string.Equals(lines[2], "-", StringComparison.Ordinal) ? null : WorkbenchBounds.Parse(lines[2]),
            string.Equals(lines[3], "Maximized", StringComparison.Ordinal),
            expanded, lines.Length < 6 || ParseExpansion(lines[^2]), lines.Length < 6 || ParseExpansion(lines[^1]));
    }

    private static bool ParseExpansion(string value) => value switch
    {
        "Expanded" => true,
        "Collapsed" => false,
        _ => throw new InvalidDataException("A saved session group choice must be Expanded or Collapsed."),
    };
}
