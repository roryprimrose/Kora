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
        CatalogueRefresh,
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
                Kind.CatalogueRefresh => origin != RequestOrigin.HostSystem || issuer.Request.InvocationId is not null
                    || issuer.Activity!.IsStopped || issuer.Outcome != HostOperationOutcome.Unknown,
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
                Kind.Refresh or Kind.CatalogueRefresh => "model.claude.catalogue-refresh",
                _ => "model.claude.credential-use",
            }, kind is Kind.StoredUse or Kind.CatalogueRefresh ? SecurityAuditInitiator.System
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
                previous = account;
                if (kind == Kind.CatalogueRefresh) { admittedEpoch = epoch; }
                else { account = null; admittedEpoch = ++epoch; }
            }
            if (kind != Kind.CatalogueRefresh) { previous?.Dispose(); }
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
            // choices bind each model's request semantics instead, excluding its display label and retirement notice.
            var revision = ProviderStableIdentity.Revision(accountId, JsonSerializer.Serialize(entries.Select(entry => new
            {
                entry.Id, entry.Label, Reasoning = entry.Reasoning.Select(option => option.Id.Value), entry.InputCeiling,
                // Revisions bind the limit as capped before reply sizes existed, so a saved profile still matches after an
                // update; each turn reads the current limit and caps it to its own reply size.
                OutputLimit = Math.Min(entry.OutputLimit, 4096), entry.Vision,
            })));
            var models = entries.Select(entry =>
            {
                var id = new ProviderChoiceId(entry.Id);
                var ceiling = entry.InputCeiling.ToString(CultureInfo.InvariantCulture);
                ProviderProfileOption[] context = [new(new(ceiling), "Exact input ceiling: " + ceiling + " tokens", false, entry.InputCeiling)];
                var binding = ProviderModelBinding.Compute(ProviderService.Claude, accountId, id, entry.Reasoning, context,
                    ["output-limit=" + entry.OutputLimit.ToString(CultureInfo.InvariantCulture), "vision=" + (entry.Vision ? "image" : "none")]);
                return new ProviderCatalogueModel(id, entry.Label,
                    new(ModelProviderIdentity.Claude, ProviderStableIdentity.Model(binding), revision), entry.Reasoning, context, binding,
                    entry.Notice) { ReleasedAt = entry.ReleasedAt, IsDeprecated = entry.IsDeprecated };
            }).ToArray();
            var now = time.GetUtcNow();
            var catalogue = new ProviderCapabilityCatalogue(ProviderService.Claude, ProviderCatalogueStatus.Current,
                accountId, revision, now, now.Add(CatalogueLifetime), models);
            var published = new ClaudeAccount(credential, api, catalogue,
                entries.ToDictionary(entry => new ProviderChoiceId(entry.Id), entry => entry.OutputLimit),
                entries.ToDictionary(entry => new ProviderChoiceId(entry.Id), entry => entry.InputLimit),
                entries.Where(entry => entry.Vision).Select(entry => new ProviderChoiceId(entry.Id)).ToHashSet());
            lock (gate)
            {
                if (!Live()) { published.Dispose(); throw new InvalidOperationException("Claude sign-in changed before publication."); }
                if (kind == Kind.SignIn) { credentials.Write(ProviderCredentialSlot.Claude, new(credential)); }
                if (kind == Kind.CatalogueRefresh && previous is not null
                    && previous.Catalogue.Account == accountId && previous.LeaseExpiresAt > now)
                { previous.UpdateMetadata(published); published.Dispose(); account = previous; }
                else
                {
                    if (kind == Kind.CatalogueRefresh) { previous?.Dispose(); }
                    account = published;
                }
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
            if (kind != Kind.CatalogueRefresh || handler?.CredentialRejected == true || outcome == SecurityAuditOutcome.Succeeded)
            { Revoke(); }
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
        int InputCeiling, int OutputLimit, bool Vision, int InputLimit, string? Notice, DateTimeOffset? ReleasedAt, bool IsDeprecated);

    private static readonly string[] ModelDateFormats = ["yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz"];

    /// <summary>
    /// Reads active models, then deprecated models with a display-only retirement notice. Retired models are never
    /// listed, and the 64-model bound applies to the combined list.
    /// </summary>
    private static async Task<List<CatalogueEntry>> ReadCatalogueAsync(Anthropic.AnthropicClient sdk, ClaudeSdkModelsHandler handler,
        Func<bool> live, CancellationToken token)
    {
        var active = new List<CatalogueEntry>();
        var deprecated = new List<CatalogueEntry>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        ModelListPage? inventory = null;
        for (var page = 0; ; page++)
        {
            token.ThrowIfCancellationRequested();
            if (page >= 64 || !live())
            { throw new InvalidOperationException("Claude sign-in authority changed or pagination exceeded its bound."); }
            inventory = inventory is null
                ? await sdk.Models.List(new ModelListParams { Limit = 64, Lifecycle = [Lifecycle.Active, Lifecycle.Deprecated] }, token)
                    .ConfigureAwait(false)
                : await inventory.Next(token).ConfigureAwait(false);
            foreach (var model in inventory.Items)
            {
                if (model.Type.GetString() is not "model")
                { throw new InvalidDataException("Only a complete bounded catalogue is supported."); }
                var id = model.ID;
                if (!ids.Add(id)) { throw new InvalidDataException("Duplicate Models entry."); }
                var lifecycle = model.RawData["lifecycle"].GetString() switch
                {
                    "active" => ModelInfoLifecycle.Active,
                    "deprecated" => ModelInfoLifecycle.Deprecated,
                    "retired" => ModelInfoLifecycle.Retired,
                    _ => throw new InvalidDataException("Unknown model lifecycle."),
                };
                // Retired models can no longer be called, so they are never listed or selectable.
                if (lifecycle == ModelInfoLifecycle.Retired) { continue; }
                if (active.Count + deprecated.Count == 64)
                { throw new InvalidDataException("Only a complete bounded catalogue is supported."); }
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
                var isDeprecated = lifecycle == ModelInfoLifecycle.Deprecated;
                var entry = new CatalogueEntry(id, model.RawData["display_name"].ValueKind == JsonValueKind.Null ? id : model.DisplayName,
                    // The advertised context window caps a conversation's input ceiling; it isn't part of the profile's identity.
                    options, Math.Min(input, 8192), Math.Min(output, ModelReplySizes.MaximumOutputUtf8Bytes), vision, input,
                    isDeprecated ? RetirementNotice(model) : null, ReleaseTime(model), isDeprecated);
                (isDeprecated ? deprecated : active).Add(entry);
            }
            if (!handler.HasMore) { return [.. active, .. deprecated]; }
        }
    }

    // Anthropic uses the epoch for an unknown release. Only an explicit instant can order the picker.
    private static DateTimeOffset? ReleaseTime(ModelInfo model) =>
        model.RawData.TryGetValue("created_at", out var value) && value.ValueKind == JsonValueKind.String
        && DateTimeOffset.TryParseExact(value.GetString(), ModelDateFormats, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var released)
        && released > DateTimeOffset.UnixEpoch ? released : null;

    // Lifecycle, not this date, is the retirement signal: an overdue date stays a notice and the clock is never read.
    // The SDK reads malformed dates as unscheduled, so the consumed raw value is parsed strictly here.
    private static string RetirementNotice(ModelInfo model)
    {
        if (!model.RawData.TryGetValue("retires_at", out var value) || value.ValueKind == JsonValueKind.Null) { return "Retiring"; }
        if (value.ValueKind != JsonValueKind.String || !DateTimeOffset.TryParseExact(value.GetString(), ModelDateFormats,
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var retires))
        { throw new InvalidDataException("Malformed model retirement date."); }
        return "Retiring " + retires.UtcDateTime.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
    }
}
