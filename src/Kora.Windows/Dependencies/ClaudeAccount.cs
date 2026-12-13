using Kora.Core.Providers;

namespace Kora.Windows.Dependencies;

internal sealed class ClaudeAccount : IDisposable
{
    private readonly CancellationTokenSource revocation = new();
    internal ClaudeAccount(string credential, ClaudeApiProfile api, ProviderCapabilityCatalogue catalogue,
        IReadOnlyDictionary<ProviderChoiceId, int> outputLimits, IReadOnlyDictionary<ProviderChoiceId, int> inputLimits,
        IReadOnlySet<ProviderChoiceId>? visionModels = null)
    {
        Credential = credential; Api = api;
        metadata = new(catalogue, outputLimits, inputLimits, visionModels ?? new HashSet<ProviderChoiceId>());
        leaseExpiresAt = catalogue.ValidUntil;
        Revocation = revocation.Token;
    }
    internal string Credential { get; }
    internal ClaudeApiProfile Api { get; }
    internal sealed record MetadataSnapshot(ProviderCapabilityCatalogue Catalogue,
        IReadOnlyDictionary<ProviderChoiceId, int> OutputLimits, IReadOnlyDictionary<ProviderChoiceId, int> InputLimits,
        IReadOnlySet<ProviderChoiceId> VisionModels);
    private MetadataSnapshot metadata;
    private DateTimeOffset leaseExpiresAt;
    private readonly Lock gate = new();
    internal MetadataSnapshot CaptureMetadata() => Volatile.Read(ref metadata);
    internal DateTimeOffset LeaseExpiresAt { get { lock (gate) { return leaseExpiresAt; } } }
    /// <summary>The account's current catalogue snapshot; only the owning broker renews its validity in place.</summary>
    internal ProviderCapabilityCatalogue Catalogue => CaptureMetadata().Catalogue;
    internal void UpdateMetadata(ClaudeAccount source) => Volatile.Write(ref metadata, source.CaptureMetadata());
    internal void RestoreRenewal(DateTimeOffset expiresAt, MetadataSnapshot previous)
    {
        lock (gate) { leaseExpiresAt = expiresAt; Volatile.Write(ref metadata, previous); }
    }
    internal void Renew(DateTimeOffset validUntil)
    {
        lock (gate)
        {
            leaseExpiresAt = validUntil;
            var current = CaptureMetadata();
            var catalogue = current.Catalogue;
            Volatile.Write(ref metadata, current with { Catalogue = new(catalogue.Service, catalogue.Status, catalogue.Account,
                catalogue.Revision, catalogue.ObservedAt, validUntil > catalogue.ValidUntil ? validUntil : catalogue.ValidUntil, catalogue.Models) });
        }
    }
    internal IReadOnlyDictionary<ProviderChoiceId, int> OutputLimits => CaptureMetadata().OutputLimits;

    /// <summary>Each model's advertised input context window from the model list.</summary>
    internal IReadOnlyDictionary<ProviderChoiceId, int> InputLimits => CaptureMetadata().InputLimits;

    /// <summary>Models whose native catalogue entry reports supported image input.</summary>
    internal IReadOnlySet<ProviderChoiceId> VisionModels => CaptureMetadata().VisionModels;
    internal CancellationToken Revocation { get; }
    public void Dispose()
    {
        try { revocation.Cancel(); }
        finally { revocation.Dispose(); }
    }
}
