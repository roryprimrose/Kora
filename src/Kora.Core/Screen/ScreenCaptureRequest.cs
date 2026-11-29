using System.Text.Json;

namespace Kora.Core.Screen;

/// <summary>The complete validated model input for <c>context.capture_screen</c>.</summary>
public sealed record ScreenCaptureRequest(ScreenCaptureScope Scope, MonitorSelector? Monitor, string? Window,
    bool IncludeKoraWindows)
{
    public const int MaximumWindowQueryLength = 128;
    private static readonly string[] Fields = ["target", "monitor", "window", "includeKoraWindows"];

    public static ScreenCaptureRequest AllMonitors { get; } = new(ScreenCaptureScope.AllMonitors, null, null, false);

    /// <summary>Returns null for any unknown field, wrong type, missing selector or conflicting selector.</summary>
    public static ScreenCaptureRequest? Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) { return null; }
        string? target = null, monitor = null, window = null;
        var include = false;
        foreach (var field in root.EnumerateObject())
        {
            if (!Fields.Contains(field.Name, StringComparer.Ordinal)) { return null; }
            if (string.Equals(field.Name, "includeKoraWindows", StringComparison.Ordinal))
            {
                if (field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) { return null; }
                include = field.Value.GetBoolean();
                continue;
            }
            if (field.Value.ValueKind != JsonValueKind.String) { return null; }
            var text = field.Value.GetString()!;
            if (string.Equals(field.Name, "target", StringComparison.Ordinal)) { target = text; }
            else if (string.Equals(field.Name, "monitor", StringComparison.Ordinal)) { monitor = text; }
            else { window = text; }
        }
        var scope = target switch
        {
            null => window is not null ? ScreenCaptureScope.Window
                : monitor is not null ? ScreenCaptureScope.Monitor : ScreenCaptureScope.AllMonitors,
            "all" => ScreenCaptureScope.AllMonitors,
            "monitor" => ScreenCaptureScope.Monitor,
            "window" => ScreenCaptureScope.Window,
            _ => (ScreenCaptureScope?)null,
        };
        if (scope is null) { return null; }
        if (scope == ScreenCaptureScope.AllMonitors)
        { return monitor is null && window is null ? new(scope.Value, null, null, include) : null; }
        if (scope == ScreenCaptureScope.Monitor)
        {
            return window is null && MonitorSelector.Parse(monitor) is { } selector
                ? new(scope.Value, selector, null, include) : null;
        }
        if (monitor is not null || string.IsNullOrWhiteSpace(window) || window.Length > MaximumWindowQueryLength
            || window.Any(char.IsControl))
        { return null; }
        return new(scope.Value, null, window.Trim(), include);
    }
}
