using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using Kora.Core.Mcp;

namespace Kora.Windows.Mcp;

/// <summary>
/// Sends OAuth traffic through one DNS-pinned handler per approved origin, rechecking host authority before
/// DNS resolution and handler creation, immediately before each send and after each response.
/// </summary>
internal sealed class McpOAuthHttp(Func<McpEndpoint, CancellationToken, Task<HttpMessageHandler>> createHandler,
    Func<CancellationToken, Task> validate, TimeProvider time) : IDisposable
{
    internal const int ResponseLimit = 64 * 1024;
    private static readonly TimeSpan RequestLimit = TimeSpan.FromSeconds(30);
    private readonly Dictionary<string, HttpClient> clients = new(StringComparer.Ordinal);

    internal async Task<McpOAuthResponse> SendAsync(HttpMethod method, Uri address, HttpContent? content, CancellationToken token)
    {
        using var request = new HttpRequestMessage(method, address)
        {
            Version = HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = content,
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.CacheControl = new CacheControlHeaderValue { NoStore = true };
        using var deadline = new CancellationTokenSource(RequestLimit, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try
        {
            await validate(linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            var client = await ClientForAsync(address, linked.Token).ConfigureAwait(false);
            await validate(linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token)
                .ConfigureAwait(false);
            var bytes = await ReadAsync(response, linked.Token).ConfigureAwait(false);
            await validate(linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            return Interpret(response, bytes);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !token.IsCancellationRequested)
        { throw McpOAuthFailure.ResponseTimedOut(); }
        catch (HttpRequestException)
        { throw McpOAuthFailure.Unreachable(); }
        catch (SocketException)
        { throw McpOAuthFailure.Unreachable(); }
    }

    public void Dispose()
    {
        foreach (var client in clients.Values) { client.Dispose(); }
        clients.Clear();
    }

    private async Task<HttpClient> ClientForAsync(Uri address, CancellationToken token)
    {
        var origin = address.GetLeftPart(UriPartial.Authority);
        if (clients.TryGetValue(origin, out var existing)) { return existing; }
        var handler = await createHandler(new McpEndpoint(new Uri(origin, UriKind.Absolute)), token).ConfigureAwait(false);
        var client = new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
        clients.Add(origin, client);
        return client;
    }

    private static async Task<byte[]> ReadAsync(HttpResponseMessage response, CancellationToken token)
    {
        if (response.Content.Headers.ContentLength is { } length && (length > ResponseLimit || length < 0))
        { throw new InvalidDataException("The sign-in service response is too large."); }
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var bytes = new byte[ResponseLimit + 1];
        var count = 0;
        while (count < bytes.Length)
        {
            var read = await stream.ReadAsync(bytes.AsMemory(count), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (read == 0) { break; }
            count += read;
        }
        if (count > ResponseLimit) { throw new InvalidDataException("The sign-in service response is too large."); }
        return bytes[..count];
    }

    private static McpOAuthResponse Interpret(HttpResponseMessage response, byte[] bytes)
    {
        if ((int)response.StatusCode is >= 300 and < 400 || response.Headers.Location is not null)
        { throw new InvalidDataException("The sign-in service tried to send Kora to another address."); }
        if (response.Content.Headers.ContentEncoding.Count != 0)
        { throw new InvalidDataException("The sign-in service response uses an unsupported encoding."); }
        var json = McpHttpConnection.IsUtf8Json(response.Content.Headers.ContentType);
        if ((int)response.StatusCode is >= 200 and < 300)
        {
            if (!json) { throw new InvalidDataException("The sign-in service didn't reply with JSON."); }
            return new(response.StatusCode, ParseObject(bytes));
        }
        if (!json || bytes.Length == 0) { return new(response.StatusCode, null); }
        try { return new(response.StatusCode, ParseObject(bytes)); }
        catch (InvalidDataException) { return new(response.StatusCode, null); }
    }

    private static JsonElement ParseObject(byte[] bytes)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            { throw new InvalidDataException("The sign-in service reply isn't a JSON object."); }
            return document.RootElement.Clone();
        }
        catch (JsonException)
        { throw McpOAuthFailure.InvalidJson(); }
    }
}
