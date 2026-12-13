using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Windows.Credentials;
using Microsoft.Extensions.Logging;
using System.Runtime.CompilerServices;

namespace Kora.Windows.Dependencies;

/// <summary>
/// Owns the persisted Claude API-key sign-in and one complete account-bound Models snapshot. The key lives only in
/// <see cref="IProviderCredentialStore"/>; sign-in, automatic use, refresh, rejection and sign-out are audited.
/// </summary>
public sealed partial class ClaudeAccountBroker : IAsyncDisposable
{
    /// <summary>A catalogue snapshot is re-authenticated automatically after this lifetime.</summary>
    internal static readonly TimeSpan CatalogueLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(1);
    private readonly IProviderCredentialStore credentials;
    private readonly TimeProvider time;
    private readonly ISecurityAuditLog audit;
    private readonly ILogger<ClaudeAccountBroker> logger;
    private readonly Func<HttpClient> create;
    private readonly ClaudeApiProfile api;
    private readonly SemaphoreSlim operation = new(1, 1);
    private readonly Lock gate = new();
    private ClaudeAccount? account;
    private string? rejection;
    private long retryAfterTicks;
    private long epoch;
    private bool disposed;
    private readonly ConditionalWeakTable<ProviderProfileTuple, ModelAdmission> admittedProfiles = new();
    private sealed record ModelAdmission(ClaudeAccount Account, ProviderModelBinding Binding);

    public ClaudeAccountBroker(IProviderCredentialStore credentials, TimeProvider time,
        ISecurityAuditLog audit, ILogger<ClaudeAccountBroker> logger)
        : this(credentials, time, audit, logger, CreateHttpClient) { }

    internal ClaudeAccountBroker(IProviderCredentialStore credentials, TimeProvider time,
        ISecurityAuditLog audit, ILogger<ClaudeAccountBroker> logger, Func<HttpClient> create, ClaudeApiProfile? api = null)
    {
        this.credentials = credentials; this.time = time; this.audit = audit; this.logger = logger; this.create = create;
        this.api = api ?? ClaudeApiProfile.Default;
    }

    internal static HttpClient CreateHttpClient() => new(new SocketsHttpHandler
    { AllowAutoRedirect = false, UseCookies = false, UseProxy = false, ActivityHeadersPropagator = null })
    { Timeout = Timeout.InfiniteTimeSpan };

    public bool IsQuiescent => operation.CurrentCount != 0;

    /// <summary>Raised after sign-in, sign-out, rejection or automatic-use outcomes change <see cref="ReadStatus"/>.</summary>
    public event EventHandler? StatusChanged;

    public ProviderCapabilityCatalogue? ReadCurrent()
    {
        lock (gate)
        {
            var now = time.GetUtcNow();
            return !disposed && account is { } current && current.LeaseExpiresAt > now
                && current.Catalogue.IsCurrent(now) ? current.Catalogue : null;
        }
    }

    internal async Task RefreshCatalogueFromOwnedHostAsync(Func<bool> admitted, CancellationToken token)
    {
        var issuer = HostActivity.RequireCurrent();
        if (issuer.Request.Origin != RequestOrigin.HostSystem || issuer.Request.InvocationId is not null
            || issuer.Activity!.IsStopped || issuer.Outcome != HostOperationOutcome.Unknown || !admitted())
        { throw new InvalidOperationException("Catalogue metadata refresh requires the current private owning host."); }
        ClaudeAccount? current;
        lock (gate) { current = account; }
        if (current is not null && Current(current))
        { await AuthenticateAsync(current.Credential, Kind.CatalogueRefresh, admitted, token, current).ConfigureAwait(false); }
        else if (credentials.Read(ProviderCredentialSlot.Claude) is { } saved)
        { await AuthenticateAsync(saved.Secret, Kind.CatalogueRefresh, admitted, token).ConfigureAwait(false); }
    }

    /// <summary>Reads local sign-in state without network access or credential disclosure.</summary>
    public ProviderSignInStatus ReadStatus()
    {
        lock (gate)
        {
            if (disposed) { return new(ProviderSignInState.Unavailable, "Claude sign-in has closed."); }
            if (rejection is { } reason) { return new(ProviderSignInState.SignInAgain, reason); }
            if (account is not null) { return new(ProviderSignInState.SignedIn, "Signed in with an API key."); }
        }
        try
        {
            if (credentials.Read(ProviderCredentialSlot.Claude) is null)
            { return new(ProviderSignInState.SignedOut, "Not signed in."); }
            return time.GetUtcNow().UtcTicks < Interlocked.Read(ref retryAfterTicks)
                ? new(ProviderSignInState.SignedIn, "Signed in with a saved API key. Kora couldn't reach Anthropic at its last check.")
                : new(ProviderSignInState.SignedIn, "Signed in with a saved API key.");
        }
        catch (InvalidDataException)
        { return new(ProviderSignInState.SignInAgain, "The saved Claude sign-in can't be read. Sign in again, or sign out to remove it."); }
        catch (IOException)
        { return new(ProviderSignInState.Unavailable, "Windows Credential Manager is unavailable, so Claude sign-in can't be read."); }
    }

    /// <summary>Closes the in-memory account and catalogue; the saved sign-in is unchanged.</summary>
    public void Revoke()
    {
        ClaudeAccount? previous;
        lock (gate) { epoch++; previous = account; account = null; }
        previous?.Dispose();
    }

    /// <summary>Original native sign-out: deletes the saved key, closes the live account and makes its tuples unavailable.</summary>
    public void SignOut()
    {
        var issuer = HostActivity.RequireCurrent();
        if (issuer.Request.Origin != RequestOrigin.LocalUi || issuer.Request.InvocationId is not null)
        { throw new InvalidOperationException("Claude sign-out requires original native input."); }
        var requested = Audit("model.claude.sign-out", SecurityAuditInitiator.LocalUser, issuer);
        audit.Write(requested);
        Revoke();
        try { credentials.Delete(ProviderCredentialSlot.Claude); }
        catch
        {
            audit.Write(requested.WithOutcome(SecurityAuditOutcome.Failed));
            Changed();
            throw;
        }
        lock (gate) { rejection = null; Interlocked.Exchange(ref retryAfterTicks, 0); }
        audit.Write(requested.WithOutcome(SecurityAuditOutcome.Succeeded));
        Changed();
    }

    public async Task<ProviderCapabilityCatalogue> ObserveAsync(CancellationToken token)
    {
        ClaudeAccount? saved;
        lock (gate) { saved = account; }
        if (saved is not null && Current(saved)) { return saved.Catalogue; }
        if (HostActivity.Current is { } issuer && !issuer.Activity!.IsStopped && issuer.Outcome == HostOperationOutcome.Unknown
            && time.GetUtcNow().UtcTicks >= Interlocked.Read(ref retryAfterTicks))
        {
            try
            {
                if (credentials.Read(ProviderCredentialSlot.Claude) is { } stored)
                {
                    await AuthenticateAsync(stored.Secret, Kind.StoredUse, static () => true, token).ConfigureAwait(false);
                    lock (gate) { saved = account; }
                    if (saved is not null && Current(saved)) { return saved.Catalogue; }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Interlocked.Exchange(ref retryAfterTicks, time.GetUtcNow().Add(RetryDelay).UtcTicks);
                StoredUseFailed(logger, exception.GetType().Name);
                Changed();
            }
        }
        var status = ReadStatus().State switch
        {
            ProviderSignInState.SignedOut or ProviderSignInState.SignInAgain => ProviderCatalogueStatus.AuthenticationRequired,
            _ => ProviderCatalogueStatus.Unavailable,
        };
        var now = time.GetUtcNow();
        return new(ProviderService.Claude, status, null, new(1), now, now.AddMinutes(1), []);
    }

    internal async ValueTask<ClaudeAccount?> ResolveAsync(ProviderProfileTuple profile, CancellationToken token)
    {
        await ObserveAsync(token).ConfigureAwait(false);
        ClaudeAccount? saved;
        lock (gate) { saved = account; }
        if (saved is null || !Current(saved)) { return null; }
        lock (gate)
        {
            if (!ReferenceEquals(account, saved)) { return null; }
            if (admittedProfiles.TryGetValue(profile, out var prior))
            {
                return ReferenceEquals(prior.Account, saved)
                    && ProviderProfileRules.Resolve(profile with { CatalogueRevision = default, ModelBinding = prior.Binding },
                        saved.Catalogue, time.GetUtcNow()) is not null ? saved : null;
            }
            var model = ProviderProfileRules.Resolve(profile, saved.Catalogue, time.GetUtcNow());
            if (model is null) { return null; }
            admittedProfiles.Add(profile, new(saved, model.Binding
                ?? throw new InvalidDataException("An execution profile requires its exact admitted model binding.")));
            return saved;
        }
    }

    /// <summary>Synchronous lease check for an already admitted profile.</summary>
    public bool IsLeaseCurrent(ProviderProfileTuple profile)
    {
        lock (gate)
        {
            var now = time.GetUtcNow();
            if (disposed || account is not { } current || current.LeaseExpiresAt <= now || !current.Catalogue.IsCurrent(now)) { return false; }
            if (admittedProfiles.TryGetValue(profile, out var prior))
            {
                return ReferenceEquals(prior.Account, current)
                    && ProviderProfileRules.Resolve(profile with { CatalogueRevision = default, ModelBinding = prior.Binding },
                        current.Catalogue, now) is not null;
            }
            return ProviderProfileRules.Resolve(profile, current.Catalogue, now) is not null;
        }
    }

    public async Task<bool> IsProfileCurrentAsync(ProviderProfileTuple profile, CancellationToken token) =>
        await ResolveAsync(profile, token).ConfigureAwait(false) is not null;

    /// <summary>Changed or revoked authority is a denial, never a cancellation, even when revocation cancels the caller.</summary>
    internal ValueTask<bool> CurrentAsync(ClaudeAccount expected, CancellationToken token) =>
        ValueTask.FromResult(!token.IsCancellationRequested && Current(expected));

    private bool Current(ClaudeAccount expected)
    {
        lock (gate)
        {
            if (!disposed && ReferenceEquals(account, expected) && expected.LeaseExpiresAt > time.GetUtcNow()
                && expected.Catalogue.IsCurrent(time.GetUtcNow())) { return true; }
            if (!ReferenceEquals(account, expected)) { return false; }
            epoch++; account = null;
        }
        expected.Dispose();
        return false;
    }

    /// <summary>
    /// Audited in-place revalidation for one running host turn: extends the same account's catalogue lease by at
    /// most five minutes without re-authentication, catalogue revision change or new egress.
    /// </summary>
    internal ValueTask<bool> RenewAsync(ClaudeAccount expected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var issuer = HostActivity.Current;
        lock (gate)
        {
            var now = time.GetUtcNow();
            if (disposed || issuer is null || issuer.Activity!.IsStopped || !ReferenceEquals(account, expected)
                || expected.LeaseExpiresAt <= now || !expected.Catalogue.IsCurrent(now))
            { return ValueTask.FromResult(false); }
            var expires = now.AddMinutes(5);
            if (expires <= expected.LeaseExpiresAt) { return ValueTask.FromResult(false); }
            var requested = Audit("model.claude.lease-renew", SecurityAuditInitiator.System, issuer);
            audit.Write(requested);
            var previous = expected.LeaseExpiresAt;
            var previousMetadata = expected.CaptureMetadata();
            expected.Renew(expires);
            try { audit.Write(requested.WithOutcome(SecurityAuditOutcome.Succeeded)); }
            catch
            {
                // An unconfirmed renewal receipt cannot extend authority.
                expected.RestoreRenewal(previous, previousMetadata);
                throw;
            }
            return ValueTask.FromResult(true);
        }
    }

    /// <summary>Anthropic answered 401 for this live account: remove the saved key and require sign-in again.</summary>
    internal void RejectStoredCredential(ClaudeAccount expected)
    {
        lock (gate) { if (!ReferenceEquals(account, expected)) { return; } }
        Reject(HostActivity.Current);
    }

    private void Reject(HostActivity? issuer)
    {
        Revoke();
        lock (gate) { rejection = "Anthropic rejected the saved API key. Sign in again with a current key."; }
        CredentialRejected(logger);
        var requested = issuer is null ? null : Audit("model.claude.credential-rejected", SecurityAuditInitiator.System, issuer);
        try
        {
            if (requested is not null) { audit.Write(requested); }
            credentials.Delete(ProviderCredentialSlot.Claude);
            if (requested is not null) { audit.Write(requested.WithOutcome(SecurityAuditOutcome.Succeeded)); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The live account is already closed and the rejection is shown; a failed removal is reported, never success.
            StoredUseFailed(logger, exception.GetType().Name);
            if (requested is not null) { TryAudit(requested.WithOutcome(SecurityAuditOutcome.Failed)); }
        }
        finally { Changed(); }
    }

    public async Task RefreshAsync(Func<bool> eligible, CancellationToken token)
    {
        ClaudeAccount? current;
        lock (gate) { current = account; }
        if (current is not null && Current(current))
        {
            await AuthenticateAsync(current.Credential, Kind.Refresh, eligible, token, current).ConfigureAwait(false);
            return;
        }
        if (credentials.Read(ProviderCredentialSlot.Claude) is { } stored)
        {
            await AuthenticateAsync(stored.Secret, Kind.Refresh, eligible, token).ConfigureAwait(false);
            return;
        }
        token.ThrowIfCancellationRequested();
        if (!eligible()) { throw new InvalidOperationException("Claude refresh lost private host admission."); }
    }

    /// <summary>Original native sign-in: verifies the key with a complete Models read, then saves it in Credential Manager.</summary>
    public Task SignInAsync(string credential, Func<bool> eligible, CancellationToken token) =>
        AuthenticateAsync(credential, Kind.SignIn, eligible, token);

    internal static void AddHeaders(HttpRequestMessage request, string credential, ClaudeApiProfile api)
    {
        request.Headers.Add("x-api-key", credential);
        request.Headers.Add("anthropic-version", api.ApiVersion);
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.ConnectionClose = true;
    }

    internal static async Task<byte[]> ReadBoundedAsync(HttpContent content, int maximum, CancellationToken token,
        Action? quarantine = null)
    {
        if (content.Headers.ContentLength > maximum) { throw new InvalidDataException("Claude response exceeds its byte bound."); }
        var stream = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        try
        {
            using var memory = new MemoryStream();
            var buffer = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, maximum + 1 - (int)memory.Length)), token).ConfigureAwait(false)) != 0)
            {
                await memory.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                if (memory.Length > maximum) { throw new InvalidDataException("Claude response exceeds its byte bound."); }
            }
            return memory.ToArray();
        }
        finally { await ClaudeAnswerStream.DisposeOwnedAsync(stream, quarantine).ConfigureAwait(false); }
    }

    public async ValueTask DisposeAsync()
    {
        lock (gate) { disposed = true; }
        Revoke();
        await operation.WaitAsync().ConfigureAwait(false);
        operation.Release();
    }

    private static SecurityAuditEvent Audit(string action, SecurityAuditInitiator initiator, HostActivity issuer) =>
        new(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval, action, SecurityAuditOutcome.Requested, initiator,
            issuer.Request.TaskId.Value.ToString("D"));

    private void TryAudit(SecurityAuditEvent terminal)
    {
        try { audit.Write(terminal); }
        catch (Exception exception) when (exception is not OutOfMemoryException) { StoredUseFailed(logger, exception.GetType().Name); }
    }

    private void Changed() => StatusChanged?.Invoke(this, EventArgs.Empty);
}
