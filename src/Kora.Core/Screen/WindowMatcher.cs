namespace Kora.Core.Screen;

/// <summary>Best-effort application/title match. Higher score wins; ties prefer the topmost window.</summary>
public static class WindowMatcher
{
    public static CapturableWindow? Find(IReadOnlyList<CapturableWindow> windows, string query, bool includeKoraWindows)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        var needle = Normalize(query);
        // A query such as ".exe" normalizes to nothing and would otherwise be contained in every title.
        if (needle.Length == 0) { return null; }
        var tokens = needle.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return windows
            .Where(window => includeKoraWindows || !window.IsKora)
            .Select(window => (Window: window, Score: Score(window, needle, tokens)))
            .Where(item => item.Score > 0)
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Window.ZOrder)
            .Select(item => item.Window)
            .FirstOrDefault();
    }

    internal static int Score(CapturableWindow window, string needle, string[] tokens)
    {
        var application = Normalize(window.ApplicationName);
        var process = Normalize(window.ProcessName);
        var title = Normalize(window.Title);
        if (string.Equals(application, needle, StringComparison.Ordinal) || string.Equals(process, needle, StringComparison.Ordinal))
        { return 100; }
        if (string.Equals(title, needle, StringComparison.Ordinal)) { return 90; }
        if (title.Contains(needle, StringComparison.Ordinal)) { return 70; }
        if (application.Contains(needle, StringComparison.Ordinal) || process.Contains(needle, StringComparison.Ordinal))
        { return 60; }
        var haystack = string.Join(' ', title, application, process);
        return tokens.All(token => haystack.Contains(token, StringComparison.Ordinal)) ? 50 : 0;
    }

    private static string Normalize(string value)
    {
        var text = value.Trim().ToLowerInvariant();
        if (text.EndsWith(".exe", StringComparison.Ordinal)) { text = text[..^4]; }
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
