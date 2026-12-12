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
        if (await deployments.ResolveAsync(token).ConfigureAwait(false) is null)
        { throw new InvalidOperationException("No verified GitHub Copilot runtime is installed. Nothing was requested."); }
        return await flow.RequestCodeAsync(token).ConfigureAwait(false);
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
        var requested = Audit("model.copilot.sign-in", SecurityAuditInitiator.LocalUser, issuer);
        audit.Write(requested);
        var outcome = SecurityAuditOutcome.Unknown;
        try
        {
            var interval = code.Interval;
            GitHubDeviceFlowClient.UserToken? issued = null;
            while (issued is null)
            {
                if (time.GetUtcNow() >= code.ExpiresAt) { throw new TimeoutException("The GitHub sign-in code expired."); }
                await delay(interval, token).ConfigureAwait(false);
                if (!eligible()) { throw new InvalidOperationException("Private native sign-in admission changed."); }
                var poll = await flow!.PollAsync(code, token).ConfigureAwait(false);
                switch (poll.Status)
                {
                    case GitHubDeviceFlowClient.PollStatus.Pending: break;
                    case GitHubDeviceFlowClient.PollStatus.SlowDown: interval += TimeSpan.FromSeconds(5); break;
                    case GitHubDeviceFlowClient.PollStatus.Expired: throw new TimeoutException("The GitHub sign-in code expired.");
                    case GitHubDeviceFlowClient.PollStatus.Denied:
                        throw new ProviderSignInRejectedException("GitHub sign-in was cancelled in the browser.");
                    default: issued = poll.Token; break;
                }
            }
            var record = new ProviderCredentialRecord(issued.AccessToken, null, issued.ExpiresAt, issued.RefreshToken, issued.RefreshExpiresAt);
            approved?.Invoke();
            await AuthenticateCoreAsync(record, Kind.SignIn, eligible, issuer, token).ConfigureAwait(false);
            outcome = SecurityAuditOutcome.Succeeded;
        }
        catch (OperationCanceledException) { outcome = SecurityAuditOutcome.Cancelled; throw; }
        catch (ProviderSignInRejectedException) { outcome = SecurityAuditOutcome.Denied; throw; }
        finally { audit.Write(requested.WithOutcome(outcome)); }
    }

    private async Task AuthenticateStoredAsync(ProviderCredentialRecord saved, Kind kind, Func<bool> eligible, CancellationToken token)
    {
        var issuer = HostActivity.RequireCurrent();
        if (kind == Kind.CatalogueRefresh
            ? issuer.Request.Origin != RequestOrigin.HostSystem || issuer.Request.InvocationId is not null
                || issuer.Activity!.IsStopped || issuer.Outcome != HostOperationOutcome.Unknown
            : kind == Kind.Refresh
            ? issuer.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || issuer.Request.InvocationId is not null
            : issuer.Activity!.IsStopped || issuer.Outcome != HostOperationOutcome.Unknown)
        { throw new InvalidOperationException("Copilot refresh requires native input; automatic use requires a live host operation."); }
        if (!eligible()) { throw new InvalidOperationException("Copilot refresh lost private host admission."); }
        var record = saved;
        var now = time.GetUtcNow();
        if (record.SecretExpiresAt is { } expires && expires - now < RefreshWindow)
        {
            if (record.RefreshSecret is not { } refreshSecret || record.RefreshExpiresAt <= now)
            {
                Reject(issuer, "Your GitHub sign-in expired. Sign in again.");
                throw new ProviderSignInRejectedException("The saved GitHub sign-in expired.");
            }
            var requested = Audit("model.copilot.token-refresh", SecurityAuditInitiator.System, issuer);
            audit.Write(requested);
            GitHubDeviceFlowClient.UserToken? rotated;
            try { rotated = await flow!.RefreshAsync(refreshSecret, token).ConfigureAwait(false); }
            catch (Exception exception)
            {
                audit.Write(requested.WithOutcome(exception is OperationCanceledException ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Unknown));
                throw;
            }
            if (rotated is null)
            {
                audit.Write(requested.WithOutcome(SecurityAuditOutcome.Denied));
                Reject(issuer, "GitHub no longer accepts the saved sign-in. Sign in again.");
                throw new ProviderSignInRejectedException("GitHub rejected the saved refresh token.");
            }
            if (token.IsCancellationRequested || !eligible() || issuer.Activity!.IsStopped
                || issuer.Outcome != HostOperationOutcome.Unknown)
            {
                Revoke();
                audit.Write(requested.WithOutcome(SecurityAuditOutcome.Unknown));
                throw new InvalidOperationException("The host lost admission after token rotation; saved sign-in was not changed.");
            }
            record = new(rotated.AccessToken, record.Subject, rotated.ExpiresAt, rotated.RefreshToken, rotated.RefreshExpiresAt);
            try { credentials.Write(ProviderCredentialSlot.GitHubCopilot, record); }
            catch
            {
                audit.Write(requested.WithOutcome(SecurityAuditOutcome.Failed));
                throw;
            }
            audit.Write(requested.WithOutcome(SecurityAuditOutcome.Succeeded));
        }
        await AuthenticateCoreAsync(record, kind, eligible, issuer, token).ConfigureAwait(false);
    }

    private async Task AuthenticateCoreAsync(ProviderCredentialRecord record, Kind kind, Func<bool> eligible, HostActivity issuer,
        CancellationToken token)
    {
        using var activity = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Runtime);
        await gate.WaitAsync(token).ConfigureAwait(false);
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
            lock (stateGate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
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
            { MaxResponseContentBufferSize = 4 * 1024 * 1024 };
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
                    credentials.Write(ProviderCredentialSlot.GitHubCopilot, new(record.Secret, login, record.SecretExpiresAt,
                        record.RefreshSecret, record.RefreshExpiresAt));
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
            gate.Release();
            if (rejected && kind != Kind.SignIn) { Reject(issuer, "GitHub Copilot no longer accepts the saved sign-in. Sign in again."); }
            else { Changed(); }
        }
    }

    private void Reject(HostActivity issuer, string reason)
    {
        Revoke();
        lock (stateGate) { rejection = reason; signedInLogin = null; }
        CredentialRejected(logger);
        var requested = Audit("model.copilot.credential-rejected", SecurityAuditInitiator.System, issuer);
        try
        {
            audit.Write(requested);
            credentials.Delete(ProviderCredentialSlot.GitHubCopilot);
            audit.Write(requested.WithOutcome(SecurityAuditOutcome.Succeeded));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Live use is already closed and the rejection is shown; a failed removal is reported, never success.
            SetupOutputDiscarded(logger, exception.GetType().Name);
            try { audit.Write(requested.WithOutcome(SecurityAuditOutcome.Failed)); }
            catch (Exception failure) when (failure is not OutOfMemoryException) { SetupOutputDiscarded(logger, failure.GetType().Name); }
        }
        finally { Changed(); }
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
