using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Kora.Core.Mcp;

namespace Kora.Windows.Mcp;

internal sealed partial class McpHttpConnection : IMcpConnection
{
    private readonly McpAccountLease lease;
    private readonly IPAddress[] addresses;
    private readonly HttpClient client;
    private readonly TimeProvider time;
    private readonly CancellationTokenSource lifetime = new();
    private readonly CancellationTokenSource admission;
    private readonly CancellationToken withdrawal;
    private readonly SemaphoreSlim serial = new(1, 1);
    private readonly Lock sync = new();
    private readonly HashSet<Task> active = [];
    private Task? disposal;
    private Func<ImmutableArray<byte>, CancellationToken, ValueTask>? automaticDisclosureAuthorization;

    public void BindAutomaticDisclosureAuthorization(Func<ImmutableArray<byte>, CancellationToken, ValueTask> authorize)
    {
        ArgumentNullException.ThrowIfNull(authorize);
        if (Interlocked.CompareExchange(ref automaticDisclosureAuthorization, authorize, null) is not null)
        { throw new InvalidOperationException("The exact MCP connection already has a disclosure authorization owner."); }
    }

    internal McpHttpConnection(McpAccountReference account, McpAccountLease lease, IPAddress[] addresses,
        HttpMessageHandler handler, TimeProvider? time = null)
    {
        this.lease = lease;
        admission = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, lease.AdmissionWithdrawn);
        withdrawal = admission.Token;
        this.addresses = addresses;
        Account = account;
        this.time = time ?? TimeProvider.System;
        client = new(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public McpAccountReference Account { get; }
    public McpEndpoint Endpoint => Account.Destination;
    public CancellationToken AdmissionWithdrawn => withdrawal;
    public IReadOnlyList<IPAddress> RemoteAddresses => addresses.Select(WindowsMcpConnectionBroker.CloneAddress).ToArray();

    public Task<bool> IsCurrentAsync(CancellationToken token) => RunAsync(async current =>
    {
        current.ThrowIfCancellationRequested();
        var valid = lease.Account == Account && await lease.IsCurrentAsync(current).ConfigureAwait(false) && lease.Account == Account;
        current.ThrowIfCancellationRequested();
        return valid;
    }, token);

    private async Task<ImmutableArray<byte>> PostAsync(ImmutableArray<byte> wire, int limit, bool notification, CancellationToken token)
    {
        if (wire.IsDefaultOrEmpty || wire.Length > McpProtocol.MaximumDiscoveryUtf8Bytes)
        { throw new InvalidDataException("The MCP request is empty or exceeds the transport byte bound."); }
        await WindowsMcpConnectionBroker.RequireCurrentAsync(lease, Account, token).ConfigureAwait(false);
        using var request = CreateRequest(Endpoint, wire.ToArray());
        if (!Account.IsPublic)
        {
            var credential = lease.AccessToken;
            if (!McpOAuthValidation.IsBearerCredential(credential))
            { throw new InvalidOperationException("The qualified MCP delegated credential is unavailable or malformed."); }
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
        }
        if (automaticDisclosureAuthorization is { } authorize)
        {
            await authorize(wire, token).ConfigureAwait(false);
            await WindowsMcpConnectionBroker.RequireCurrentAsync(lease, Account, token).ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        await WindowsMcpConnectionBroker.RequireCurrentAsync(lease, Account, token).ConfigureAwait(false);
        ValidateResponse(response, Endpoint);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            var (status, challenge) = Challenge(response);
            lease.AccessRejected(status, challenge);
            throw new InvalidDataException("MCP access was refused. Check access or sign out in Customizations > MCP Servers.");
        }
        var bytes = await ReadBodyAsync(response, limit, notification, token).ConfigureAwait(false);
        await WindowsMcpConnectionBroker.RequireCurrentAsync(lease, Account, token).ConfigureAwait(false);
        return bytes;
    }

    internal static async Task<(McpAccessStatus Status, string? Challenge)> CheckAsync(McpEndpoint endpoint,
        HttpMessageHandler handler, Func<CancellationToken, Task> validate, CancellationToken token)
    {
        using var http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        using var request = CreateRequest(endpoint, JsonSerializer.SerializeToUtf8Bytes(new
        {
            jsonrpc = "2.0", id = 1, method = "initialize", @params = McpSdkConnection.InitializationParameters(),
        }));
        await validate(token).ConfigureAwait(false);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        ValidateResponse(response, endpoint);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        { return Challenge(response); }
        var bytes = await ReadBodyAsync(response, McpProtocol.MaximumDiscoveryUtf8Bytes, false, token).ConfigureAwait(false);
        _ = McpCapabilityProtocol.ReadInitialization(bytes.AsSpan());
        return (McpAccessStatus.Public, null);
    }

    private static (McpAccessStatus, string?) Challenge(HttpResponseMessage response)
    {
        var challenges = response.Headers.WwwAuthenticate;
        if (challenges.Count == 0 && !response.Headers.Contains("WWW-Authenticate")
            && response.StatusCode == HttpStatusCode.Unauthorized)
        { return (McpAccessStatus.SignInRequired, null); }
        return challenges.Count == 1 && string.Equals(challenges.First().Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            ? (McpAccessStatus.SignInRequired, challenges.First().ToString())
            : (McpAccessStatus.Unsupported, null);
    }

    private static HttpRequestMessage CreateRequest(McpEndpoint endpoint, byte[] bytes)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, endpoint.Address)
        {
            Version = HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new ByteArrayContent(bytes),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        request.Headers.Add("MCP-Protocol-Version", McpProtocol.Version);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return request;
    }

    private static void ValidateResponse(HttpResponseMessage response, McpEndpoint endpoint)
    {
        if (response.Headers.Location is not null || response.Headers.Contains("Mcp-Session-Id")
            || response.Content.Headers.ContentEncoding.Count != 0
            || response.RequestMessage?.RequestUri is { } observed && observed != endpoint.Address)
        { throw new InvalidDataException("The MCP response requires an unsupported status, redirect, session or encoding."); }
    }

    private static async Task<ImmutableArray<byte>> ReadBodyAsync(HttpResponseMessage response, int limit,
        bool notification, CancellationToken token)
    {
        if (response.StatusCode != (notification ? HttpStatusCode.Accepted : HttpStatusCode.OK))
        { throw new InvalidDataException("The MCP response status is unsupported."); }
        if (!notification && !IsUtf8Json(response.Content.Headers.ContentType))
        { throw new InvalidDataException("The MCP transport requires a bounded UTF-8 JSON response."); }
        if (response.Content.Headers.ContentLength is { } length && (length > limit || length < 0))
        { throw new InvalidDataException("The MCP response exceeds the complete byte bound."); }
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var bytes = new byte[limit + 1];
        var count = 0;
        while (count < bytes.Length)
        {
            var read = await stream.ReadAsync(bytes.AsMemory(count), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (read == 0) { break; }
            count += read;
        }
        if (count > limit || !notification && count == 0)
        { throw new InvalidDataException("The complete MCP response is empty or exceeds its byte bound."); }
        return ImmutableArray.CreateRange(bytes.AsSpan(0, count).ToArray());
    }

    internal static bool IsUtf8Json(MediaTypeHeaderValue? type)
    {
        if (type is null || !string.Equals(type.MediaType, "application/json", StringComparison.OrdinalIgnoreCase))
        { return false; }
        var charsetSeen = false;
        foreach (var parameter in type.Parameters)
        {
            if (!string.Equals(parameter.Name, "charset", StringComparison.OrdinalIgnoreCase)) { continue; }
            if (charsetSeen || !string.Equals(parameter.Value, "utf-8", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(parameter.Value, "\"utf-8\"", StringComparison.OrdinalIgnoreCase))
            { return false; }
            charsetSeen = true;
        }
        return true;
    }

    private Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken token)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationTokenSource linked;
        CancellationTokenSource deadline;
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposal is not null, this);
            deadline = new(TimeSpan.FromSeconds(30), time);
            linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, lease.AdmissionWithdrawn, deadline.Token);
            active.Add(completion.Task);
        }
        return ExecuteAsync();

        async Task<T> ExecuteAsync()
        {
            try
            {
                await serial.WaitAsync(linked.Token).ConfigureAwait(false);
                try { return await operation(linked.Token).ConfigureAwait(false); }
                finally { serial.Release(); }
            }
            finally
            {
                linked.Dispose();
                deadline.Dispose();
                lock (sync)
                {
                    completion.SetResult();
                    active.Remove(completion.Task);
                }
            }
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (sync)
        {
            if (disposal is null)
            {
                disposal = DisposeCoreAsync([.. active]);
                admissionWithdrawal = admission.CancelAsync();
            }
            return new(disposal);
        }
    }

    private Task admissionWithdrawal = Task.CompletedTask;

    private async Task DisposeCoreAsync(Task[] pending)
    {
        // Publish the shared disposal task before cancellation can reenter the owner.
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            Task callbacks;
            lock (sync) { callbacks = admissionWithdrawal; }
            try { await callbacks.ConfigureAwait(false); }
            finally { await lifetime.CancelAsync().ConfigureAwait(false); }
        }
        finally
        {
            await Task.WhenAll(pending).ConfigureAwait(false);
            try
            {
                try { if (sdk is not null) { await sdk.DisposeAsync().ConfigureAwait(false); } }
                finally
                {
                    try { sdkHttp?.Dispose(); }
                    finally { client.Dispose(); }
                }
            }
            finally
            {
                try { lease.Dispose(); }
                finally
                {
                    serial.Dispose();
                    admission.Dispose();
                    lifetime.Dispose();
                }
            }
        }
    }
}
