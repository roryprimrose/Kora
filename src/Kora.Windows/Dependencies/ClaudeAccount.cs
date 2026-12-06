using Kora.Core.Providers;

namespace Kora.Windows.Dependencies;

internal sealed class ClaudeAccount : IDisposable
{
    private readonly CancellationTokenSource revocation = new();
    internal ClaudeAccount(string credential, ClaudeApiProfile api, ProviderCapabilityCatalogue catalogue,
        IReadOnlyDictionary<ProviderChoiceId, int> outputLimits, IReadOnlyDictionary<ProviderChoiceId, int> inputLimits,
        IReadOnlySet<ProviderChoiceId>? visionModels = null)
    {
        Credential = credential; Api = api; this.catalogue = catalogue; OutputLimits = outputLimits;
        InputLimits = inputLimits;
        VisionModels = visionModels ?? new HashSet<ProviderChoiceId>();
        Revocation = revocation.Token;
    }
    internal string Credential { get; }
    internal ClaudeApiProfile Api { get; }
    private ProviderCapabilityCatalogue catalogue;
    /// <summary>The account's current catalogue snapshot; only the owning broker renews its validity in place.</summary>
    internal ProviderCapabilityCatalogue Catalogue => Volatile.Read(ref catalogue);
    internal void Renew(DateTimeOffset validUntil)
    {
        var current = Catalogue;
        Volatile.Write(ref catalogue, new(current.Service, current.Status, current.Account, current.Revision,
            current.ObservedAt, validUntil, current.Models));
    }
    internal IReadOnlyDictionary<ProviderChoiceId, int> OutputLimits { get; }

    /// <summary>Each model's advertised input context window from the model list.</summary>
    internal IReadOnlyDictionary<ProviderChoiceId, int> InputLimits { get; }

    /// <summary>Models whose native catalogue entry reports supported image input.</summary>
    internal IReadOnlySet<ProviderChoiceId> VisionModels { get; }
    internal CancellationToken Revocation { get; }
    public void Dispose()
    {
        try { revocation.Cancel(); }
        finally { revocation.Dispose(); }
    }
}
