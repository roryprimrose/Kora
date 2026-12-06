using System.Collections.Frozen;

namespace Kora.Core.Storage;

/// <summary>
/// Kora keeps records of its own settings and controls in sessions with these fixed names. Such a session, or an
/// unnamed one, is internal until it holds conversation content, so the Sessions list doesn't show it.
/// </summary>
public static class HostSessionNames
{
    private static readonly FrozenSet<string> RecordKeeping = new[]
    {
        "Audio control", "Audit retention", "Call control", "Computer control", "Diagnostic retention", "Instructions",
        "Kora version", "Maintenance", "Permission grants", "Session routing", "Shared skills", "Skill control",
        "Startup at sign-in",
    }.ToFrozenSet(StringComparer.Ordinal);

    public static bool IsInternalUnlessItHasContent(SessionMetadata? metadata) =>
        metadata is null || RecordKeeping.Contains(metadata.Name.Value);
}
