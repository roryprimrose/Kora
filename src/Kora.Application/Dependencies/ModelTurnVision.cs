using System.Runtime.CompilerServices;
using Kora.Core.Dependencies;
using Kora.Core.Providers;

namespace Kora.Application.Dependencies;

/// <summary>
/// Per-turn registry of the provider-observed vision capability. The provider adapter that owns the exact host
/// provenance registers its observation for the duration of its run; an absent registration means no vision.
/// </summary>
internal static class ModelTurnVision
{
    private static readonly ConditionalWeakTable<ModelTurnProvenance, IModelVisionCapability> Registered = new();

    internal static IDisposable Register(ModelTurnProvenance provenance, IModelVisionCapability? capability)
    {
        ArgumentNullException.ThrowIfNull(provenance);
        if (capability is null) { return Registration.None; }
        Registered.AddOrUpdate(provenance, capability);
        return new Registration(provenance, capability);
    }

    internal static async ValueTask<bool> SupportsAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
        CancellationToken token) =>
        Registered.TryGetValue(provenance, out var capability)
        && await capability.SupportsVisionAsync(provenance, profile, token).ConfigureAwait(false);

    private sealed class Registration(ModelTurnProvenance? provenance, IModelVisionCapability? capability) : IDisposable
    {
        internal static readonly Registration None = new(null, null);

        public void Dispose()
        {
            if (provenance is not null && Registered.TryGetValue(provenance, out var current) && ReferenceEquals(current, capability))
            { Registered.Remove(provenance); }
        }
    }
}
