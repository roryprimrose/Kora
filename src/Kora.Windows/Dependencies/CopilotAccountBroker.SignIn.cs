using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Windows.Credentials;
using Microsoft.Copilot;
using Microsoft.Copilot.Rpc;

namespace Kora.Windows.Dependencies;

public sealed partial class CopilotAccountBroker
{
    private enum Kind
    {
        /// <summary>Original native device-flow sign-in; saved only after the runtime confirms the account.</summary>
        SignIn,
        /// <summary>Explicit catalogue refresh with the saved sign-in.</summary>
        Refresh,
        /// <summary>Automatic host use of the saved sign-in when a current catalogue is needed.</summary>
        StoredUse,
        CatalogueRefresh,
    }

    /// <summary>Step one of native sign-in: obtain the code the user enters at github.com/login/device. Nothing is saved.</summary>
    public async Task<CopilotSignInCode> BeginSignInAsync(Func<bool> eligible, CancellationToken token)
    {
        RequireNative(eligible);
        if (flow is null) { throw new InvalidOperationException("This build has no GitHub sign-in registration."); }
        SignInAttempt attempt;
        lock (stateGate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            attempt = new(epoch);
            RequireSignInOwner(attempt);
        }
        if (await deployments.ResolveAsync(token).ConfigureAwait(false) is null)
        { throw new InvalidOperationException("No verified GitHub Copilot runtime is installed. Nothing was requested."); }
        RequireNative(eligible);
        lock (stateGate) { RequireSignInOwner(attempt); }
        var code = await flow.RequestCodeAsync(token).ConfigureAwait(false);
        lock (stateGate)
        {
            RequireSignInOwner(attempt);
            signIns.Add(code, attempt);
        }
        return code;
    }

    private sealed class SignInAttempt(long epoch)
    {
        internal long Epoch { get; } = epoch;
    }

    private void RequireSignInOwner(SignInAttempt attempt)
    {
        if (disposed || epoch != attempt.Epoch)
        { throw new InvalidOperationException("This GitHub sign-in is no longer current."); }
        // A saved login name is reusable. It cannot authorize replacing a grant in place.
        RequireEmptySignInSlot();
    }

    private void RequireEmptySignInSlot()
    {
        if (credentials.Read(ProviderCredentialSlot.GitHubCopilot) is not null)
        { throw new InvalidOperationException("A GitHub sign-in is already saved. It cannot be replaced in place."); }
    }

    /// <summary>
    /// Step two of native sign-in: wait for the user to approve the code, confirm the account through the verified
    /// runtime, then save the token pair in Windows Credential Manager and publish the catalogue. <paramref name="approved"/>
    /// runs once GitHub approves the code, before the runtime confirms the account.
    /// </summary>
    public async Task CompleteSignInAsync(CopilotSignInCode code, Func<bool> eligible, CancellationToken token, Action? approved = null)
    {
        ArgumentNullException.ThrowIfNull(code);
        var issuer = RequireNative(eligible);
        SignInAttempt attempt;
        lock (stateGate)
        {
            if (!signIns.TryGetValue(code, out var pending) || !signIns.Remove(code))
            { throw new InvalidOperationException("This GitHub sign-in request is no longer available."); }
            attempt = pending;
            RequireSignInOwner(attempt);
        }
        var requested = Audit("model.copilot.sign-in", SecurityAuditInitiator.LocalUser, issuer);
        audit.Write(requested);
        var outcome = SecurityAuditOutcome.Unknown;
        try
        {
            var issued = await WaitForApprovalAsync(code, attempt, eligible, token).ConfigureAwait(false);
            var record = new ProviderCredentialRecord(issued.AccessToken, null, issued.ExpiresAt, issued.RefreshToken, issued.RefreshExpiresAt);
            approved?.Invoke();
            await AuthenticateAsync(Kind.SignIn, eligible, token, record, attempt).ConfigureAwait(false);
            outcome = SecurityAuditOutcome.Succeeded;
        }
        catch (OperationCanceledException) { outcome = SecurityAuditOutcome.Cancelled; throw; }
        catch (ProviderSignInRejectedException) { outcome = SecurityAuditOutcome.Denied; throw; }
        finally { audit.Write(requested.WithOutcome(outcome)); }
    }

    private async Task<GitHubDeviceFlowClient.UserToken> WaitForApprovalAsync(
        CopilotSignInCode code, SignInAttempt attempt, Func<bool> eligible, CancellationToken token)
    {
        const string expired = "The GitHub sign-in code expired.";
        TimeSpan Remaining()
        {
            token.ThrowIfCancellationRequested();
            var remaining = code.ExpiresAt - time.GetUtcNow();
            return remaining > TimeSpan.Zero ? remaining : throw new TimeoutException(expired);
        }

        using var deadline = new CancellationTokenSource(Remaining(), time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var interval = code.Interval;
        try
        {
            while (true)
            {
                var left = Remaining();
                await delay(interval < left ? interval : left, linked.Token).ConfigureAwait(false);
                CheckCurrent();
                var poll = await flow!.PollAsync(code, linked.Token).ConfigureAwait(false);
                CheckCurrent();
                switch (poll.Status)
                {
                    case GitHubDeviceFlowClient.PollStatus.Pending: break;
                    case GitHubDeviceFlowClient.PollStatus.SlowDown: interval += TimeSpan.FromSeconds(5); break;
                    case GitHubDeviceFlowClient.PollStatus.Expired: throw new TimeoutException(expired);
                    case GitHubDeviceFlowClient.PollStatus.Denied:
                        throw new ProviderSignInRejectedException("GitHub sign-in was cancelled in the browser.");
                    case GitHubDeviceFlowClient.PollStatus.Authorized when poll.Token is { } issued: return issued;
                    default: throw new InvalidDataException("GitHub returned an invalid sign-in result.");
                }
            }
        }
        catch (OperationCanceledException exception) when (deadline.IsCancellationRequested && !token.IsCancellationRequested)
        { throw new TimeoutException(expired, exception); }

        void CheckCurrent()
        {
            linked.Token.ThrowIfCancellationRequested();
            if (!eligible()) { throw new InvalidOperationException("Private native sign-in admission changed."); }
            lock (stateGate) { RequireSignInOwner(attempt); }
            _ = Remaining();
        }
    }

    private async Task AuthenticateAsync(Kind kind, Func<bool> eligible, CancellationToken token, ProviderCredentialRecord? issued = null,
        SignInAttempt? attempt = null)
    {
        var issuer = HostActivity.RequireCurrent();
        if (kind == Kind.CatalogueRefresh && (issuer.Request.Origin != RequestOrigin.HostSystem || issuer.Request.InvocationId is not null)
            || kind == Kind.Refresh && (issuer.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                || issuer.Request.InvocationId is not null))
        { throw new InvalidOperationException("Copilot refresh requires native input; automatic use requires a live host operation."); }
        // GitHub consumes the previous refresh token. Queue before reading it, not just before SDK setup.
        await gate.WaitAsync(token).ConfigureAwait(false);
        var notify = false;
        try
        {
            long admittedEpoch;
            ProviderCredentialRecord? record;
            if (!eligible() || issuer.Activity!.IsStopped || issuer.Outcome != HostOperationOutcome.Unknown)
            { throw new InvalidOperationException("Copilot refresh lost private host admission."); }
            lock (stateGate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                if (attempt is not null) { RequireSignInOwner(attempt); }
                admittedEpoch = epoch;
                record = issued ?? credentials.Read(ProviderCredentialSlot.GitHubCopilot);
            }
            if (record is null) { return; }
            notify = true;
            if (kind != Kind.SignIn)
            { record = await RotateIfNeededAsync(record, admittedEpoch, eligible, issuer, token).ConfigureAwait(false); }
            token.ThrowIfCancellationRequested();
            await AuthenticateCoreAsync(record, kind, admittedEpoch, eligible, issuer, token).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
            if (notify) { Changed(); }
        }
    }

    private async Task<ProviderCredentialRecord> RotateIfNeededAsync(ProviderCredentialRecord record, long admittedEpoch,
        Func<bool> eligible, HostActivity issuer, CancellationToken token)
    {
        var now = time.GetUtcNow();
        if (record.SecretExpiresAt is not { } expires || expires - now >= RefreshWindow) { return record; }
        if (record.RefreshSecret is not { } refreshSecret || record.RefreshExpiresAt <= now)
        {
            Reject(issuer, record, "Your GitHub sign-in expired. Sign in again.");
            throw new ProviderSignInRejectedException("The saved GitHub sign-in expired.");
        }
        var fingerprint = SHA256.HashData(MemoryMarshal.AsBytes(refreshSecret.AsSpan()));
        if (uncommittedRotation is { } spent && CryptographicOperations.FixedTimeEquals(spent, fingerprint))
        { throw new InvalidOperationException("GitHub rotated the saved sign-in but its replacement was not confirmed."); }

        var requested = Audit("model.copilot.token-refresh", SecurityAuditInitiator.System, issuer);
        audit.Write(requested);
        var outcome = SecurityAuditOutcome.Unknown;
        try
        {
            token.ThrowIfCancellationRequested();
            RequireAdmission();
            lock (stateGate) { RequireRotationOwner(); }
            var rotated = await flow!.RefreshAsync(refreshSecret, ReportFailure, token)
                .ConfigureAwait(false);
            // Only a confirmed exchange proves consumption. Never retain the failed replacement or retry its predecessor.
            if (rotated is not null) { uncommittedRotation = fingerprint; }
            RequireAdmission();
            lock (stateGate)
            {
                RequireRotationOwner();
                if (rotated is null)
                {
                    outcome = SecurityAuditOutcome.Denied;
                }
                else
                {
                    var replacement = new ProviderCredentialRecord(rotated.AccessToken, record.Subject, rotated.ExpiresAt,
                        rotated.RefreshToken, rotated.RefreshExpiresAt);
                    outcome = SecurityAuditOutcome.Failed;
                    credentials.Write(ProviderCredentialSlot.GitHubCopilot, replacement);
                    uncommittedRotation = null;
                    displayedGrant = null;
                    outcome = SecurityAuditOutcome.Succeeded;
                    return replacement;
                }
            }
        }
        catch (OperationCanceledException) { outcome = SecurityAuditOutcome.Cancelled; throw; }
        finally { audit.Write(requested.WithOutcome(outcome)); }
        Reject(issuer, record, "GitHub no longer accepts the saved sign-in. Sign in again.");
        throw new ProviderSignInRejectedException("GitHub rejected the saved refresh token.");

        void ReportFailure(GitHubDeviceFlowClient.RefreshFailure reason)
        {
            RefreshUnconfirmed(logger, reason);
            if (reason != GitHubDeviceFlowClient.RefreshFailure.IncorrectClientCredentials || record.Subject is null) { return; }
            RequireAdmission();
            lock (stateGate)
            {
                RequireRotationOwner();
                if (displayedGrant is not { RenewalRefused: true } || !displayedGrant.Matches(record))
                { displayedGrant = new(record, renewalRefused: true); }
            }
        }

        void RequireAdmission()
        {
            if (token.IsCancellationRequested || !eligible() || issuer.Activity!.IsStopped
                || issuer.Outcome != HostOperationOutcome.Unknown)
            {
                Revoke();
                throw new InvalidOperationException("Copilot renewal lost private host admission.");
            }
        }

        void RequireRotationOwner()
        {
            if (epoch != admittedEpoch || !StillSaved(record))
            { throw new InvalidOperationException("The saved Copilot sign-in changed during renewal."); }
        }
    }

    private bool StillSaved(ProviderCredentialRecord expected) =>
        credentials.Read(ProviderCredentialSlot.GitHubCopilot) is { } current
        && string.Equals(current.Subject, expected.Subject, StringComparison.Ordinal)
        && string.Equals(current.Secret, expected.Secret, StringComparison.Ordinal)
        && string.Equals(current.RefreshSecret, expected.RefreshSecret, StringComparison.Ordinal)
        && current.SecretExpiresAt == expected.SecretExpiresAt && current.RefreshExpiresAt == expected.RefreshExpiresAt;

    // A displayed username is reusable. Bind each action to the saved grant without retaining its credentials.
    internal sealed class SavedGrant(ProviderCredentialRecord record, bool renewalRefused)
    {
        private readonly byte[] fingerprint = Fingerprint(record);
        internal bool RenewalRefused { get; } = renewalRefused;

        internal bool Matches(ProviderCredentialRecord current) =>
            CryptographicOperations.FixedTimeEquals(fingerprint, Fingerprint(current));

        private static byte[] Fingerprint(ProviderCredentialRecord value)
        {
            var bytes = value.Serialize();
            try { return SHA256.HashData(bytes); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
    }

    private async Task AuthenticateCoreAsync(ProviderCredentialRecord record, Kind kind, long admittedEpoch, Func<bool> eligible, HostActivity issuer,
        CancellationToken token)
    {
        using var activity = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Runtime);
        SecurityAuditEvent? requested = kind == Kind.SignIn ? null : Audit(
            kind is Kind.Refresh or Kind.CatalogueRefresh ? "model.copilot.catalogue-refresh" : "model.copilot.credential-use",
            kind is Kind.StoredUse or Kind.CatalogueRefresh ? SecurityAuditInitiator.System
                : issuer.Request.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser,
            issuer);
        var outcome = SecurityAuditOutcome.Unknown;
        var rejected = false;
        ProviderCapabilityCatalogue? previous = null;
        try
        {
            if (requested is not null) { audit.Write(requested); }
            long expectedEpoch;
            if (!eligible() || issuer.Activity!.IsStopped || issuer.Outcome != HostOperationOutcome.Unknown)
            { throw new InvalidOperationException("Copilot sign-in lost admission before authentication."); }
            lock (stateGate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                if (epoch != admittedEpoch)
                { throw new InvalidOperationException("Copilot sign-in lost admission before authentication."); }
                if (kind == Kind.CatalogueRefresh)
                {
                    previous = catalogue;
                    catalogueRefreshing = true;
                    if (accounts.Values.Any(item => !string.Equals(item.Token, record.Secret, StringComparison.Ordinal)))
                    { RevokeCore(); previous = null; expectedEpoch = ++epoch; }
                    else { expectedEpoch = epoch; }
                }
                else { RevokeCore(); expectedEpoch = ++epoch; }
                if (heldClient is not null) { throw new InvalidOperationException("Previous Copilot setup has unconfirmed termination."); }
            }
            var approved = await deployments.ResolveAsync(token).ConfigureAwait(false);
            if (approved is null)
            {
                if (kind == Kind.CatalogueRefresh) { Revoke(); }
                throw new InvalidOperationException("No verified GitHub Copilot runtime is installed. No sign-in was attempted.");
            }
            lock (stateGate)
            {
                if (kind == Kind.CatalogueRefresh && previous is not null && !ReferenceEquals(approved, deployment))
                { RevokeCore(); epoch++; throw new InvalidOperationException("The admitted Copilot runtime changed during catalogue refresh."); }
            }
            using var files = new CopilotVolatileSessionFiles(approved.WorkingDirectory);
            using var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false })
            { MaxResponseContentBufferSize = CopilotSetupRequestHandler.MaximumResponseBytes };
            ICopilotSdkClient? client = null;
            string login;
            IList<Model> models;
            var step = "start";
            try
            {
                client = create(new()
                {
                    Mode = CopilotClientMode.Empty,
                    Runtime = RuntimeConnection.ForSpawnedStdio(approved.ExecutablePath, args: [],
                        environment: approved.Environment, workingDirectory: approved.WorkingDirectory,
                        baseDirectory: approved.BaseDirectory, sessionIdleTimeoutSeconds: 0),
                    GitHub = new() { Token = record.Secret, UseLoggedInUser = false },
                    Plugins = new() { BuiltinDirectories = [] },
                    Observability = new() { LogLevel = CopilotLogLevel.None },
#pragma warning disable MCPSDK001 // The account-management process has virtual session storage and no inference transport.
                    Models = new() { RequestHandler = new CopilotSetupRequestHandler(http,
                        (method, host, reason) => SetupRequestRefused(logger, method, host, reason)) },
                    SessionFs = new() { InitialWorkingDirectory = approved.WorkingDirectory, SessionStatePath = approved.BaseDirectory,
                        Conventions = SessionFsSetProviderConventions.Windows,
                        Capabilities = new() { Sqlite = true, Binary = true } },
#pragma warning restore MCPSDK001
                });
                heldClient = client;
                step = "authenticate";
                var authTask = client.AuthenticateAsync(token);
                heldOperation = authTask;
                var auth = await authTask.WaitAsync(token).ConfigureAwait(false);
                if (RejectionOf(auth, record.Subject) is { } reason)
                {
                    rejected = true;
                    AccountRejected(logger, reason, Bounded(auth.AuthType), Bounded(auth.Host));
                    throw new ProviderSignInRejectedException("GitHub signed you in, but Copilot didn't accept this account.");
                }
                var confirmed = auth.Login!;
                login = confirmed;
                step = "models";
                var modelsTask = client.ModelsAsync(token);
                heldOperation = modelsTask;
                models = await modelsTask.WaitAsync(token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not (OperationCanceledException or ProviderSignInRejectedException))
            {
                RuntimeStepFailed(logger, step, exception.GetType().Name, DescribeFailure(exception, record.Secret));
                throw;
            }
            finally
            {
                if (client is not null)
                {
                    try
                    {
                        await client.StopAsync().ConfigureAwait(false);
                        await client.DisposeAsync().ConfigureAwait(false);
                    }
                    catch (Exception exception) when (LogStopFailure(exception, record.Secret))
                    {
                        // Unreachable: the filter only records the failure and lets it propagate unchanged.
                    }
                }
                await JoinOperationAsync().ConfigureAwait(false);
                heldClient = null;
            }
            token.ThrowIfCancellationRequested();
            if (!eligible() || issuer.Activity!.IsStopped || issuer.Outcome != HostOperationOutcome.Unknown
                || !ReferenceEquals(approved, await deployments.ResolveAsync(token).ConfigureAwait(false)))
            { throw new InvalidOperationException("Private account admission or the verified runtime changed during sign-in."); }
            var enabled = models.Where(CopilotCatalogueModels.IsEligible).ToArray();
#if DEBUG
            var comparing = kind != Kind.SignIn && TraceCatalogueOnce(models, enabled);
#endif
            if (enabled.Length is 0 or > 64) { throw new InvalidDataException("The authenticated Copilot catalogue is empty or exceeds its bound."); }
            var now = time.GetUtcNow();
            var expires = Earliest(now.Add(CatalogueLifetime), approved.ExpiresAt, record.SecretExpiresAt - RefreshWindow);
            if (expires <= now) { throw new InvalidDataException("The Copilot sign-in expires too soon to use."); }
            var accountId = ProviderStableIdentity.Account(ProviderService.Copilot, "github.com\n" + login.ToLowerInvariant());
            // The snapshot revision keeps its established model-ID-set formula so schema-1 choices are not reinterpreted.
            // Saved choices bind each model instead, and exact effort and context choices are rechecked against the runtime at dispatch.
            var revision = ProviderStableIdentity.Revision(accountId, JsonSerializer.Serialize(enabled.Select(model => model.Id)));
            var entries = enabled.Select(model => CopilotCatalogueModels.Create(model, revision, accountId)).ToArray();
            var snapshot = new ProviderCapabilityCatalogue(ProviderService.Copilot, ProviderCatalogueStatus.Current,
                accountId, revision, now, expires, entries);
            var prepared = entries.SelectMany(model => model.Reasoning.SelectMany(reasoning => model.Context.Select(context =>
                new ProviderProfileTuple(ProviderService.Copilot, accountId, revision, model.Id, reasoning.Id, context.Id))))
                .ToDictionary(profile => profile, profile => new CopilotExecutionAccount(profile, login, record.Secret,
                    approved.ExecutablePath, approved.WorkingDirectory, approved.BaseDirectory, approved.Environment, expires));
            lock (stateGate)
            {
                token.ThrowIfCancellationRequested();
                if (disposed || epoch != expectedEpoch || !eligible()) { throw new InvalidOperationException("Copilot sign-in lost host admission before publication."); }
                if (kind == Kind.SignIn)
                {
                    RequireEmptySignInSlot();
                    credentials.Write(ProviderCredentialSlot.GitHubCopilot, new(record.Secret, login, record.SecretExpiresAt,
                        record.RefreshSecret, record.RefreshExpiresAt));
                    displayedGrant = null;
                    uncommittedRotation = null;
                }
                var retain = kind == Kind.CatalogueRefresh && previous?.Account == accountId
                    && ReferenceEquals(deployment, approved) && accountValidUntil > now
                    && accounts.Values.All(item => string.Equals(item.Token, record.Secret, StringComparison.Ordinal));
                if (retain)
                {
                    foreach (var profile in prepared.Keys.ToArray())
                    {
                        if (accounts.TryGetValue(profile, out var existing)
                            && issuedAccounts.TryGetValue(existing, out var binding)
                            && entries.Any(model => model.Id == profile.Model && model.Binding == binding))
                        { prepared[profile] = existing; }
                        else { prepared[profile].Renew(accountValidUntil!.Value); }
                    }
                }
                else { issuedAccounts.Clear(); accountValidUntil = expires; }
                accounts = prepared;
                foreach (var account in prepared.Values)
                {
                    if (!issuedAccounts.TryGetValue(account, out _))
                    {
                        issuedAccounts.Add(account, entries.Single(model => model.Id == account.Profile.Model).Binding
                            ?? throw new InvalidDataException("A prepared execution account requires its exact model binding."));
                    }
                }
                catalogue = snapshot;
                deployment = approved;
                tokenExpiresAt = record.SecretExpiresAt;
                signedInLogin = login;
                rejection = null;
                Interlocked.Exchange(ref retryAfterTicks, 0);
            }
            outcome = SecurityAuditOutcome.Succeeded;
            try { if (requested is not null) { audit.Write(requested.WithOutcome(outcome)); } }
            catch { Revoke(); throw; }
#if DEBUG
            if (comparing) { CatalogueProbePublished(logger, snapshot.Models.Count); }
#endif
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception)
        {
            if (kind != Kind.CatalogueRefresh || rejected) { Revoke(); }
            var cancelled = exception is OperationCanceledException && token.IsCancellationRequested;
            activity.Complete(cancelled ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            if (requested is not null && outcome != SecurityAuditOutcome.Succeeded)
            {
                audit.Write(requested.WithOutcome(cancelled ? SecurityAuditOutcome.Cancelled
                    : rejected ? SecurityAuditOutcome.Denied : SecurityAuditOutcome.Unknown));
            }
            throw;
        }
        finally
        {
            lock (stateGate) { catalogueRefreshing = false; }
            if (rejected && kind != Kind.SignIn) { Reject(issuer, record, "GitHub Copilot no longer accepts the saved sign-in. Sign in again."); }
        }
    }

    private void Reject(HostActivity issuer, ProviderCredentialRecord record, string reason)
    {
        Revoke();
        var requested = Audit("model.copilot.credential-rejected", SecurityAuditInitiator.System, issuer);
        try
        {
            audit.Write(requested);
            lock (stateGate)
            {
                if (!StillSaved(record))
                {
                    audit.Write(requested.WithOutcome(SecurityAuditOutcome.Denied));
                    return;
                }
                rejection = reason;
                displayedGrant = null;
                signedInLogin = null;
                credentials.Delete(ProviderCredentialSlot.GitHubCopilot);
            }
            CredentialRejected(logger);
            audit.Write(requested.WithOutcome(SecurityAuditOutcome.Succeeded));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Live use is already closed; a failed removal is reported, never success.
            SetupOutputDiscarded(logger, exception.GetType().Name);
            try { audit.Write(requested.WithOutcome(SecurityAuditOutcome.Failed)); }
            catch (Exception failure) when (failure is not OutOfMemoryException) { SetupOutputDiscarded(logger, failure.GetType().Name); }
        }
    }

    private static HostActivity RequireNative(Func<bool> eligible)
    {
        var issuer = HostActivity.RequireCurrent();
        if (issuer.Request.Origin != RequestOrigin.LocalUi || issuer.Request.InvocationId is not null || !eligible())
        { throw new InvalidOperationException("GitHub Copilot sign-in requires private original native input."); }
        return issuer;
    }

    /// <summary>Names the first failed account check without exposing the login or token.</summary>
    internal static string? RejectionOf(GetAuthStatusResponse auth, string? expectedSubject) =>
        !auth.IsAuthenticated ? "not-authenticated"
        : auth.AuthType is not ("token" or "env") ? "auth-type"
        : auth.Host is not ("github.com" or "https://github.com") ? "host"
        : auth.Login is not { } login ? "login-missing"
        : !Login().IsMatch(login) ? "login-format"
        : expectedSubject is { } expected && !string.Equals(expected, login, StringComparison.OrdinalIgnoreCase) ? "subject-mismatch"
        : null;

    // Records a failed runtime shutdown without catching it, so the original propagation is unchanged.
    private bool LogStopFailure(Exception exception, string secret)
    {
        if (exception is not OperationCanceledException)
        { RuntimeStepFailed(logger, "stop", exception.GetType().Name, DescribeFailure(exception, secret)); }
        return false;
    }

    // Auth type and host are runtime labels, not account content; bound them so a malformed value can't flood the log.
    private static string Bounded(string? value) => value is null ? "(none)" : value.Length <= 40 ? value : value[..40] + "…";

    /// <summary>
    /// The runtime's error text for diagnostics: control characters removed, the sign-in token and anything shaped like a
    /// GitHub token replaced, and bounded so a large response can't flood the log.
    /// </summary>
    internal static string DescribeFailure(Exception exception, string secret)
    {
        var text = exception.InnerException is { } inner ? exception.Message + " | " + inner.Message : exception.Message;
        if (secret.Length > 0) { text = text.Replace(secret, "[token]", StringComparison.Ordinal); }
        text = GitHubToken().Replace(text, "[token]");
        text = new string([.. text.Select(character => char.IsControl(character) ? ' ' : character)]);
        return text.Length <= 300 ? text : text[..300] + "…";
    }

    [GeneratedRegex(@"\b(?:gh[opsur]_[A-Za-z0-9_]{8,}|github_pat_[A-Za-z0-9_]{8,})", RegexOptions.CultureInvariant, 100)]
    private static partial Regex GitHubToken();

    // A GitHub login, or an Enterprise Managed User login: the normalized handle, one underscore and the enterprise short code.
    [GeneratedRegex(@"^[A-Za-z0-9-]{1,39}(?:_[A-Za-z0-9]{1,39})?\z", RegexOptions.CultureInvariant, 100)]
    private static partial Regex Login();
}
