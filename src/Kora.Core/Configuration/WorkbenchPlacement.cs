namespace Kora.Core.Configuration;

public sealed record WorkbenchPlacement(WorkbenchBounds? Compact, WorkbenchBounds? Expanded, bool ExpandedMaximized,
    bool ActiveSessionsExpanded = true, bool DoneSessionsExpanded = true)
{
    public string Serialize() => string.Join("\n", "2", Compact?.Serialize() ?? "-", Expanded?.Serialize() ?? "-",
        ExpandedMaximized ? "Maximized" : "Normal",
        ActiveSessionsExpanded ? "Expanded" : "Collapsed", DoneSessionsExpanded ? "Expanded" : "Collapsed");

    public static WorkbenchPlacement Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var lines = value.Split('\n');
        var legacy = lines.Length == 4 && string.Equals(lines[0], "1", StringComparison.Ordinal);
        if (!(legacy || lines.Length == 6 && string.Equals(lines[0], "2", StringComparison.Ordinal))
            || lines[3] is not ("Normal" or "Maximized"))
        { throw new InvalidDataException("The saved workbench placement format is unknown or malformed."); }
        return new(string.Equals(lines[1], "-", StringComparison.Ordinal) ? null : WorkbenchBounds.Parse(lines[1]),
            string.Equals(lines[2], "-", StringComparison.Ordinal) ? null : WorkbenchBounds.Parse(lines[2]),
            string.Equals(lines[3], "Maximized", StringComparison.Ordinal),
            legacy || ParseExpansion(lines[4]), legacy || ParseExpansion(lines[5]));
    }

    private static bool ParseExpansion(string value) => value switch
    {
        "Expanded" => true,
        "Collapsed" => false,
        _ => throw new InvalidDataException("A saved session group choice must be Expanded or Collapsed."),
    };
}
