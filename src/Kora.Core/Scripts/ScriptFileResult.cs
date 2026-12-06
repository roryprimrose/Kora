namespace Kora.Core.Scripts;

/// <summary>A bridge result. Failed mutations may have effects and must not be automatically replayed.</summary>
public sealed record ScriptFileResult(bool Completed, string Message, string Content = "",
    IReadOnlyList<ScriptFileResult.Entry>? Entries = null, bool Exists = false)
{
    /// <summary>One authorized folder entry, not an executable platform object.</summary>
    public sealed record Entry(string Path, bool IsDirectory);
    public static ScriptFileResult Denied { get; } = new(false,
        "Kora did not allow this file operation. Review this script's rules in Permission grants before running it again.");
    public static ScriptFileResult Unavailable { get; } = new(false,
        "Scripts can't use files or folders yet. Kora needs a locked-down runner first.");
}
