using System.Buffers;
using System.Buffers.Text;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kora.Core.Mcp;

namespace Kora.Windows.Mcp;

/// <summary>
/// MCP 2025-11-25 authorization for a public native client: RFC 9728 resource discovery, RFC 8414/OIDC issuer
/// discovery, a reviewed pre-registered client ID or RFC 7591 registration, PKCE S256 authorization code with an
/// RFC 8252 loopback redirect, RFC 8707 resource binding and refresh-token renewal.
/// </summary>
/// <remarks>
/// The review is presented after same-origin resource metadata is read from the approved endpoint and before any
/// issuer, registration or browser traffic. Issuer endpoints must share the issuer's origin. Every request uses a
/// DNS-pinned handler and host authority is rechecked before each send, after each response and before the browser.
/// </remarks>
internal sealed class McpOAuthClient : IMcpOAuthClient
{
    private static readonly TimeSpan SignInLimit = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan RefreshLimit = TimeSpan.FromMinutes(1);
    // RFC 6749 makes expires_in optional; without it Kora renews conservatively rather than trusting the token indefinitely.
    private static readonly TimeSpan AssumedLifetime = TimeSpan.FromHours(1);
    private const long MaximumLifetimeSeconds = 366L * 24 * 60 * 60;
    private const int MaximumCodeLength = 4096;

    private readonly Func<McpEndpoint, CancellationToken, Task<HttpMessageHandler>> createHandler;
    private readonly Func<Uri, CancellationToken, Task> openBrowser;
    private readonly Func<IMcpOAuthCallbackListener> listen;
    private readonly TimeProvider time;

    public McpOAuthClient() : this(WindowsMcpConnectionBroker.CreatePinnedHandlerAsync, OpenSystemBrowserAsync,
        () => McpOAuthLoopback.Start(TimeProvider.System), TimeProvider.System) { }

    internal McpOAuthClient(Func<McpEndpoint, CancellationToken, Task<HttpMessageHandler>> createHandler,
        Func<Uri, CancellationToken, Task> openBrowser, Func<IMcpOAuthCallbackListener> listen, TimeProvider time)
    {
        this.createHandler = createHandler;
        this.openBrowser = openBrowser;
        this.listen = listen;
        this.time = time;
    }

    public async Task<McpOAuthTokens> SignInAsync(McpEndpoint endpoint, string? challenge, McpAccessPresenter present,
        Func<CancellationToken, Task> validate, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(present);
        ArgumentNullException.ThrowIfNull(validate);
        token.ThrowIfCancellationRequested();
        var parsed = McpOAuthChallenge.Parse(challenge, endpoint);
        using var deadline = new CancellationTokenSource(SignInLimit, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var current = linked.Token;
        try
        {
            using var http = new McpOAuthHttp(createHandler, validate, time);
            var resource = await DiscoverResourceAsync(http, endpoint, parsed.ResourceMetadata, current).ConfigureAwait(false);
            var scopes = parsed.Scope ?? resource.Scopes;
            var choice = await present(new McpAccessReview(endpoint, resource.Issuer, scopes), current).ConfigureAwait(false)
                ?? throw new OperationCanceledException("Sign-in was cancelled.");
            current.ThrowIfCancellationRequested();
            var clientId = choice.Length == 0 ? null : RequireClientId(choice);
            var server = await DiscoverIssuerAsync(http, resource.Issuer, current).ConfigureAwait(false);
            using var listener = listen();
            var redirect = listener.RedirectUri.AbsoluteUri;
            clientId ??= await RegisterAsync(http, server, redirect, scopes, current).ConfigureAwait(false);
            var verifier = RandomValue();
            var state = RandomValue();
            var authorization = AuthorizationUri(server, clientId, redirect, verifier, state, Resource(endpoint), scopes);
            await validate(current).ConfigureAwait(false);
            current.ThrowIfCancellationRequested();
            await openBrowser(authorization, current).ConfigureAwait(false);
            var callback = await listener.ReceiveAsync(state, current).ConfigureAwait(false);
            await validate(current).ConfigureAwait(false);
            var code = RequireCode(callback, server);
            var response = await http.SendAsync(HttpMethod.Post, server.TokenEndpoint, new FormUrlEncodedContent(
            [
                new("grant_type", "authorization_code"),
                new("code", code),
                new("redirect_uri", redirect),
                new("client_id", clientId),
                new("code_verifier", verifier),
                new("resource", Resource(endpoint)),
            ]), current).ConfigureAwait(false);
            var tokens = ReadTokens(response, refresh: false, previousRefreshToken: null);
            return new(tokens.Access, tokens.Refresh, tokens.ExpiresAt, clientId, resource.Issuer, server.TokenEndpoint);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !token.IsCancellationRequested)
        { throw McpOAuthFailure.SignInTimedOut(); }
    }

    public async Task<McpOAuthTokens> RefreshAsync(McpEndpoint endpoint, McpOAuthTokens previous,
        Func<CancellationToken, Task> validate, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(validate);
        token.ThrowIfCancellationRequested();
        if (previous.RefreshToken is not { } refreshToken)
        { throw new InvalidOperationException("The saved sign-in can't be renewed. Sign in again."); }
        var issuer = McpOAuthValidation.HttpsAddress(previous.Issuer.OriginalString);
        var tokenEndpoint = McpOAuthValidation.HttpsAddress(previous.TokenEndpoint.OriginalString);
        if (!McpOAuthValidation.SameOrigin(issuer, tokenEndpoint)
            || !McpOAuthValidation.IsVisibleAscii(previous.ClientId, McpOAuthValidation.MaximumClientIdLength)
            || !McpOAuthValidation.IsVisibleAscii(refreshToken, McpOAuthValidation.MaximumCredentialLength))
        { throw new InvalidDataException("The saved sign-in details aren't valid. Sign in again."); }
        using var deadline = new CancellationTokenSource(RefreshLimit, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try
        {
            using var http = new McpOAuthHttp(createHandler, validate, time);
            var response = await http.SendAsync(HttpMethod.Post, tokenEndpoint, new FormUrlEncodedContent(
            [
                new("grant_type", "refresh_token"),
                new("refresh_token", refreshToken),
                new("client_id", previous.ClientId),
                new("resource", Resource(endpoint)),
            ]), linked.Token).ConfigureAwait(false);
            var tokens = ReadTokens(response, refresh: true, refreshToken);
            return new(tokens.Access, tokens.Refresh, tokens.ExpiresAt, previous.ClientId, previous.Issuer, previous.TokenEndpoint);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !token.IsCancellationRequested)
        { throw McpOAuthFailure.RefreshTimedOut(); }
    }

    /// <summary>The RFC 8707 resource: the exact endpoint, without a trailing slash for a root path.</summary>
    internal static string Resource(McpEndpoint endpoint) =>
        string.Equals(endpoint.Address.AbsolutePath, "/", StringComparison.Ordinal)
        ? endpoint.Address.GetLeftPart(UriPartial.Authority)
        : endpoint.Address.GetLeftPart(UriPartial.Path);

    private sealed record ResourceMetadata(Uri Issuer, string? Scopes);

    private sealed record IssuerMetadata(string Issuer, Uri Authorization, Uri TokenEndpoint, Uri? Registration, bool ReturnsIssuer);

    private static async Task<ResourceMetadata> DiscoverResourceAsync(McpOAuthHttp http, McpEndpoint endpoint, Uri? declared,
        CancellationToken token)
    {
        Uri[] candidates;
        if (declared is not null) { candidates = [declared]; }
        else
        {
            var origin = endpoint.Address.GetLeftPart(UriPartial.Authority);
            var path = endpoint.Address.AbsolutePath.TrimEnd('/');
            var root = new Uri(origin + "/.well-known/oauth-protected-resource", UriKind.Absolute);
            candidates = path.Length == 0 ? [root] : [new Uri(origin + "/.well-known/oauth-protected-resource" + path, UriKind.Absolute), root];
        }
        foreach (var candidate in candidates)
        {
            var response = await http.SendAsync(HttpMethod.Get, candidate, null, token).ConfigureAwait(false);
            if (response.IsSuccess) { return ReadResource(response.Body!.Value, endpoint); }
            if ((int)response.Status >= 500) { throw new IOException("The MCP server couldn't provide its sign-in details right now."); }
        }
        throw new InvalidOperationException("This MCP server doesn't publish sign-in details that Kora can use.");
    }

    private static ResourceMetadata ReadResource(JsonElement body, McpEndpoint endpoint)
    {
        var resource = McpOAuthValidation.HttpsAddress(McpOAuthValidation.RequiredString(body, "resource"));
        if (!McpOAuthValidation.SameResource(resource, endpoint.Address))
        { throw new InvalidDataException("The MCP server's sign-in details are for a different address."); }
        var servers = McpOAuthValidation.OptionalStrings(body, "authorization_servers");
        if (servers is not { Length: > 0 })
        { throw new InvalidDataException("The MCP server's sign-in details don't name a sign-in service."); }
        var issuer = McpOAuthValidation.HttpsAddress(servers[0]);
        _ = new McpEndpoint(new Uri(issuer.GetLeftPart(UriPartial.Authority), UriKind.Absolute));
        var supported = McpOAuthValidation.OptionalStrings(body, "scopes_supported");
        var scopes = supported is { Length: > 0 } ? McpOAuthValidation.Scope(string.Join(' ', supported)) : null;
        return new(issuer, scopes);
    }

    private static async Task<IssuerMetadata> DiscoverIssuerAsync(McpOAuthHttp http, Uri issuer, CancellationToken token)
    {
        var origin = issuer.GetLeftPart(UriPartial.Authority);
        var path = issuer.AbsolutePath.TrimEnd('/');
        Uri[] candidates = path.Length == 0
            ?
            [
                new(origin + "/.well-known/oauth-authorization-server", UriKind.Absolute),
                new(origin + "/.well-known/openid-configuration", UriKind.Absolute),
            ]
            :
            [
                new(origin + "/.well-known/oauth-authorization-server" + path, UriKind.Absolute),
                new(origin + "/.well-known/openid-configuration" + path, UriKind.Absolute),
                new(origin + path + "/.well-known/openid-configuration", UriKind.Absolute),
            ];
        foreach (var candidate in candidates)
        {
            var response = await http.SendAsync(HttpMethod.Get, candidate, null, token).ConfigureAwait(false);
            if (response.IsSuccess) { return ReadIssuer(response.Body!.Value, issuer); }
            if ((int)response.Status >= 500) { throw new IOException("The sign-in service couldn't provide its details right now."); }
        }
        throw new InvalidOperationException("The sign-in service doesn't publish details that Kora can use.");
    }

    private static IssuerMetadata ReadIssuer(JsonElement body, Uri issuer)
    {
        var declared = McpOAuthValidation.RequiredString(body, "issuer");
        if (!string.Equals(McpOAuthValidation.HttpsAddress(declared).AbsoluteUri, issuer.AbsoluteUri, StringComparison.Ordinal))
        { throw new InvalidDataException("The sign-in service's details are for a different service."); }
        var authorization = SameOriginEndpoint(McpOAuthValidation.RequiredString(body, "authorization_endpoint"), issuer);
        var tokenEndpoint = SameOriginEndpoint(McpOAuthValidation.RequiredString(body, "token_endpoint"), issuer);
        var registration = McpOAuthValidation.OptionalString(body, "registration_endpoint") is { } text
            ? SameOriginEndpoint(text, issuer) : null;
        if (McpOAuthValidation.OptionalStrings(body, "code_challenge_methods_supported") is not { } methods
            || !methods.Contains("S256", StringComparer.Ordinal))
        { throw new InvalidOperationException("The sign-in service doesn't support the secure sign-in method Kora requires."); }
        var responses = McpOAuthValidation.OptionalStrings(body, "response_types_supported");
        var grants = McpOAuthValidation.OptionalStrings(body, "grant_types_supported");
        if ((responses is not null && !responses.Contains("code", StringComparer.Ordinal))
            || (grants is not null && !grants.Contains("authorization_code", StringComparer.Ordinal)))
        { throw new InvalidOperationException("The sign-in service doesn't support browser sign-in for apps like Kora."); }
        return new(declared, authorization, tokenEndpoint, registration,
            McpOAuthValidation.OptionalBoolean(body, "authorization_response_iss_parameter_supported"));
    }

    private static Uri SameOriginEndpoint(string text, Uri issuer)
    {
        var address = McpOAuthValidation.HttpsAddress(text);
        if (!McpOAuthValidation.SameOrigin(address, issuer))
        { throw new InvalidDataException("The sign-in service uses addresses on a different site, which Kora doesn't allow."); }
        return address;
    }

    private static async Task<string> RegisterAsync(McpOAuthHttp http, IssuerMetadata server, string redirect, string? scopes,
        CancellationToken token)
    {
        if (server.Registration is null)
        {
            throw new InvalidOperationException(
                "This sign-in service needs a client ID from its owner. Start sign-in again and enter the client ID.");
        }
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("client_name", "Kora");
            writer.WriteStartArray("redirect_uris");
            writer.WriteStringValue(redirect);
            writer.WriteEndArray();
            writer.WriteStartArray("grant_types");
            writer.WriteStringValue("authorization_code");
            writer.WriteStringValue("refresh_token");
            writer.WriteEndArray();
            writer.WriteStartArray("response_types");
            writer.WriteStringValue("code");
            writer.WriteEndArray();
            writer.WriteString("token_endpoint_auth_method", "none");
            if (scopes is not null) { writer.WriteString("scope", scopes); }
            writer.WriteEndObject();
        }
        var content = new ByteArrayContent(buffer.WrittenSpan.ToArray());
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var response = await http.SendAsync(HttpMethod.Post, server.Registration, content, token).ConfigureAwait(false);
        if (!response.IsSuccess)
        {
            if ((int)response.Status >= 500) { throw new IOException("The sign-in service couldn't register Kora right now."); }
            throw new InvalidOperationException(
                "The sign-in service wouldn't register Kora. Ask the service owner for a client ID, then start sign-in again.");
        }
        var body = response.Body!.Value;
        var method = McpOAuthValidation.OptionalString(body, "token_endpoint_auth_method");
        if ((method is not null && !string.Equals(method, "none", StringComparison.Ordinal))
            || McpOAuthValidation.OptionalString(body, "client_secret") is not null)
        { throw new InvalidOperationException("The sign-in service registered Kora in a way Kora can't use safely."); }
        return RequireClientId(McpOAuthValidation.RequiredString(body, "client_id"));
    }

    private static Uri AuthorizationUri(IssuerMetadata server, string clientId, string redirect, string verifier, string state,
        string resource, string? scopes)
    {
        var challenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        List<KeyValuePair<string, string>> parameters =
        [
            new("response_type", "code"),
            new("client_id", clientId),
            new("redirect_uri", redirect),
            new("code_challenge", challenge),
            new("code_challenge_method", "S256"),
            new("state", state),
            new("resource", resource),
        ];
        if (scopes is not null) { parameters.Add(new("scope", scopes)); }
        var query = string.Join('&', parameters.Select(pair => Uri.EscapeDataString(pair.Key) + "=" + Uri.EscapeDataString(pair.Value)));
        return new UriBuilder(server.Authorization) { Query = query }.Uri;
    }

    private static string RequireCode(McpOAuthCallback callback, IssuerMetadata server)
    {
        if (callback.Issuer is not null ? !string.Equals(callback.Issuer, server.Issuer, StringComparison.Ordinal) : server.ReturnsIssuer)
        { throw new InvalidDataException("The sign-in result came from a different sign-in service."); }
        if (callback.Error is { } error)
        {
            throw new InvalidOperationException(string.Equals(error, "access_denied", StringComparison.Ordinal)
                ? "Sign-in was declined on the sign-in page."
                : "The sign-in service didn't finish the sign-in. Start sign-in again.");
        }
        if (callback.Code is not { } code || !McpOAuthValidation.IsVisibleAscii(code, MaximumCodeLength))
        { throw new InvalidDataException("The sign-in result isn't in a valid format."); }
        return code;
    }

    private (string Access, string? Refresh, DateTimeOffset ExpiresAt) ReadTokens(McpOAuthResponse response, bool refresh,
        string? previousRefreshToken)
    {
        if (!response.IsSuccess)
        {
            if ((int)response.Status >= 500) { throw new IOException("The sign-in service couldn't issue access right now."); }
            var error = response.Body is { } body ? ErrorCode(body) : null;
            throw new InvalidOperationException(string.Equals(error, "invalid_grant", StringComparison.Ordinal)
                ? refresh ? "The saved sign-in is no longer valid. Sign in again." : "The sign-in code was rejected. Start sign-in again."
                : "The sign-in service refused to give Kora access.");
        }
        var result = response.Body!.Value;
        var access = McpOAuthValidation.RequiredString(result, "access_token");
        if (!McpOAuthValidation.IsBearerCredential(access)
            || !string.Equals(McpOAuthValidation.RequiredString(result, "token_type"), "Bearer", StringComparison.OrdinalIgnoreCase))
        { throw new InvalidDataException("The sign-in service returned access in a format Kora can't use."); }
        var renewal = McpOAuthValidation.OptionalString(result, "refresh_token");
        if (renewal is not null && !McpOAuthValidation.IsVisibleAscii(renewal, McpOAuthValidation.MaximumCredentialLength))
        { throw new InvalidDataException("The sign-in service returned renewal details in a format Kora can't use."); }
        var lifetime = Lifetime(result);
        return (access, renewal ?? previousRefreshToken, time.GetUtcNow() + lifetime);
    }

    private static string? ErrorCode(JsonElement body)
    {
        try { return McpOAuthValidation.OptionalString(body, "error"); }
        catch (InvalidDataException) { return null; }
    }

    private static TimeSpan Lifetime(JsonElement result)
    {
        if (!result.TryGetProperty("expires_in", out var value) || value.ValueKind == JsonValueKind.Null) { return AssumedLifetime; }
        long seconds = 0;
        var valid = (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out seconds))
            || (value.ValueKind == JsonValueKind.String
            && long.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out seconds));
        if (!valid || seconds is < 1 or > MaximumLifetimeSeconds)
        { throw new InvalidDataException("The sign-in service returned an access lifetime Kora can't use."); }
        return TimeSpan.FromSeconds(seconds);
    }

    private static string RequireClientId(string value) =>
        McpOAuthValidation.IsVisibleAscii(value, McpOAuthValidation.MaximumClientIdLength)
            ? value
            : throw new InvalidDataException("The client ID can only use letters, numbers and visible symbols, without spaces.");

    private static string RandomValue() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    private static Task OpenSystemBrowserAsync(Uri address, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
        { throw new InvalidOperationException("Kora only opens secure sign-in pages."); }
        try
        {
            using var process = Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Win32Exception)
        { throw McpOAuthFailure.BrowserUnavailable(); }
        return Task.CompletedTask;
    }
}
