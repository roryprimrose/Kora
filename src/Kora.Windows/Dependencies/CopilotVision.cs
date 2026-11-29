using System.Collections.Immutable;
using Kora.Core.Screen;
using Microsoft.Copilot.Rpc;

namespace Kora.Windows.Dependencies;

/// <summary>Vision admission observed from the exact selected Copilot catalogue entry. Absent evidence means no vision.</summary>
internal sealed class CopilotVision
{
    private readonly long maximumImageBytes;

    private CopilotVision(long maximumImages, long maximumImageBytes)
    {
        MaximumImages = (int)Math.Min(maximumImages, ModelToolImages.MaximumImagesPerRequest);
        this.maximumImageBytes = maximumImageBytes;
    }

    /// <summary>Images admitted across the whole turn: the provider's per-prompt limit, capped by the host bound.</summary>
    internal int MaximumImages { get; }

    internal static CopilotVision? From(ModelCapabilities? capabilities) =>
        capabilities?.Supports?.Vision == true
        && capabilities.Limits?.Vision is { MaxPromptImages: > 0, MaxPromptImageSize: > 0 } limits
        && limits.SupportedMediaTypes?.Contains(ScreenImageBounds.MediaType, StringComparer.OrdinalIgnoreCase) == true
            ? new(limits.MaxPromptImages, limits.MaxPromptImageSize) : null;

    internal bool Admits(ImmutableArray<CapturedScreenImage> images) =>
        images.All(image => image.Png.Length <= maximumImageBytes);
}
