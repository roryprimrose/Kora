using Kora.Core.Providers;

namespace Kora.Core.Dependencies;

/// <summary>
/// The selected model's observed image-input capability for one exact host turn. Missing, stale or foreign observations
/// report <see langword="false"/>, so screen capture is refused before permission, capture or retention.
/// </summary>
public interface IModelVisionCapability
{
    ValueTask<bool> SupportsVisionAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile, CancellationToken token);
}
