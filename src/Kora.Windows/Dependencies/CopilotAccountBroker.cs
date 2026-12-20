using Microsoft.Copilot;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Windows.Credentials;
using Microsoft.Extensions.Logging;
using System.Runtime.CompilerServices;

namespace Kora.Windows.Dependencies;

/// <summary>
/// Owns the persisted GitHub Copilot sign-in: GitHub App device flow, the saved token pair in
/// <see cref="IProviderCredentialStore"/>, refresh before expiry, and one authenticated model catalogue from the
/// verified installed runtime. Never uses ambient Copilot CLI or gh sign-in. Every sign-in, refresh, use, rejection
/// and sign-out is audited without credential content.
/// </summary>
public sealed partial class CopilotAccountBroker : ICopilotExecutionAccountSource, ICopilotSignedInCatalogueSource, IAsyncDisposable
{
    internal static readonly TimeSpan CatalogueLifetime = TimeSpan.FromHours(1);
    /// <summary>Refresh the access token when less than this remains; the catalogue lease never runs into this window.</summary>
    internal static readonly TimeSpan RefreshWindow = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(1);
    private readonly ICopilotDeploymentApprovalSource deployments;
    private readonly IProviderCredentialStore credentials;
    private readonly GitHubDeviceFlowClient? flow;
    private readonly TimeProvider time;
    private readonly ISecurityAuditLog audit;
    private readonly Func<CopilotClientOptions, ICopilotSdkClient> create;
    private readonly Func<TimeSpan, CancellationToken, Task> delay;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Lock stateGate = new();
    private readonly ILogger<CopilotAccountBroker> logger;
    private Dictionary<ProviderProfileTuple, CopilotExecutionAccount> accounts = [];
    private readonly ConditionalWeakTable<CopilotExecutionAccount, ProviderModelBinding> issuedAccounts = new();
    private DateTimeOffset? accountValidUntil;
    private bool catalogueRefreshing;
    private ProviderCapabilityCatalogue? catalogue;
    private CopilotDeploymentApproval? deployment;
    private DateTimeOffset? tokenExpiresAt;
    private string? signedInLogin;
    private ICopilotSdkClient? heldClient;
    private Task? heldOperation;
    private string? rejection;
    private byte[]? uncommittedRotation;
    private SavedGrant? displayedGrant;
    private readonly ConditionalWeakTable<CopilotSignInCode, SignInAttempt> signIns = new();
    private long retryAfterTicks;
    private long epoch;
    private bool disposed;
    public bool IsQuiescent => gate.CurrentCount != 0 && heldClient is null;

    public CopilotAccountBroker(ICopilotDeploymentApprovalSource deployments, IProviderCredentialStore credentials,
        GitHubAppClientId? client, TimeProvider time, ISecurityAuditLog audit, ILogger<CopilotAccountBroker> logger)
        : this(deployments, credentials, client, time, audit, options => new CopilotSdkClient(options), logger,
            GitHubDeviceFlowClient.CreateHttpClient, (wait, token) => Task.Delay(wait, time, token)) { }

    internal CopilotAccountBroker(ICopilotDeploymentApprovalSource deployments, IProviderCredentialStore credentials,
        GitHubAppClientId? client, TimeProvider time, ISecurityAuditLog audit, Func<CopilotClientOptions, ICopilotSdkClient> create,
        ILogger<CopilotAccountBroker> logger, Func<HttpClient> createHttp, Func<TimeSpan, CancellationToken, Task> delay)
    {
        this.deployments = deployments; this.credentials = credentials; this.time = time; this.audit = audit;
        this.create = create; this.logger = logger; this.delay = delay;
        flow = client is null ? null : new(client, time, createHttp);
    }

    /// <summary>Raised after sign-in, sign-out, rejection or automatic-use outcomes change <see cref="ReadStatus"/>.</summary>
    public event EventHandler? StatusChanged;

    /// <summary>Whether this build carries a GitHub App registration for device-flow sign-in.</summary>
    public bool HasRegistration => flow is not null;

    public bool RenewalRefused
    {
        get { ReadStatus(out var grant); return grant?.RenewalRefused == true; }
    }

    /// <inheritdoc />
    public ProviderCapabilityCatalogue? ReadCurrent()
    {
        lock (stateGate)
        {
            var now = time.GetUtcNow();
            return !disposed && (catalogueRefreshing || gate.CurrentCount != 0 && heldClient is null) && deployment is { } current
                && current.ExpiresAt > now && accountValidUntil > now && catalogue?.IsCurrent(now) == true ? catalogue : null;
        }
    }

    /// <summary>Reads local sign-in state without network access or credential disclosure.</summary>
    public ProviderSignInStatus ReadStatus()
    {
        lock (stateGate)
        {
            if (!disposed && displayedGrant?.RenewalRefused != true && catalogue is not null && signedInLogin is { } login)
            { return new(ProviderSignInState.SignedIn, "Signed in to GitHub as " + login + "."); }
        }
        return ReadStatus(out _);
    }

    internal ProviderSignInStatus ReadStatus(out SavedGrant? grant)
    {
        grant = null;
        try
        {
            lock (stateGate)
            {
                if (disposed) { return new(ProviderSignInState.Unavailable, "GitHub Copilot sign-in has closed."); }
                if (flow is null) { return new(ProviderSignInState.Unavailable, "This build has no GitHub sign-in registration."); }
                if (rejection is { } reason) { return new(ProviderSignInState.SignInAgain, reason); }
                var saved = credentials.Read(ProviderCredentialSlot.GitHubCopilot);
                if (saved is null)
                {
                    displayedGrant = null;
                    return new(ProviderSignInState.SignedOut, "Not signed in.");
                }
                if (displayedGrant?.Matches(saved) != true) { displayedGrant = new(saved, renewalRefused: false); }
                grant = displayedGrant;
                var who = saved.Subject is null ? "Signed in to GitHub." : "Signed in to GitHub as " + saved.Subject + ".";
                return time.GetUtcNow().UtcTicks < Interlocked.Read(ref retryAfterTicks)
                    ? new(ProviderSignInState.SignedIn, who + " Kora couldn't reach GitHub Copilot at its last check.")
                    : new(ProviderSignInState.SignedIn, who);
            }
        }
        catch (InvalidDataException)
        { return new(ProviderSignInState.SignInAgain, "The saved GitHub sign-in can't be read. Sign in again, or sign out to remove it."); }
        catch (IOException)
        { return new(ProviderSignInState.Unavailable, "Windows Credential Manager is unavailable, so GitHub sign-in can't be read."); }
    }

    public async Task<ProviderCapabilityCatalogue> ObserveAsync(CancellationToken token)
    {
        var approved = await deployments.ResolveAsync(token).ConfigureAwait(false);
        if (CurrentCatalogue(approved) is { } current) { return current; }
        if (approved is not null && HostActivity.Current is { } issuer && !issuer.Activity!.IsStopped
            && issuer.Outcome == HostOperationOutcome.Unknown && flow is not null
            && time.GetUtcNow().UtcTicks >= Interlocked.Read(ref retryAfterTicks))
        {
            try
            {
                await AuthenticateAsync(Kind.StoredUse, static () => true, token).ConfigureAwait(false);
                if (CurrentCatalogue(await deployments.ResolveAsync(token).ConfigureAwait(false)) is { } refreshed) { return refreshed; }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Interlocked.Exchange(ref retryAfterTicks, time.GetUtcNow().Add(RetryDelay).UtcTicks);
                SetupOutputDiscarded(logger, exception.GetType().Name);
                Changed();
            }
        }
        var status = approved is not null && ReadStatus().State is ProviderSignInState.SignedOut or ProviderSignInState.SignInAgain
            ? ProviderCatalogueStatus.AuthenticationRequired : ProviderCatalogueStatus.Unavailable;
        var now = time.GetUtcNow();
        return new(ProviderService.Copilot, status, null, new(1), now, now.AddMinutes(1), []);
    }

    private ProviderCapabilityCatalogue? CurrentCatalogue(CopilotDeploymentApproval? approved)
    {
        lock (stateGate)
        {
            if (!disposed && (heldClient is null || catalogueRefreshing) && approved is not null && ReferenceEquals(approved, deployment)
                && accountValidUntil > time.GetUtcNow()
                && catalogue?.IsCurrent(time.GetUtcNow()) == true) { return catalogue; }
            if (catalogue is not null && heldClient is null) { RevokeCore(); }
            return null;
        }
    }

    public async ValueTask<CopilotExecutionAccount?> ResolveAsync(ProviderProfileTuple profile, CancellationToken cancellationToken)
    {
        var current = await ObserveAsync(cancellationToken).ConfigureAwait(false);
        lock (stateGate)
        {
            if (!current.IsCurrent(time.GetUtcNow())) { return null; }
            if (accounts.TryGetValue(profile, out var account)) { return account; }
            return issuedAccounts.FirstOrDefault(item => item.Key.Profile == profile && item.Key.ExpiresAt > time.GetUtcNow()
                && current.Account == profile.Account
                && current.Models.Any(model => model.Id == profile.Model && model.Binding == item.Value
                    && model.Reasoning.Any(option => option.Id == profile.Reasoning)
                    && model.Context.Any(option => option.Id == profile.Context))).Key;
        }
    }

    /// <summary>Closes the in-memory account and catalogue; the saved sign-in is unchanged.</summary>
    public void Revoke()
    {
        lock (stateGate) { epoch++; RevokeCore(); }
    }

    /// <summary>
    /// Original native sign-out: deletes the saved token pair, closes live use and makes this account's tuples
    /// unavailable. GitHub authorizations can only be revoked by the user in GitHub settings, because revoking a token
    /// server-side needs the app's client secret.
    /// </summary>
    public void SignOut() => SignOutCore(null);

    internal Action PrepareSignOut(SavedGrant expected, Func<bool> eligible)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(eligible);
        long reviewedEpoch;
        lock (stateGate) { reviewedEpoch = epoch; }
        var consumed = false;
        return () =>
        {
            if (Interlocked.Exchange(ref consumed, true))
            { throw new InvalidOperationException("The GitHub sign-in confirmation has already been used."); }
            SignOutCore(() => eligible() && !disposed && epoch == reviewedEpoch && ReferenceEquals(expected, displayedGrant)
                && credentials.Read(ProviderCredentialSlot.GitHubCopilot) is { } current && expected.Matches(current));
        };
    }

    private void SignOutCore(Func<bool>? stillCurrent)
    {
        var issuer = HostActivity.RequireCurrent();
        if (issuer.Request.Origin != RequestOrigin.LocalUi || issuer.Request.InvocationId is not null)
        { throw new InvalidOperationException("GitHub Copilot sign-out requires original native input."); }
        var requested = Audit("model.copilot.sign-out", SecurityAuditInitiator.LocalUser, issuer);
        audit.Write(requested);
        var failure = SecurityAuditOutcome.Failed;
        try
        {
            lock (stateGate)
            {
                if (stillCurrent is not null && (issuer.Activity!.IsStopped || issuer.Outcome != HostOperationOutcome.Unknown
                    || !stillCurrent()))
                {
                    failure = SecurityAuditOutcome.Denied;
                    throw new InvalidOperationException("The reviewed GitHub sign-in or private presentation changed.");
                }
                epoch++;
                RevokeCore();
                if (!credentials.Delete(ProviderCredentialSlot.GitHubCopilot) && stillCurrent is not null)
                { throw new IOException("GitHub sign-in removal could not be confirmed."); }
                displayedGrant = null;
                rejection = null;
                signedInLogin = null;
                Interlocked.Exchange(ref retryAfterTicks, 0);
            }
        }
        catch
        {
            audit.Write(requested.WithOutcome(failure));
            Changed();
            throw;
        }
        audit.Write(requested.WithOutcome(SecurityAuditOutcome.Succeeded));
        Changed();
    }

    private void RevokeCore()
    { accounts = []; issuedAccounts.Clear(); catalogue = null; deployment = null; tokenExpiresAt = null; accountValidUntil = null; }

    /// <summary>
    /// Audited in-place revalidation for one running host turn: extends the same published accounts and catalogue by
    /// at most five minutes, never into the token refresh window, without re-authentication or new egress.
    /// </summary>
    public async ValueTask<bool> RenewAsync(CopilotExecutionAccount expected, CancellationToken token)
    {
        var issuer = HostActivity.Current;
        var approved = await deployments.ResolveAsync(token).ConfigureAwait(false);
        lock (stateGate)
        {
            var now = time.GetUtcNow();
            if (disposed || heldClient is not null && !catalogueRefreshing || issuer is null || issuer.Activity!.IsStopped
                || approved is null || !ReferenceEquals(approved, deployment) || approved.ExpiresAt <= now
                || catalogue is not { } current || !current.IsCurrent(now)
                || expected.ExpiresAt <= now
                || !issuedAccounts.TryGetValue(expected, out var binding)
                || !current.Models.Any(model => model.Id == expected.Profile.Model && model.Binding == binding))
            { return false; }
            var expires = Earliest(now.AddMinutes(5), approved.ExpiresAt, tokenExpiresAt - TimeSpan.FromMinutes(2));
            if (expires <= expected.ExpiresAt) { return false; }
            var requested = Audit("model.copilot.lease-renew", SecurityAuditInitiator.System, issuer);
            var admittedEpoch = epoch;
            audit.Write(requested);
            if (epoch != admittedEpoch || !ReferenceEquals(catalogue, current)
                || !issuedAccounts.TryGetValue(expected, out _))
            {
                audit.Write(requested.WithOutcome(SecurityAuditOutcome.Denied));
                return false;
            }
            var previous = accountValidUntil;
            var deadlines = accounts.Values.Append(expected)
                .Distinct<CopilotExecutionAccount>(ReferenceEqualityComparer.Instance)
                .Select(account => (Account: account, ExpiresAt: account.ExpiresAt)).ToArray();
            Extend(current, expires, expected);
            var extended = catalogue;
            try { audit.Write(requested.WithOutcome(SecurityAuditOutcome.Succeeded)); }
            catch
            {
                // An unconfirmed renewal receipt cannot extend authority.
                if (epoch == admittedEpoch && ReferenceEquals(catalogue, extended))
                {
                    catalogue = current;
                    accountValidUntil = previous;
                }
                foreach (var deadline in deadlines)
                {
                    if (deadline.Account.ExpiresAt == expires) { deadline.Account.Renew(deadline.ExpiresAt); }
                }
                throw;
            }
            return epoch == admittedEpoch && issuedAccounts.TryGetValue(expected, out _);
        }
    }

    private void Extend(ProviderCapabilityCatalogue current, DateTimeOffset expires, CopilotExecutionAccount expected)
    {
        catalogue = new(current.Service, current.Status, current.Account, current.Revision, current.ObservedAt,
            expires > current.ValidUntil ? expires : current.ValidUntil, current.Models);
        accountValidUntil = expires;
        foreach (var account in accounts.Values) { account.Renew(expires); }
        expected.Renew(expires);
    }

    internal async Task RefreshCatalogueFromOwnedHostAsync(Func<bool> admitted, CancellationToken token)
    {
        var issuer = HostActivity.RequireCurrent();
        if (issuer.Request.Origin != RequestOrigin.HostSystem || issuer.Request.InvocationId is not null
            || issuer.Activity!.IsStopped || issuer.Outcome != HostOperationOutcome.Unknown || !admitted())
        { throw new InvalidOperationException("Catalogue metadata refresh requires the current private owning host."); }
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2), time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        if (flow is not null)
        { await AuthenticateAsync(Kind.CatalogueRefresh, admitted, linked.Token).ConfigureAwait(false); }
    }

    /// <summary>Explicit catalogue refresh with the saved sign-in; nothing happens when nobody is signed in.</summary>
    public async Task RefreshAsync(Func<bool> eligible, CancellationToken token)
    {
        if (flow is not null)
        {
            await AuthenticateAsync(Kind.Refresh, eligible, token).ConfigureAwait(false);
            return;
        }
        token.ThrowIfCancellationRequested();
        if (!eligible()) { throw new InvalidOperationException("Copilot refresh lost private host admission."); }
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            lock (stateGate) { disposed = true; RevokeCore(); }
            if (heldClient is { } client)
            {
                await client.StopAsync().ConfigureAwait(false);
                await client.DisposeAsync().ConfigureAwait(false);
                await JoinOperationAsync().ConfigureAwait(false);
                heldClient = null;
            }
        }
        finally { gate.Release(); }
        GC.SuppressFinalize(this);
    }

    private async Task JoinOperationAsync()
    {
        if (heldOperation is not { } pending) { return; }
        try { await pending.ConfigureAwait(false); }
        catch (Exception exception) { SetupOutputDiscarded(logger, exception.GetType().Name); }
        heldOperation = null;
    }

    private static DateTimeOffset Earliest(DateTimeOffset first, DateTimeOffset second, DateTimeOffset? third) =>
        new[] { first, second, third ?? DateTimeOffset.MaxValue }.Min();

    private static SecurityAuditEvent Audit(string action, SecurityAuditInitiator initiator, HostActivity issuer) =>
        new(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval, action, SecurityAuditOutcome.Requested, initiator,
            issuer.Request.TaskId.Value.ToString("D"));

    private void Changed() => StatusChanged?.Invoke(this, EventArgs.Empty);
}
