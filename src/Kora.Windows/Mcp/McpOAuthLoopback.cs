using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Kora.Windows.Mcp;

/// <summary>
/// RFC 8252 loopback redirect receiver bound exclusively to 127.0.0.1 on an ephemeral port. It reads at most a
/// bounded number of bounded requests and accepts only the response carrying the exact unguessable state.
/// </summary>
internal sealed class McpOAuthLoopback : IMcpOAuthCallbackListener
{
    private const int MaximumConnections = 16;
    private const int MaximumRequestBytes = 8192;
    private const int MaximumQueryParameters = 32;
    private const string CallbackPath = "/callback";
    private const string Completed = "Kora received the sign-in response. Go back to Kora to check that sign-in finished. You can close this tab.";
    private const string NotCompleted = "Sign-in didn't finish. Go back to Kora to see what to do next.";
    private const string Unrelated = "This page isn't part of a Kora sign-in.";
    private static readonly TimeSpan ConnectionLimit = TimeSpan.FromSeconds(10);
    private readonly TcpListener listener;
    private readonly TimeProvider time;
    private readonly string host;

    private McpOAuthLoopback(TcpListener listener, TimeProvider time)
    {
        this.listener = listener;
        this.time = time;
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        host = string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{port}");
        RedirectUri = new($"http://{host}{CallbackPath}", UriKind.Absolute);
    }

    public Uri RedirectUri { get; }

    internal static McpOAuthLoopback Start(TimeProvider time)
    {
        var socket = new TcpListener(IPAddress.Loopback, 0) { ExclusiveAddressUse = true };
        try
        {
            socket.Start(MaximumConnections);
            return new(socket, time);
        }
        catch (SocketException)
        {
            socket.Dispose();
            throw McpOAuthFailure.CallbackUnavailable();
        }
    }

    public async Task<McpOAuthCallback> ReceiveAsync(string state, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrEmpty(state);
        for (var attempt = 0; attempt < MaximumConnections; attempt++)
        {
            token.ThrowIfCancellationRequested();
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false); }
            catch (SocketException) { throw McpOAuthFailure.CallbackStopped(); }
            using (client)
            {
                using var limit = new CancellationTokenSource(ConnectionLimit, time);
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
                try
                {
                    if (await HandleAsync(client.GetStream(), host, state, linked.Token).ConfigureAwait(false) is { } callback)
                    { return callback; }
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
                catch (IOException) { }
            }
        }
        throw new InvalidOperationException("The sign-in result didn't reach Kora. Start sign-in again.");
    }

    public void Dispose() => listener.Dispose();

    internal static async Task<McpOAuthCallback?> HandleAsync(Stream stream, string expectedHost,
        string state, CancellationToken token)
    {
        var buffer = new byte[MaximumRequestBytes];
        var count = 0;
        int end;
        while ((end = buffer.AsSpan(0, count).IndexOf("\r\n\r\n"u8)) < 0)
        {
            if (count == buffer.Length)
            {
                await WriteAsync(stream, "431 Request Header Fields Too Large", Unrelated, token).ConfigureAwait(false);
                return null;
            }
            var read = await stream.ReadAsync(buffer.AsMemory(count), token).ConfigureAwait(false);
            if (read == 0) { return null; }
            count += read;
        }
        var lines = Encoding.ASCII.GetString(buffer, 0, end).Split("\r\n");
        var line = lines[0].Split(' ');
        if (line.Length != 3 || !string.Equals(line[0], "GET", StringComparison.Ordinal)
            || !line[2].StartsWith("HTTP/1.", StringComparison.Ordinal) || !HasExpectedHost(lines, expectedHost))
        {
            await WriteAsync(stream, "400 Bad Request", Unrelated, token).ConfigureAwait(false);
            return null;
        }
        var target = line[1];
        var separator = target.IndexOf('?', StringComparison.Ordinal);
        var path = separator < 0 ? target : target[..separator];
        if (!string.Equals(path, CallbackPath, StringComparison.Ordinal))
        {
            await WriteAsync(stream, "404 Not Found", Unrelated, token).ConfigureAwait(false);
            return null;
        }
        var query = separator < 0 ? null : ParseQuery(target[(separator + 1)..]);
        if (query is null || !query.TryGetValue("state", out var received) || !Matches(received, state))
        {
            await WriteAsync(stream, "400 Bad Request", Unrelated, token).ConfigureAwait(false);
            return null;
        }
        query.TryGetValue("iss", out var issuer);
        if (query.TryGetValue("error", out var error) || !query.TryGetValue("code", out var code))
        {
            await WriteAsync(stream, "200 OK", NotCompleted, token).ConfigureAwait(false);
            return new(null, error ?? "invalid_request", issuer);
        }
        await WriteAsync(stream, "200 OK", Completed, token).ConfigureAwait(false);
        return new(code, null, issuer);
    }

    /// <summary>Requires exactly one Host header naming the literal loopback authority, rejecting DNS-rebinding names.</summary>
    private static bool HasExpectedHost(string[] lines, string expectedHost)
    {
        string? found = null;
        foreach (var header in lines.AsSpan(1))
        {
            var colon = header.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0) { return false; }
            if (!string.Equals(header[..colon], "Host", StringComparison.OrdinalIgnoreCase)) { continue; }
            if (found is not null) { return false; }
            found = header[(colon + 1)..].Trim(' ', '\t');
        }
        return string.Equals(found, expectedHost, StringComparison.Ordinal);
    }

    private static Dictionary<string, string>? ParseQuery(string query)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var pairs = query.Split('&');
        if (pairs.Length > MaximumQueryParameters) { return null; }
        foreach (var pair in pairs)
        {
            if (pair.Length == 0) { continue; }
            var equals = pair.IndexOf('=', StringComparison.Ordinal);
            var name = Decode(equals < 0 ? pair : pair[..equals]);
            var value = equals < 0 ? string.Empty : Decode(pair[(equals + 1)..]);
            if (!values.TryAdd(name, value)) { return null; }
        }
        return values;

        static string Decode(string text) => Uri.UnescapeDataString(text.Replace('+', ' '));
    }

    private static bool Matches(string received, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(received), Encoding.UTF8.GetBytes(expected));

    private static async Task WriteAsync(Stream stream, string status, string message, CancellationToken token)
    {
        var body = Encoding.UTF8.GetBytes(
            $"<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><title>Kora sign-in</title><p>{message}</p></html>");
        var head = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture,
            $"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'\r\nConnection: close\r\n\r\n"));
        await stream.WriteAsync(head, token).ConfigureAwait(false);
        await stream.WriteAsync(body, token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }
}
