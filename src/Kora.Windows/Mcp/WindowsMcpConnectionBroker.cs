using System.Net;
using System.Net.Sockets;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Mcp;
using Kora.Core.Network;
using IMcpProcessPreparation = Kora.Core.Mcp.IMcpConnectionBroker.IMcpProcessPreparation;

namespace Kora.Windows.Mcp;

/// <summary>Destination-bound HTTPS transport beneath the host's separate consent and effect policy.</summary>
public sealed class WindowsMcpConnectionBroker : IMcpConnectionBroker
{
    private readonly IQualifiedMcpAccountSource accounts;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> resolve;
    private readonly Func<McpEndpoint, IReadOnlyList<IPAddress>, HttpMessageHandler> createHandler;
    private readonly TimeProvider time;
    private readonly WindowsMcpLaunchAuthority? launch;

    public WindowsMcpConnectionBroker() : this(new UnavailableAccounts()) { }
    public WindowsMcpConnectionBroker(WindowsMcpLaunchAuthority launch) : this(new UnavailableAccounts())
    { this.launch = launch; }

    public WindowsMcpConnectionBroker(WindowsMcpLaunchAuthority launch, IApplicationDataPaths paths, ISecurityAuditLog audit,
        Func<IEnumerable<(string Id, long Revision)>> servers)
        : this(new WindowsMcpAccounts(new WindowsMcpCredentialStore(paths), new McpOAuthClient(),
            servers, CreatePinnedHandlerAsync, audit, TimeProvider.System))
    { this.launch = launch; }

    public IMcpAccessBroker? Access => accounts as IMcpAccessBroker;

    public Task<IReadOnlyList<McpAccountChoice>> ReadServerAccountsAsync(string serverId, CancellationToken token) =>
        accounts is WindowsMcpAccounts managed ? managed.ReadServerAccountsAsync(serverId, token) : ReadAccountsAsync(token);

    public Task<IMcpProcessPreparation> PrepareStdioAsync(McpConnectionIdentity identity, CancellationToken token) =>
        launch?.PrepareAsync(identity, time, token)
        ?? throw new InvalidOperationException("Native MCP process preparation is unavailable.");

    public WindowsMcpConnectionBroker(IQualifiedMcpAccountSource accounts)
        : this(accounts, Dns.GetHostAddressesAsync, CreateHandler) { }

    internal WindowsMcpConnectionBroker(IQualifiedMcpAccountSource accounts,
        Func<string, CancellationToken, Task<IPAddress[]>> resolve,
        Func<McpEndpoint, IReadOnlyList<IPAddress>, HttpMessageHandler> createHandler, TimeProvider? time = null)
    {
        this.accounts = accounts;
        this.resolve = resolve;
        this.createHandler = createHandler;
        this.time = time ?? TimeProvider.System;
    }

    public Task<IReadOnlyList<McpAccountChoice>> ReadAccountsAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return accounts.ReadAccountsAsync(token);
    }

    public async Task<IMcpConnection> ConnectAsync(McpAccountReference account, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(account);
        token.ThrowIfCancellationRequested();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30), time);
        using var startup = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        startup.Token.ThrowIfCancellationRequested();
        var lease = await accounts.AcquireAsync(account, startup.Token).ConfigureAwait(false);
        HttpMessageHandler? handler = null;
        McpHttpConnection? connection = null;
        try
        {
            using var admission = CancellationTokenSource.CreateLinkedTokenSource(startup.Token, lease.AdmissionWithdrawn);
            admission.Token.ThrowIfCancellationRequested();
            await RequireCurrentAsync(lease, account, admission.Token).ConfigureAwait(false);
            admission.Token.ThrowIfCancellationRequested();
            var addresses = await resolve(account.Destination.Address.IdnHost, admission.Token).ConfigureAwait(false);
            admission.Token.ThrowIfCancellationRequested();
            var pinned = Pin(addresses);
            await RequireCurrentAsync(lease, account, admission.Token).ConfigureAwait(false);
            admission.Token.ThrowIfCancellationRequested();
            handler = createHandler(account.Destination, pinned);
            admission.Token.ThrowIfCancellationRequested();
            connection = new McpHttpConnection(account, lease, pinned, handler, time);
            admission.Token.ThrowIfCancellationRequested();
            return connection;
        }
        catch
        {
            if (connection is not null) { await connection.DisposeAsync().ConfigureAwait(false); }
            else
            {
                try { handler?.Dispose(); }
                finally { lease.Dispose(); }
            }
            throw;
        }
    }

    internal static async Task RequireCurrentAsync(McpAccountLease lease, McpAccountReference account, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (lease.Account != account || !await lease.IsCurrentAsync(token).ConfigureAwait(false) || lease.Account != account)
        { throw new InvalidOperationException("The exact MCP qualification, account or egress admission is unavailable."); }
        token.ThrowIfCancellationRequested();
        lease.AdmissionWithdrawn.ThrowIfCancellationRequested();
    }

    internal static IPAddress CloneAddress(IPAddress address) => address.AddressFamily == AddressFamily.InterNetworkV6
        ? new(address.GetAddressBytes(), address.ScopeId) : new(address.GetAddressBytes());

    private static IPAddress[] Pin(IPAddress[] addresses)
    {
        if (addresses.Length == 0 || addresses.Any(address => !WebPageNetworkPolicy.IsPublic(address)))
        { throw new InvalidOperationException("The MCP destination has no exclusively public DNS binding."); }
        return addresses.Distinct().Select(CloneAddress).ToArray();
    }

    internal static async Task<HttpMessageHandler> CreatePinnedHandlerAsync(McpEndpoint endpoint, CancellationToken token)
    {
        IPAddress[] addresses;
        try { addresses = await Dns.GetHostAddressesAsync(endpoint.Address.IdnHost, token).ConfigureAwait(false); }
        catch (SocketException error) { throw new IOException("The MCP destination could not be resolved.", error); }
        token.ThrowIfCancellationRequested();
        return CreateHandler(endpoint, Pin(addresses));
    }

    internal static SocketsHttpHandler CreateHandler(McpEndpoint endpoint, IReadOnlyList<IPAddress> addresses) => new()
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.None,
        UseCookies = false,
        UseProxy = false,
        Credentials = null,
        PreAuthenticate = false,
        ActivityHeadersPropagator = null,
        MaxResponseHeadersLength = 16,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        ConnectCallback = async (context, token) =>
        {
            if (!string.Equals(context.DnsEndPoint.Host, endpoint.Address.IdnHost, StringComparison.OrdinalIgnoreCase)
                || context.DnsEndPoint.Port != endpoint.Address.Port)
            { throw new InvalidOperationException("The MCP socket destination differs from the approved endpoint."); }
            var address = addresses[0];
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, endpoint.Address.Port), token).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        },
    };

    private sealed class UnavailableAccounts : IQualifiedMcpAccountSource
    {
        public Task<IReadOnlyList<McpAccountChoice>> ReadAccountsAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            throw Unavailable();
        }

        public Task<McpAccountLease> AcquireAsync(McpAccountReference account, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            throw Unavailable();
        }

        private static InvalidOperationException Unavailable() =>
            new("No delegated MCP account is qualified for the exact HTTPS transport and egress profile. No connection was attempted.");
    }
}
