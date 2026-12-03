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
    /// runtime, then save the token pair in Windows Credential Manager and publish the catalogue.
    /// </summary>
    public async Task CompleteSignInAsync(CopilotSignInCode code, Func<bool> eligible, CancellationToken token)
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
        if (kind == Kind.Refresh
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
            kind == Kind.Refresh ? "model.copilot.catalogue-refresh" : "model.copilot.credential-use",
            kind == Kind.StoredUse ? SecurityAuditInitiator.System
                : issuer.Request.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser,
            issuer);
        var outcome = SecurityAuditOutcome.Unknown;
        var rejected = false;
        try
        {
            if (requested is not null) { audit.Write(requested); }
            long expectedEpoch;
            lock (stateGate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                RevokeCore();
                expectedEpoch = ++epoch;
                if (heldClient is not null) { throw new InvalidOperationException("Previous Copilot setup has unconfirmed termination."); }
            }
            var approved = await deployments.ResolveAsync(token).ConfigureAwait(false)
                ?? throw new InvalidOperationException("No verified GitHub Copilot runtime is installed. No sign-in was attempted.");
            using var files = new CopilotVolatileSessionFiles(approved.WorkingDirectory);
            using var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false });
            ICopilotSdkClient? client = null;
            string login;
            IList<Model> models;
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
                    Models = new() { RequestHandler = new CopilotSetupRequestHandler(http) },
                    SessionFs = new() { InitialWorkingDirectory = approved.WorkingDirectory, SessionStatePath = approved.BaseDirectory,
                        Conventions = SessionFsSetProviderConventions.Windows,
                        Capabilities = new() { Sqlite = true, Binary = true } },
#pragma warning restore MCPSDK001
                });
                heldClient = client;
                var authTask = client.AuthenticateAsync(token);
                heldOperation = authTask;
                var auth = await authTask.WaitAsync(token).ConfigureAwait(false);
                if (!auth.IsAuthenticated || auth.AuthType is not ("token" or "env") || auth.Host is not ("github.com" or "https://github.com")
                    || auth.Login is not { } confirmed || !Login().IsMatch(confirmed)
                    || record.Subject is { } expected && !string.Equals(expected, confirmed, StringComparison.OrdinalIgnoreCase))
                {
                    rejected = true;
                    throw new ProviderSignInRejectedException("GitHub signed you in, but Copilot didn't accept this account.");
                }
                login = confirmed;
                var modelsTask = client.ModelsAsync(token);
                heldOperation = modelsTask;
                models = await modelsTask.WaitAsync(token).ConfigureAwait(false);
            }
            finally
            {
                if (client is not null)
                {
                    await client.StopAsync().ConfigureAwait(false);
                    await client.DisposeAsync().ConfigureAwait(false);
                }
                await JoinOperationAsync().ConfigureAwait(false);
                heldClient = null;
            }
            token.ThrowIfCancellationRequested();
            if (!eligible() || issuer.Activity!.IsStopped || issuer.Outcome != HostOperationOutcome.Unknown
                || !ReferenceEquals(approved, await deployments.ResolveAsync(token).ConfigureAwait(false)))
            { throw new InvalidOperationException("Private account admission or the verified runtime changed during sign-in."); }
            var enabled = models.Where(model => model.Policy?.State == ModelPolicyState.Enabled
                && model.Capabilities?.Limits?.MaxContextWindowTokens is > 0).Select(model => model.Id).ToArray();
            if (enabled.Length is 0 or > 64) { throw new InvalidDataException("The authenticated Copilot catalogue is empty or exceeds its bound."); }
            var now = time.GetUtcNow();
            var expires = Earliest(now.Add(CatalogueLifetime), approved.ExpiresAt, record.SecretExpiresAt - RefreshWindow);
            if (expires <= now) { throw new InvalidDataException("The Copilot sign-in expires too soon to use."); }
            var accountId = ProviderStableIdentity.Account(ProviderService.Copilot, "github.com\n" + login.ToLowerInvariant());
            var revision = ProviderStableIdentity.Revision(accountId, JsonSerializer.Serialize(enabled));
            var entries = enabled.Select(id => new ProviderCatalogueModel(new(id), id,
                new(ModelProviderIdentity.Copilot, ProviderStableIdentity.Model(revision, id), revision),
                [new(new("default"), "Provider default", true)], [new(new("default"), "Provider default", true)])).ToArray();
            var snapshot = new ProviderCapabilityCatalogue(ProviderService.Copilot, ProviderCatalogueStatus.Current,
                accountId, revision, now, expires, entries);
            var prepared = entries.ToDictionary(model => new ProviderProfileTuple(ProviderService.Copilot, accountId, revision,
                model.Id, new("default"), new("default")), model => new CopilotExecutionAccount(
                    new(ProviderService.Copilot, accountId, revision, model.Id, new("default"), new("default")), login, record.Secret,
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
                accounts = prepared;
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
            Revoke();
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

    [GeneratedRegex(@"^[A-Za-z0-9-]{1,39}\z", RegexOptions.CultureInvariant, 100)]
    private static partial Regex Login();
}
