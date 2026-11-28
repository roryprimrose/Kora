using System.Collections.Immutable;
using Kora.Core.Dependencies;
using Kora.Core.Screen;

namespace Kora.Windows.Dependencies;

/// <summary>Physical-request allowance for exact host screenshots; never part of the text byte budgets.</summary>
internal static class ModelToolImages
{
    internal const int MaximumImagesPerRequest = ScreenImageBounds.MaximumImagesPerCapture;
    internal const string ModelVisionUnavailable = "model-vision-unavailable";
    internal const string ModelImageLimitExceeded = "model-image-limit-exceeded";

    internal static ImmutableArray<CapturedScreenImage> Collect(IEnumerable<ModelToolMessage> messages) =>
        [.. messages.OfType<ModelToolResultMessage>().SelectMany(message => message.Images)];

    internal static bool Admitted(IReadOnlyCollection<CapturedScreenImage> images) =>
        images.Count <= MaximumImagesPerRequest;

    internal static int Base64Length(int bytes) => checked((bytes + 2) / 3 * 4);

    /// <summary>Exact base64 bytes plus bounded provider framing for each admitted image.</summary>
    internal static int Allowance(IEnumerable<CapturedScreenImage> images) =>
        images.Sum(image => checked(Base64Length(image.Png.Length) + CopilotTransmission.ImageFramingBytes));

    internal static string Base64(CapturedScreenImage image) => Convert.ToBase64String(image.Png.AsSpan());
}
