using Kora.Core.Artifacts;

namespace Kora.Core.Commands;

public static class SurfaceVisibilityCommand
{
    private static readonly Dictionary<string, SurfaceVisibility> Routes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["show presence"] = SurfaceVisibility.ShowPresence,
        ["show the presence"] = SurfaceVisibility.ShowPresence,
        ["hide presence"] = SurfaceVisibility.HidePresence,
        ["hide the presence"] = SurfaceVisibility.HidePresence,
        ["show window"] = SurfaceVisibility.ShowWindow,
        ["show the window"] = SurfaceVisibility.ShowWindow,
        ["show response window"] = SurfaceVisibility.ShowWindow,
        ["show the response window"] = SurfaceVisibility.ShowWindow,
        ["hide window"] = SurfaceVisibility.HideWindow,
        ["hide the window"] = SurfaceVisibility.HideWindow,
        ["hide response window"] = SurfaceVisibility.HideWindow,
        ["hide the response window"] = SurfaceVisibility.HideWindow,
    };

    public static IReadOnlyList<string> FixedPhrases { get; } = Array.AsReadOnly(Routes.Keys.ToArray());

    public static SurfaceVisibility? Parse(string input, string assistantName)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Any(char.IsControl)) { return null; }
        var text = input.Trim();
        if (!Routes.ContainsKey(text)) { text = ArtifactCommandRouter.RemoveActivationPrefix(text, assistantName); }
        return Routes.TryGetValue(text, out var action) ? action : null;
    }
}
