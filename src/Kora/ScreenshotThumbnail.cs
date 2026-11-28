using Avalonia.Media.Imaging;

using Kora.Core.Storage;

namespace Kora;

/// <summary>A decoded thumbnail for one retained screenshot; the summary identifies the exact capture to open.</summary>
internal sealed class ScreenshotThumbnail(RetainedScreenshotSummary summary, Bitmap image)
{
    public RetainedScreenshotSummary Summary { get; } = summary;
    public Bitmap Image { get; } = image;
    public string Label => Summary.Label;
    public string ToolTip => Summary.Label + " - open in Details";
}
