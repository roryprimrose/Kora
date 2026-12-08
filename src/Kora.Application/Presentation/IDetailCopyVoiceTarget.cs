using Kora.Core.Context;

namespace Kora.Application.Presentation;

/// <summary>A host-bound Details surface, not a model-selected or retained-content authority.</summary>
public interface IDetailCopyVoiceTarget
{
    /// <summary>Gets whether this surface is currently visible and focused.</summary>
    bool IsCurrent { get; }

    /// <summary>Captures content-free metadata and a one-revision copy operation.</summary>
    DetailCopyVoiceReview? Capture(DetailCopyVoiceCommand.Operation operation);
    public sealed record DetailCopyMetadata(int Characters, bool IncludesSanitizedFormatting);

    public sealed record DetailCopyVoiceReview(DetailCopyVoiceCommand.Operation Operation, DetailCopyMetadata Metadata,
        Func<bool> IsCurrent, Func<Func<bool>, Task<DetailCopyResult>> Copy);

    /// <summary>The native clipboard boundary's observed result.</summary>
    public enum DetailCopyOutcome { Copied, Refused, Failed }

    /// <summary>The fixed, content-free reason for refusing a clipboard transfer.</summary>
    public enum DetailCopyRefusal { Unavailable, CurrentResponse, Stale, Representation, DisclosureOrAccess, ReviewChanged }

    public sealed record DetailCopyResult(DetailCopyOutcome Outcome, DetailCopyRefusal? Refusal = null);
}
