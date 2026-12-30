using Kora.Core.Auditing;
using Kora.Core.Mcp;

namespace Kora.Windows.Mcp;

/// <summary>One server's sign-in cannot grant access to another entry, even at the same URL.</summary>
internal sealed class WindowsMcpAccounts(IMcpCredentialStore store, IMcpOAuthClient oauth,
    Func<IEnumerable<(string Id, long Revision)>> servers,
    Func<McpEndpoint, CancellationToken, Task<HttpMessageHandler>> createHandler,
    ISecurityAuditLog audit, TimeProvider time) : IQualifiedMcpAccountSource, IMcpAccessBroker
{
    private readonly Lock gate = new();
    private readonly Dictionary<string, Server> states = new(StringComparer.Ordinal);

    private sealed class Server
    {
        internal CancellationTokenSource Lifetime { get; } = new();
        internal bool Busy { get; set; }
        internal bool Rejected { get; set; }
        internal Observation? LastCheck { get; set; }
    }

    private sealed record Observation(long Revision, McpEndpoint Endpoint, McpAccessStatus Status, string? Challenge)
    {
        public override string ToString() => nameof(Observation);
    }

    private Server State(string id)
    {
        if (!states.TryGetValue(id, out var state)) { states.Add(id, state = new()); }
        return state;
    }

    public McpAccessStatus ReadStatus(string serverId, long sourceRevision)
    {
        lock (gate)
        {
            try { return Inspect(serverId, sourceRevision).Status; }
            catch (InvalidDataException) { return McpAccessStatus.SignInExpired; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { return McpAccessStatus.Unavailable; }
        }
    }

    private (McpAccessStatus Status, McpAccountReference? Reference) Inspect(string id, long revision)
    {
        var state = State(id);
        if (state.Rejected) { return (McpAccessStatus.SignInExpired, null); }
        if (store.Read(id) is { } saved)
        {
            if (saved.Tokens.ExpiresAt <= time.GetUtcNow() && saved.Tokens.RefreshToken is null)
            { return (McpAccessStatus.SignInExpired, null); }
            return (McpAccessStatus.SignedIn, saved.Reference);
        }
        if (state.LastCheck is not { } check || check.Revision != revision) { return (McpAccessStatus.Unknown, null); }
        return (check.Status, check.Status == McpAccessStatus.Public ? McpAccountReference.Public(id, check.Endpoint) : null);
    }

    public Task<IReadOnlyList<McpAccountChoice>> ReadAccountsAsync(CancellationToken token) => ReadServerAccountsAsync(null, token);

    internal Task<IReadOnlyList<McpAccountChoice>> ReadServerAccountsAsync(string? serverId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var choices = new List<McpAccountChoice>();
        foreach (var (id, revision) in servers())
        {
            token.ThrowIfCancellationRequested();
            if (serverId is not null && !string.Equals(serverId, id, StringComparison.Ordinal)) { continue; }
            lock (gate)
            {
                if (Inspect(id, revision).Reference is not { } reference) { continue; }
                var label = reference.IsPublic ? "Public access (no credentials)" : "Signed in";
                choices.Add(new(reference, label + " - " + reference.Destination.Address.IdnHost));
            }
        }
        return Task.FromResult<IReadOnlyList<McpAccountChoice>>(choices);
    }

    public async Task<McpAccessStatus> AuthorizeAsync(string serverId, long sourceRevision, McpEndpoint endpoint,
        McpAccessAction action, McpAccessPresenter present, Func<CancellationToken, Task> validate, CancellationToken token)
    {
        Server state;
        CancellationTokenSource operation;
        string? challenge;
        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            state = State(serverId);
            if (state.Busy || state.Rejected || store.Exists(serverId)
                || action is not (McpAccessAction.Check or McpAccessAction.SignIn))
            { throw new InvalidOperationException("Remove the current MCP sign-in before checking or signing in again."); }
            var check = state.LastCheck;
            if (action == McpAccessAction.SignIn && (check?.Status != McpAccessStatus.SignInRequired
                || check.Endpoint != endpoint || check.Revision != sourceRevision))
            { throw new InvalidOperationException("Check access for the current server before signing in."); }
            challenge = check?.Challenge;
            if (action == McpAccessAction.Check) { state.LastCheck = null; }
            state.Busy = true;
            operation = CancellationTokenSource.CreateLinkedTokenSource(state.Lifetime.Token, token);
        }
        using (operation)
        try
        {
            var current = operation.Token;
            await validate(current).ConfigureAwait(false);
            if (action == McpAccessAction.Check)
            {
                operation.CancelAfter(TimeSpan.FromSeconds(30));
                using var handler = await createHandler(endpoint, current).ConfigureAwait(false);
                var result = await McpHttpConnection.CheckAsync(endpoint, handler, validate, current).ConfigureAwait(false);
                await validate(current).ConfigureAwait(false);
                lock (gate)
                {
                    RequireUnchanged(serverId, state, current);
                    state.LastCheck = new(sourceRevision, endpoint, result.Status, result.Challenge);
                    return result.Status;
                }
            }
            var tokens = await oauth.SignInAsync(endpoint, challenge, present, validate, current).ConfigureAwait(false);
            await validate(current).ConfigureAwait(false);
            lock (gate)
            {
                RequireUnchanged(serverId, state, current);
                if (store.Exists(serverId)) { throw new InvalidOperationException("The MCP sign-in changed during review."); }
                Save(new(serverId, endpoint.Address, Guid.NewGuid(), Guid.NewGuid(), tokens));
                return McpAccessStatus.SignedIn;
            }
        }
        finally { lock (gate) { state.Busy = false; } }
    }

    public async Task<McpAccessStatus> SignOutAsync(string serverId, CancellationToken token)
    {
        Server previous;
        McpAccessStatus status;
        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            previous = State(serverId);
            previous.Rejected = true;
            store.Delete(serverId);
            if (store.Exists(serverId)) { throw new IOException("The MCP sign-in removal could not be verified."); }
            var check = previous.LastCheck is { Status: McpAccessStatus.SignInRequired } required ? required : null;
            states[serverId] = new() { LastCheck = check };
            status = check?.Status ?? McpAccessStatus.Unknown;
        }
        // Retire the generation under the gate before signalling cancellation. A late refresh cannot write back.
        using (previous.Lifetime) { await previous.Lifetime.CancelAsync().ConfigureAwait(false); }
        return status;
    }

    public async Task RefreshAsync(McpAccountReference account, Func<CancellationToken, Task> validate, CancellationToken token)
    {
        var id = RequireServer(account);
        Server state;
        McpStoredCredential credential;
        CancellationTokenSource operation;
        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            state = State(id);
            credential = RequireCredential(account, state);
            if (credential.Tokens.ExpiresAt > time.GetUtcNow().AddMinutes(1)
                || credential.Tokens.RefreshToken is null) { return; }
            if (state.Busy) { throw new InvalidOperationException("The MCP sign-in is already being updated."); }
            state.Busy = true;
            operation = CancellationTokenSource.CreateLinkedTokenSource(state.Lifetime.Token, token);
        }
        using (operation)
        try
        {
            var current = operation.Token;
            operation.CancelAfter(TimeSpan.FromSeconds(30));
            var request = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation,
                "mcp.access.refresh", SecurityAuditOutcome.Requested, SecurityAuditInitiator.System, id);
            audit.Write(request);
            var outcome = SecurityAuditOutcome.Failed;
            try
            {
                await validate(current).ConfigureAwait(false);
                var tokens = await oauth.RefreshAsync(account.Destination, credential.Tokens, validate, current).ConfigureAwait(false);
                await validate(current).ConfigureAwait(false);
                lock (gate)
                {
                    RequireUnchanged(id, state, current);
                    if (RequireCredential(account, state) != credential)
                    { throw new InvalidOperationException("The MCP credential changed during refresh."); }
                    Save(credential with { Tokens = tokens });
                    outcome = SecurityAuditOutcome.Succeeded;
                }
            }
            catch (OperationCanceledException) { outcome = SecurityAuditOutcome.Cancelled; throw; }
            finally
            {
                if (outcome == SecurityAuditOutcome.Failed) { lock (gate) { state.Rejected = true; } }
                audit.Write(request.WithOutcome(outcome));
            }
        }
        finally { lock (gate) { state.Busy = false; } }
    }

    private void Save(McpStoredCredential credential)
    {
        if (credential.Tokens.ExpiresAt <= time.GetUtcNow())
        { throw new InvalidDataException("The MCP authorization has already expired."); }
        store.Write(credential);
        if (store.Read(credential.ServerId) != credential)
        { throw new IOException("The saved MCP sign-in could not be verified."); }
    }

    private void RequireUnchanged(string id, Server state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!ReferenceEquals(state, State(id)) || state.Rejected)
        { throw new OperationCanceledException("Access to this server was withdrawn.", token); }
    }

    private static string RequireServer(McpAccountReference account) =>
        account.ServerId ?? throw new InvalidOperationException("This connection is not bound to an MCP server.");

    private McpStoredCredential RequireCredential(McpAccountReference account, Server state) =>
        !state.Rejected && store.Read(RequireServer(account)) is { } saved && saved.Reference == account
            ? saved : throw new InvalidOperationException("The selected MCP sign-in is no longer current.");

    public Task<McpAccountLease> AcquireAsync(McpAccountReference account, CancellationToken token)
    {
        var id = RequireServer(account);
        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            var state = State(id);
            var saved = account.IsPublic ? null : RequireCredential(account, state);
            if (!Current(account, state, saved)) { throw new InvalidOperationException("Check access for the selected MCP server."); }
            return Task.FromResult<McpAccountLease>(new Lease(this, account, state, saved));
        }
    }

    private bool Current(McpAccountReference account, Server state, McpStoredCredential? saved)
    {
        var id = RequireServer(account);
        if (state.Rejected || !ReferenceEquals(state, State(id))) { return false; }
        return account.IsPublic
            ? state.LastCheck is { Status: McpAccessStatus.Public } check && check.Endpoint == account.Destination && !store.Exists(id)
            : saved!.Tokens.ExpiresAt > time.GetUtcNow() && store.Read(id) == saved;
    }

    private sealed class Lease(WindowsMcpAccounts owner, McpAccountReference account, Server state,
        McpStoredCredential? saved) : McpAccountLease
    {
        private bool disposed;
        public override McpAccountReference Account => account;
        public override string AccessToken => saved?.Tokens.AccessToken
            ?? throw new InvalidOperationException("A public MCP connection has no credential.");
        public override CancellationToken AdmissionWithdrawn { get; } = state.Lifetime.Token;
        public override Task<bool> IsCurrentAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            lock (owner.gate) { return Task.FromResult(!disposed && owner.Current(account, state, saved)); }
        }
        internal override void AccessRejected(McpAccessStatus status, string? challenge)
        {
            lock (owner.gate)
            {
                if (account.IsPublic && state.LastCheck is { } check)
                { state.LastCheck = check with { Status = status, Challenge = challenge }; }
                else { state.Rejected = true; }
            }
        }
        public override void Dispose() { lock (owner.gate) { disposed = true; } }
    }
}
