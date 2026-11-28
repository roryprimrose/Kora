using System.Collections.Immutable;
using System.Security.Cryptography;

namespace Kora.Core.Screen;

/// <summary>One immutable encoded PNG with its host-computed digest.</summary>
public sealed class CapturedScreenImage
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    public const int MaximumLabelLength = 160;

    public CapturedScreenImage(string label, int width, int height, ImmutableArray<byte> png)
    {
        if (string.IsNullOrWhiteSpace(label) || label.Length > MaximumLabelLength || label.Any(char.IsControl))
        { throw new InvalidDataException("A screenshot requires a bounded printable label."); }
        if (width is < 1 or > ScreenImageBounds.MaximumLongEdge || height is < 1 or > ScreenImageBounds.MaximumLongEdge)
        { throw new InvalidDataException("Screenshot dimensions exceed the host bound."); }
        if (png.IsDefaultOrEmpty || png.Length > ScreenImageBounds.MaximumPngBytes || !png.AsSpan().StartsWith(PngSignature))
        { throw new InvalidDataException("A screenshot must be a bounded PNG."); }
        Label = label;
        Width = width;
        Height = height;
        Png = png;
        Digest = Convert.ToHexStringLower(SHA256.HashData(png.AsSpan()));
    }

    public string Label { get; }
    public int Width { get; }
    public int Height { get; }
    public ImmutableArray<byte> Png { get; }
    public string Digest { get; }
}
