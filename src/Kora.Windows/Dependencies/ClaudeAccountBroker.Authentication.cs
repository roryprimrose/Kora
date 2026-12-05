using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Anthropic.Models.Models;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Windows.Credentials;

namespace Kora.Windows.Dependencies;

public sealed partial class ClaudeAccountBroker
{
    private enum Kind
    {
        /// <summary>Original native entry of a new key; saved only after complete verification.</summary>
        SignIn,
        /// <summary>Explicit catalogue refresh with the current or saved key.</summary>
        Refresh,
        /// <summary>Automatic host use of the saved key when a current catalogue is needed.</summary>
        StoredUse,
    }

    private async Task AuthenticateAsync(string credential, Kind kind, Func<bool> eligible, CancellationToken token,
        ClaudeAccount? refresh = null)
    {
        var issuer = HostActivity.RequireCurrent();
        var origin = issuer.Request.Origin;
        if (kind switch
            {
                Kind.SignIn => origin != RequestOrigin.LocalUi || issuer.Request.InvocationId is not null,
                Kind.Refresh => origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || issuer.Request.InvocationId is not null,
                _ => issuer.Activity!.IsStopped || issuer.Outcome != HostOperationOutcome.Unknown,
            } || !eligible())
        { throw new InvalidOperationException("Claude sign-in requires private original native input; refresh and use require a live host operation."); }
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2), time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        token = linked.Token;
        await operation.WaitAsync(token).ConfigureAwait(false);
        using var activity = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Runtime);
        var requested = Audit(kind switch
            {
                Kind.SignIn => "model.claude.sign-in",
                Kind.Refresh => "model.claude.catalogue-refresh",
                _ => "model.claude.credential-use",
            }, kind == Kind.StoredUse ? SecurityAuditInitiator.System
                : origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser, issuer);
        var outcome = SecurityAuditOutcome.Denied;
        var audited = false;
        ClaudeSdkModelsHandler? handler = null;
        try
        {
            lock (gate)
            {
                // A concurrent automatic use already published a current account; nothing to do or audit.
                if (kind == Kind.StoredUse && account is { } existing && Current(existing))
                {
                    activity.Complete(HostOperationOutcome.Completed);
                    return;
                }
            }
            audit.Write(requested);
            audited = true;
            long admittedEpoch;
            ClaudeAccount? previous;
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                if (refresh is not null && !ReferenceEquals(account, refresh))
                { throw new InvalidOperationException("The Claude account changed before refresh."); }
                previous = account; account = null; admittedEpoch = ++epoch;
            }
            previous?.Dispose();
            ArgumentException.ThrowIfNullOrWhiteSpace(credential);
            credential = credential.Trim();
            if (credential.Length > 1024 || credential.Any(character => character is < '!' or > '~'))
            { throw new InvalidDataException("Invalid bounded native credential."); }
            var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(credential)));
            var accountId = ProviderStableIdentity.Account(ProviderService.Claude, digest);
            bool Live() => !disposed && eligible() && !issuer.Activity!.IsStopped
                && issuer.Outcome == HostOperationOutcome.Unknown && Interlocked.Read(ref epoch) == admittedEpoch;
            using var http = create();
            ValueTask<bool> StillLive(CancellationToken ct) => ValueTask.FromResult(Live() && !ct.IsCancellationRequested);
            handler = new ClaudeSdkModelsHandler(http, credential, api, StillLive);
            using var sdkHttp = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            // Validate consumed legacy fields below, not newer SDK metadata outside the approved profile.
            using var sdk = ClaudeSdkClient.Create(sdkHttp, credential, validateResponse: false);
            var entries = await ReadCatalogueAsync(sdk, handler, Live, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (entries.Count == 0 || !Live()) { throw new InvalidDataException("No complete current Claude snapshot."); }
            // The snapshot revision keeps its established formula so schema-1 choices are not reinterpreted; saved
            // choices bind each model's request semantics instead, excluding its display label.
            var revision = ProviderStableIdentity.Revision(accountId, JsonSerializer.Serialize(entries.Select(entry => new
            {
                entry.Id, entry.Label, Reasoning = entry.Reasoning.Select(option => option.Id.Value), entry.InputCeiling,
                entry.OutputLimit, entry.Vision,
            })));
            var models = entries.Select(entry =>
            {
                var id = new ProviderChoiceId(entry.Id);
                var ceiling = entry.InputCeiling.ToString(CultureInfo.InvariantCulture);
                ProviderProfileOption[] context = [new(new(ceiling), "Exact input ceiling: " + ceiling + " tokens", false, entry.InputCeiling)];
                var binding = ProviderModelBinding.Compute(ProviderService.Claude, accountId, id, entry.Reasoning, context,
                    ["output-limit=" + entry.OutputLimit.ToString(CultureInfo.InvariantCulture), "vision=" + (entry.Vision ? "image" : "none")]);
                return new ProviderCatalogueModel(id, entry.Label,
                    new(ModelProviderIdentity.Claude, ProviderStableIdentity.Model(binding), revision), entry.Reasoning, context, binding);
            }).ToArray();
            var now = time.GetUtcNow();
            var catalogue = new ProviderCapabilityCatalogue(ProviderService.Claude, ProviderCatalogueStatus.Current,
                accountId, revision, now, now.Add(CatalogueLifetime), models);
            var published = new ClaudeAccount(credential, api, catalogue,
                entries.ToDictionary(entry => new ProviderChoiceId(entry.Id), entry => entry.OutputLimit),
                entries.Where(entry => entry.Vision).Select(entry => new ProviderChoiceId(entry.Id)).ToHashSet());
            lock (gate)
            {
                if (!Live()) { published.Dispose(); throw new InvalidOperationException("Claude sign-in changed before publication."); }
                if (kind == Kind.SignIn) { credentials.Write(ProviderCredentialSlot.Claude, new(credential)); }
                account = published;
                rejection = null;
                Interlocked.Exchange(ref retryAfterTicks, 0);
            }
            outcome = SecurityAuditOutcome.Succeeded;
            try { audit.Write(requested.WithOutcome(outcome)); }
            catch { Revoke(); throw; }
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception)
        {
            Revoke();
            SetupFailed(logger, exception.GetType().Name);
            if (outcome != SecurityAuditOutcome.Succeeded)
            {
                outcome = exception is OperationCanceledException ? SecurityAuditOutcome.Cancelled
                    : handler?.CredentialRejected == true ? SecurityAuditOutcome.Denied : SecurityAuditOutcome.Unknown;
            }
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            if (kind == Kind.SignIn && handler?.CredentialRejected == true)
            { throw new ProviderSignInRejectedException("Anthropic didn't accept this API key.", exception); }
            throw;
        }
        finally
        {
            credential = string.Empty;
            try { if (audited && outcome != SecurityAuditOutcome.Succeeded) { audit.Write(requested.WithOutcome(outcome)); } }
            finally
            {
                operation.Release();
                if (handler?.CredentialRejected == true && kind != Kind.SignIn) { Reject(issuer); }
                else { Changed(); }
            }
        }
    }

    private sealed record CatalogueEntry(string Id, string Label, IReadOnlyList<ProviderProfileOption> Reasoning,
        int InputCeiling, int OutputLimit, bool Vision);

    private static async Task<List<CatalogueEntry>> ReadCatalogueAsync(Anthropic.AnthropicClient sdk, ClaudeSdkModelsHandler handler,
        Func<bool> live, CancellationToken token)
    {
        var entries = new List<CatalogueEntry>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        ModelListPage? inventory = null;
        for (var page = 0; ; page++)
        {
            token.ThrowIfCancellationRequested();
            if (page >= 64 || !live())
            { throw new InvalidOperationException("Claude sign-in authority changed or pagination exceeded its bound."); }
            inventory = inventory is null
                ? await sdk.Models.List(new ModelListParams { Limit = 64, Lifecycle = [Lifecycle.Active] }, token).ConfigureAwait(false)
                : await inventory.Next(token).ConfigureAwait(false);
            foreach (var model in inventory.Items)
            {
                if (entries.Count == 64 || model.Type.GetString() is not "model"
                    || model.Lifecycle.Value() is not ModelInfoLifecycle.Active)
                { throw new InvalidDataException("Only a complete bounded active catalogue is supported."); }
                var id = model.ID;
                if (!ids.Add(id)) { throw new InvalidDataException("Duplicate Models entry."); }
                var input = checked((int)(model.MaxInputTokens ?? throw new InvalidDataException("Missing input token limit.")));
                var output = checked((int)(model.MaxTokens ?? throw new InvalidDataException("Missing output token limit.")));
                if (input <= 0 || output <= 0) { throw new InvalidDataException("Unknown model token limits."); }
                var caps = model.Capabilities ?? throw new InvalidDataException("Missing model capabilities.");
                if (!caps.Thinking.Types.Disabled.Supported)
                { throw new InvalidDataException("The text-only profile requires native disabled thinking."); }
                var effort = caps.Effort;
                var options = new List<ProviderProfileOption>();
                if (effort.Supported)
                {
                    foreach (var level in effort.RawData)
                    {
                        if (level.Key is "supported") { continue; }
                        if (level.Key is not ("low" or "medium" or "high" or "xhigh" or "max"))
                        { throw new InvalidDataException("Unknown native effort level."); }
                        if (level.Value.ValueKind != JsonValueKind.Null && level.Value.GetProperty("supported").GetBoolean())
                        { options.Add(new(new(level.Key), "Thinking disabled; effort " + level.Key, false)); }
                    }
                    if (options.Count == 0) { throw new InvalidDataException("Incomplete effort capability."); }
                }
                else { options.Add(new(new("disabled"), "Thinking disabled; default effort", true)); }
                // Absent or malformed image-input observations leave the model text-only.
                var vision = caps.RawData.TryGetValue("image_input", out var image) && image.ValueKind == JsonValueKind.Object
                    && image.TryGetProperty("supported", out var supported) && supported.ValueKind == JsonValueKind.True;
                entries.Add(new(id, model.RawData["display_name"].ValueKind == JsonValueKind.Null ? id : model.DisplayName,
                    options, Math.Min(input, 8192), Math.Min(output, 4096), vision));
            }
            if (!handler.HasMore) { return entries; }
        }
    }
}
