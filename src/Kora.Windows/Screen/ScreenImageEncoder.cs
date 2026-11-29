using System.Runtime.InteropServices;

using Kora.Core.Screen;

using SkiaSharp;

namespace Kora.Windows.Screen;

/// <summary>Downscales to <see cref="ScreenImageBounds"/> and encodes PNG, shrinking until the byte bound holds.</summary>
internal static class ScreenImageEncoder
{
    public const int MaximumAttempts = 6;
    private const double RetryScale = 0.8;

    public static EncodedScreenImage Encode(SKBitmap source, string label, CancellationToken cancellationToken)
    {
        var longEdge = Math.Max(source.Width, source.Height);
        var scale = Math.Min(1d, (double)ScreenImageBounds.MaximumLongEdge / longEdge);
        for (var attempt = 1; attempt <= MaximumAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var width = Math.Clamp((int)Math.Floor(source.Width * scale), 1, ScreenImageBounds.MaximumLongEdge);
            var height = Math.Clamp((int)Math.Floor(source.Height * scale), 1, ScreenImageBounds.MaximumLongEdge);
            var png = EncodeAt(source, width, height);
            if (png.Length <= ScreenImageBounds.MaximumPngBytes)
            {
                return new(new CapturedScreenImage(label, width, height, ImmutableCollectionsMarshal.AsImmutableArray(png)), attempt);
            }
            scale *= RetryScale;
        }
        throw new InvalidOperationException("The screenshot could not be encoded within the PNG size bound.");
    }

    private static byte[] EncodeAt(SKBitmap source, int width, int height)
    {
        if (width == source.Width && height == source.Height)
        {
            return EncodePng(source);
        }
        using var resized = source.Resize(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque),
            new SKSamplingOptions(SKCubicResampler.Mitchell))
            ?? throw new InvalidOperationException("The screenshot could not be resized.");
        return EncodePng(resized);
    }

    private static byte[] EncodePng(SKBitmap bitmap)
    {
        using var image = SKImage.FromBitmap(bitmap)
            ?? throw new InvalidOperationException("The screenshot could not be prepared for encoding.");
        using var data = image.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new InvalidOperationException("The screenshot could not be encoded as PNG.");
        return data.ToArray();
    }

    public sealed record EncodedScreenImage(CapturedScreenImage Image, int Attempts);
}
