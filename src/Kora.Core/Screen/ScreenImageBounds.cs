namespace Kora.Core.Screen;

/// <summary>Host limits applied before any image leaves the native seam.</summary>
public static class ScreenImageBounds
{
    /// <summary>Longest edge accepted by every admitted vision provider without server-side resampling.</summary>
    public const int MaximumLongEdge = 1568;
    public const int MaximumPngBytes = 3_500_000;
    public const int MaximumImagesPerCapture = 8;
    public const string MediaType = "image/png";
}
