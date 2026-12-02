namespace Kora.Core.Configuration;

public sealed record ResponseWindowSettings(
    bool AlwaysShow,
    ResponseWindowTopmostMode TopmostMode,
    ResponseWindowPosition? Position)
{
    public ResponseWindowSettings(bool AlwaysShow, bool Topmost, ResponseWindowPosition? Position)
        : this(AlwaysShow, Topmost ? ResponseWindowTopmostMode.Always : ResponseWindowTopmostMode.Never, Position)
    {
    }

    public bool Topmost => TopmostMode != ResponseWindowTopmostMode.Never;

    public bool IsTopmost(bool expanded) => TopmostMode switch
    {
        ResponseWindowTopmostMode.Never => false,
        ResponseWindowTopmostMode.CompactOnly => !expanded,
        ResponseWindowTopmostMode.ExpandedOnly => expanded,
        ResponseWindowTopmostMode.Always => true,
        _ => throw new InvalidOperationException("The response window topmost mode is invalid."),
    };

    public static void ValidateTopmostMode(ResponseWindowTopmostMode mode)
    {
        if (mode is not (ResponseWindowTopmostMode.Never or ResponseWindowTopmostMode.CompactOnly
            or ResponseWindowTopmostMode.ExpandedOnly or ResponseWindowTopmostMode.Always))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }
    }

    public static ResponseWindowTopmostMode ParseTopmostMode(string value) => value.Trim() switch
    {
        "Never" => ResponseWindowTopmostMode.Never,
        "CompactOnly" => ResponseWindowTopmostMode.CompactOnly,
        "ExpandedOnly" => ResponseWindowTopmostMode.ExpandedOnly,
        "Always" => ResponseWindowTopmostMode.Always,
        var legacy when bool.TryParse(legacy, out var enabled) =>
            enabled ? ResponseWindowTopmostMode.Always : ResponseWindowTopmostMode.Never,
        _ => throw new InvalidDataException("The saved response window topmost mode is invalid."),
    };

    public const int DefaultTimeoutSeconds = 5;
    public const int MinimumTimeoutSeconds = VisibilityTimeoutSettings.MinimumSeconds;
    public const int MaximumTimeoutSeconds = VisibilityTimeoutSettings.MaximumSeconds;

    public static ResponseWindowSettings Default { get; } = new(
        AlwaysShow: false,
        TopmostMode: ResponseWindowTopmostMode.CompactOnly,
        Position: null);

    public static void ValidateTimeoutSeconds(int seconds) =>
        VisibilityTimeoutSettings.ValidateSeconds(seconds);
}
