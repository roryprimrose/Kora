namespace Kora.Core.Configuration;

public sealed record WorkbenchPlacement(WorkbenchBounds? Compact, WorkbenchBounds? Expanded, bool ExpandedMaximized,
    bool IsExpanded = false)
{
    public string Serialize() => string.Join("\n", "2", Compact?.Serialize() ?? "-", Expanded?.Serialize() ?? "-",
        ExpandedMaximized ? "Maximized" : "Normal", IsExpanded ? "Expanded" : "Compact");

    public static WorkbenchPlacement Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var lines = value.Split('\n');
        var legacy = lines.Length == 4 && string.Equals(lines[0], "1", StringComparison.Ordinal);
        var current = lines.Length == 5 && string.Equals(lines[0], "2", StringComparison.Ordinal)
            && lines[4] is "Compact" or "Expanded";
        if ((!legacy && !current) || lines[3] is not ("Normal" or "Maximized"))
        { throw new InvalidDataException("The saved workbench placement format is unknown or malformed."); }
        return new(string.Equals(lines[1], "-", StringComparison.Ordinal) ? null : WorkbenchBounds.Parse(lines[1]),
            string.Equals(lines[2], "-", StringComparison.Ordinal) ? null : WorkbenchBounds.Parse(lines[2]),
            string.Equals(lines[3], "Maximized", StringComparison.Ordinal),
            !legacy && string.Equals(lines[4], "Expanded", StringComparison.Ordinal));
    }
}
