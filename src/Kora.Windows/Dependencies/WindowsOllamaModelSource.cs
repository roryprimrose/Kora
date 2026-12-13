using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;

using Microsoft.Extensions.Logging;

namespace Kora.Windows.Dependencies;

/// <summary>
/// Issues the on-device catalogue receipt listing the models installed in the running runtime. The chosen model comes
/// from the per-service model selection; this reads only local metadata and never starts, installs or downloads anything.
/// </summary>
public sealed partial class WindowsOllamaModelSource(IWindowsOllamaRuntimeObservation observation,
    TimeProvider time, ILogger<WindowsOllamaModelSource> logger) : IWindowsOllamaModelSource, IDisposable
{
    internal static readonly TimeSpan ReceiptLifetime = TimeSpan.FromHours(1);
    // Replace a receipt before its last few minutes so a turn admitted against it has time to finish.
    internal static readonly TimeSpan RenewalMargin = TimeSpan.FromMinutes(10);
    internal const int MaximumModels = 64;
    private static readonly HostRevision Revision = new(1);
    private readonly SemaphoreSlim operation = new(1, 1);
    private volatile WindowsOllamaModelReceipt? receipt;
    private CancellationTokenSource? revocation;
    private CancellationTokenSource? lapsing;
    private volatile bool disposed;
    public event EventHandler? Changed;

    public WindowsOllamaModelReceipt? ReadCurrent()
    {
        var current = receipt;
        return !disposed && current?.IsCurrent(time.GetUtcNow()) == true ? current : null;
    }

    public Task<WindowsOllamaModelReceipt?> ReadAsync(CancellationToken cancellationToken) =>
        ReadCoreAsync(ObservationPurpose.Execution, cancellationToken);

    public Task<WindowsOllamaModelReceipt?> ReadMetadataAsync(CancellationToken cancellationToken) =>
        ReadCoreAsync(ObservationPurpose.Metadata, cancellationToken);

    private enum ObservationPurpose { Metadata, Execution }

    private async Task<WindowsOllamaModelReceipt?> ReadCoreAsync(ObservationPurpose purpose, CancellationToken cancellationToken)
    {
        await operation.WaitAsync(cancellationToken).ConfigureAwait(false);
        var previous = receipt;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var runtime = receipt is { } current && await observation.IsCurrentAsync(current.Runtime, cancellationToken).ConfigureAwait(false)
                ? current.Runtime : await observation.FindAsync(cancellationToken).ConfigureAwait(false);
            if (runtime is null) { return Unavailable("runtime-not-running"); }
            var metadata = await observation.ReadAsync(runtime, cancellationToken).ConfigureAwait(false);
            if (metadata is null) { return Unavailable("runtime-metadata-unavailable"); }
            var installed = metadata.Models.Where(model => WindowsOllamaInstalledModel.IsValidName(model.Name))
                .OrderBy(model => model.Name, StringComparer.Ordinal).Take(MaximumModels).ToArray();
            if (installed.Length == 0) { return Unavailable("no-installed-model"); }
            cancellationToken.ThrowIfCancellationRequested();
            var now = time.GetUtcNow();
            var account = observation.ObserveAccount();
            if (receipt is { } existing && existing.IsCurrent(now) && existing.Runtime == runtime
                && existing.Catalogue.Account == account && string.Equals(existing.RuntimeVersion, metadata.Version, StringComparison.Ordinal)
                && existing.Digests.Count == installed.Length
                && installed.All(model => existing.Digests.TryGetValue(model.Name, out var digest)
                    && string.Equals(digest, model.Digest, StringComparison.OrdinalIgnoreCase)))
            {
                if (purpose == ObservationPurpose.Metadata || existing.Catalogue.ValidUntil - now > RenewalMargin) { return existing; }
                // Same runtime and models: let the old receipt lapse at its expiry instead of stopping running work.
                Retire(revoke: false);
            }
            else { Retire(revoke: true); }
            revocation = new();
            ProviderProfileOption[] reasoning = [new(new("default"), "Model default", false, ProviderDefault: true),
                new(new("off"), "Off", false)];
            ProviderProfileOption[] context = [new(new("bounded"), "Host bounded", true)];
            // A saved choice stays bound to the exact installed model bytes; a re-pulled model needs a new choice.
            var entries = installed.Select(model => new ProviderCatalogueModel(new(model.Name), model.Name,
                new(ModelProviderIdentity.Ollama, new(Guid.NewGuid()), Revision), reasoning, context,
                ProviderModelBinding.Compute(ProviderService.Local, account, new(model.Name), reasoning, context,
                    ["digest=" + model.Digest.ToUpperInvariant()]))).ToArray();
            receipt = new(new(ProviderService.Local, ProviderCatalogueStatus.Current, account, Revision, now,
                now.Add(ReceiptLifetime), entries), runtime, metadata.Version,
                installed.ToDictionary(model => model.Name, model => model.Digest, StringComparer.Ordinal), revocation.Token);
            return receipt;
        }
        finally
        {
            var changed = !ReferenceEquals(previous, receipt);
            operation.Release();
            if (changed) { Changed?.Invoke(this, EventArgs.Empty); }
        }
    }

    /// <summary>Plans only the closed legacy definition against this issuer's current exact receipt; never writes.</summary>
    public ProviderProfileTuple? UpgradeLegacyThinking(ProviderProfileTuple previous, ProviderCapabilityCatalogue catalogue)
    {
        var current = ReadCurrent();
        if (current is null || !ReferenceEquals(current.Catalogue, catalogue)
            || previous.Service != ProviderService.Local || previous.Account != catalogue.Account
            || previous.ModelBinding is null || ProviderProfileRules.IsSnapshotBound(previous)
            || previous.Reasoning.Value is not "off" || previous.Context.Value is not "bounded"
            || !current.Digests.TryGetValue(previous.Model.Value, out var digest)
            || catalogue.Models.SingleOrDefault(model => model.Id == previous.Model) is not { } model
            || !WindowsOllamaModelReceipt.HasDefaultProfile(model))
        { return null; }
        ProviderProfileOption[] reasoning = [new(new("off"), "Off", false)];
        ProviderProfileOption[] context = [new(new("bounded"), "Host bounded", true)];
        var legacy = ProviderModelBinding.Compute(ProviderService.Local, previous.Account, previous.Model, reasoning, context,
            ["digest=" + digest.ToUpperInvariant()]);
        if (previous.ModelBinding != legacy || !ReferenceEquals(current, ReadCurrent())) { return null; }
        return ProviderProfileRules.Bind(new(ProviderService.Local, previous.Account, catalogue.Revision,
            previous.Model, new("default"), previous.Context), catalogue, time.GetUtcNow());
    }

    private WindowsOllamaModelReceipt? Unavailable(string reason)
    {
        ModelUnavailable(logger, reason);
        Retire(revoke: true);
        return null;
    }

    private void Retire(bool revoke)
    {
        receipt = null;
        var current = revocation;
        revocation = null;
        // At most one earlier receipt is left to lapse; it has expired before the next renewal is due.
        var previous = lapsing;
        lapsing = revoke ? null : current;
        Cancel(previous);
        if (revoke) { Cancel(current); }
    }

    private static void Cancel(CancellationTokenSource? source)
    {
        if (source is null) { return; }
        try { source.Cancel(); }
        finally { source.Dispose(); }
    }

    public void Dispose()
    {
        operation.Wait();
        try
        {
            if (disposed) { return; }
            disposed = true;
            Retire(revoke: true);
        }
        finally { operation.Release(); }
    }
}
