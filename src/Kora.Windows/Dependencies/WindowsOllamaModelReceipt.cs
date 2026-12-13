using System.Collections.ObjectModel;
using Kora.Core.Dependencies;
using Kora.Core.Providers;

namespace Kora.Windows.Dependencies;

/// <summary>
/// The host's record of the models installed in the running runtime. Never construct this from preferences, model
/// text or provider responses alone; the model source issues it after checking the runtime.
/// </summary>
public sealed class WindowsOllamaModelReceipt
{
    public WindowsOllamaModelReceipt(ProviderCapabilityCatalogue catalogue, WindowsOllamaRuntimeIdentity runtime,
        string runtimeVersion, IReadOnlyDictionary<string, string> digests, CancellationToken revoked)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentException.ThrowIfNullOrWhiteSpace(runtimeVersion);
        ArgumentNullException.ThrowIfNull(digests);
        ProviderProfileRules.ValidateCatalogue(catalogue);
        if (catalogue.Service != ProviderService.Local || catalogue.Status != ProviderCatalogueStatus.Current
            || catalogue.Models.Count == 0 || digests.Count != catalogue.Models.Count || !revoked.CanBeCanceled
            || runtime.StartedAt > catalogue.ObservedAt)
        { throw new ArgumentException("A revocable, complete local model catalogue is required.", nameof(catalogue)); }
        foreach (var model in catalogue.Models)
        {
            // The native writer implements exactly these controls; the catalogue can't advertise others.
            if (model.Selection.Provider != ModelProviderIdentity.Ollama
                || !digests.TryGetValue(model.Id.Value, out var digest) || !WindowsOllamaToolEndpointBinding.IsDigest(digest)
                || !HasDefaultProfile(model) && !HasOffProfile(model)
                || model.Context.Count != 1 || model.Context[0].Id.Value is not "bounded" || !model.Context[0].ProviderManaged)
            { throw new ArgumentException("Only installed models with implemented thinking and host-bounded context profiles are supported.", nameof(catalogue)); }
        }
        Catalogue = catalogue;
        Runtime = runtime;
        RuntimeVersion = runtimeVersion;
        Digests = new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(digests, StringComparer.Ordinal));
        Revoked = revoked;
    }

    public ProviderCapabilityCatalogue Catalogue { get; }
    public WindowsOllamaRuntimeIdentity Runtime { get; }
    public string RuntimeVersion { get; }

    /// <summary>The installed model digests by model name; each model's catalogue ID is its exact installed name.</summary>
    public IReadOnlyDictionary<string, string> Digests { get; }
    public CancellationToken Revoked { get; }

    internal static bool HasDefaultProfile(ProviderCatalogueModel model) =>
        model.Reasoning.Count == 2 && model.Reasoning[0] is { Id.Value: "default", ProviderManaged: false, ProviderDefault: true }
        && model.Reasoning[1] is { Id.Value: "off", ProviderManaged: false, ProviderDefault: false }
        && model.Context.Count == 1 && model.Context[0] is { Id.Value: "bounded", ProviderManaged: true, InputTokenLimit: null };

    private static bool HasOffProfile(ProviderCatalogueModel model) =>
        model.Reasoning.Count == 1 && model.Reasoning[0] is { Id.Value: "off", ProviderManaged: false, ProviderDefault: false };

    public bool IsCurrent(DateTimeOffset now) => !Revoked.IsCancellationRequested
        && Runtime.StartedAt <= now && Catalogue.IsCurrent(now);
}
