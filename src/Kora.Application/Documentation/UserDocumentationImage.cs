using System.Buffers.Binary;

namespace Kora.Application.Documentation;

// Bundled documentation pictures are authored at twice their displayed size.
public sealed class UserDocumentationImage
{
    public const int MaximumBytes = 256 * 1024;
    public const int MaximumPixelDimension = 1024;
    public const int PixelsPerDisplayUnit = 2;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static ReadOnlySpan<byte> HeaderChunk => "IHDR"u8;
    private const int HeaderLength = 13;
    private const int MinimumLength = 33;

    private readonly byte[] png;
    private readonly byte[]? lightThemePng;

    internal UserDocumentationImage(string reference, byte[] png, byte[]? lightThemePng)
    {
        Reference = reference;
        (PixelWidth, PixelHeight) = ReadDimensions(reference, png);
        if (lightThemePng is not null && ReadDimensions(reference, lightThemePng) != (PixelWidth, PixelHeight))
        {
            throw new InvalidDataException(
                $"The embedded documentation image '{reference}' has a light-theme variant with different dimensions.");
        }
        this.png = png;
        this.lightThemePng = lightThemePng;
    }

    public string Reference { get; }

    public int PixelWidth { get; }

    public int PixelHeight { get; }

    public ReadOnlyMemory<byte> Png => png;

    public ReadOnlyMemory<byte>? LightThemePng =>
        lightThemePng is null ? default(ReadOnlyMemory<byte>?) : lightThemePng.AsMemory();

    private static (int Width, int Height) ReadDimensions(string reference, byte[] png)
    {
        if (png.Length is < MinimumLength or > MaximumBytes)
        {
            throw new InvalidDataException(
                $"The embedded documentation image '{reference}' must be 33 bytes to 256 KiB.");
        }
        var bytes = png.AsSpan();
        if (!bytes[..8].SequenceEqual(PngSignature)
            || BinaryPrimitives.ReadUInt32BigEndian(bytes[8..12]) != HeaderLength
            || !bytes[12..16].SequenceEqual(HeaderChunk))
        {
            throw new InvalidDataException($"The embedded documentation image '{reference}' is not a PNG.");
        }
        var width = BinaryPrimitives.ReadUInt32BigEndian(bytes[16..20]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(bytes[20..24]);
        if (width is 0 or > MaximumPixelDimension || height is 0 or > MaximumPixelDimension)
        {
            throw new InvalidDataException(
                $"The embedded documentation image '{reference}' must be 1 to 1024 pixels in each dimension.");
        }
        return ((int)width, (int)height);
    }
}
