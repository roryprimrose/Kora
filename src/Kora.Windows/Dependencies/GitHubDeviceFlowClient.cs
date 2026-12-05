using System.Net.Http.Headers;
using System.Text.Json;

namespace Kora.Windows.Dependencies;

/// <summary>
/// GitHub App user-token device flow and refresh against the two fixed github.com endpoints
/// (https://docs.github.com/en/apps/creating-github-apps/authenticating-with-a-github-app/generating-a-user-access-token-for-a-github-app#using-the-device-flow-to-generate-a-user-access-token).
/// Device-flow tokens refresh without a client secret, so no secret exists anywhere in Kora.
/// </summary>
internal sealed class GitHubDeviceFlowClient(GitHubAppClientId client, TimeProvider time, Func<HttpClient> create)
{
    private const int MaximumResponseBytes = 16384;
    private static readonly Uri CodeEndpoint = new("https://github.com/login/device/code");
    private static readonly Uri TokenEndpoint = new("https://github.com/login/oauth/access_token");
    private static readonly Uri Verification = new("https://github.com/login/device");
    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false, MaxDepth = 4 };

    internal static HttpClient CreateHttpClient() => new(new SocketsHttpHandler
    { AllowAutoRedirect = false, UseCookies = false, UseProxy = false, ActivityHeadersPropagator = null })
    { Timeout = TimeSpan.FromSeconds(30) };

    internal enum PollStatus { Pending, SlowDown, Expired, Denied, Authorized }

    internal sealed record PollResult(PollStatus Status, UserToken? Token = null);

    /// <summary>A GitHub user access token and its optional rotation material.</summary>
    internal sealed class UserToken(string accessToken, DateTimeOffset? expiresAt, string? refreshToken, DateTimeOffset? refreshExpiresAt)
    {
        internal string AccessToken { get; } = accessToken;
        internal DateTimeOffset? ExpiresAt { get; } = expiresAt;
        internal string? RefreshToken { get; } = refreshToken;
        internal DateTimeOffset? RefreshExpiresAt { get; } = refreshExpiresAt;
        public override string ToString() => nameof(UserToken);
    }

    internal async Task<CopilotSignInCode> RequestCodeAsync(CancellationToken token)
    {
        using var json = await PostAsync(CodeEndpoint, [new("client_id", client.Value)], token).ConfigureAwait(false);
        var root = json.RootElement;
        var device = Text(root, "device_code", 256);
        var user = Text(root, "user_code", 32);
        var uri = Text(root, "verification_uri", 256);
        var expires = Seconds(root, "expires_in", 60, 3600);
        var interval = root.TryGetProperty("interval", out _) ? Seconds(root, "interval", 1, 60) : 5;
        if (!string.Equals(uri, Verification.AbsoluteUri, StringComparison.Ordinal))
        { throw new InvalidDataException("GitHub returned an unexpected device verification address."); }
        return new(user, Verification, time.GetUtcNow().AddSeconds(expires), TimeSpan.FromSeconds(interval), device);
    }

    internal async Task<PollResult> PollAsync(CopilotSignInCode code, CancellationToken token)
    {
        using var json = await PostAsync(TokenEndpoint, [new("client_id", client.Value), new("device_code", code.DeviceCode),
            new("grant_type", "urn:ietf:params:oauth:grant-type:device_code")], token).ConfigureAwait(false);
        var root = json.RootElement;
        if (root.TryGetProperty("error", out var error))
        {
            return error.GetString() switch
            {
                "authorization_pending" => new(PollStatus.Pending),
                "slow_down" => new(PollStatus.SlowDown),
                "expired_token" or "token_expired" => new(PollStatus.Expired),
                "access_denied" => new(PollStatus.Denied),
                _ => throw new InvalidDataException("GitHub refused device sign-in for this app registration."),
            };
        }
        return new(PollStatus.Authorized, ReadToken(root));
    }

    /// <summary>Rotates the token pair; returns <see langword="null"/> when GitHub definitively rejects the refresh token.</summary>
    internal async Task<UserToken?> RefreshAsync(string refreshToken, CancellationToken token)
    {
        using var json = await PostAsync(TokenEndpoint, [new("client_id", client.Value), new("grant_type", "refresh_token"),
            new("refresh_token", refreshToken)], token).ConfigureAwait(false);
        var root = json.RootElement;
        if (root.TryGetProperty("error", out var error))
        {
            return error.GetString() is "bad_refresh_token" or "invalid_grant" ? null
                : throw new InvalidDataException("GitHub refused to refresh the Copilot sign-in for this app registration.");
        }
        return ReadToken(root);
    }

    private UserToken ReadToken(JsonElement root)
    {
        var access = Text(root, "access_token", 1024);
        if (!access.StartsWith("ghu_", StringComparison.Ordinal) && !access.StartsWith("gho_", StringComparison.Ordinal)
            || !string.Equals(Text(root, "token_type", 32), "bearer", StringComparison.OrdinalIgnoreCase))
        { throw new InvalidDataException("GitHub returned a token type Copilot does not accept."); }
        var now = time.GetUtcNow();
        DateTimeOffset? expires = root.TryGetProperty("expires_in", out _) ? now.AddSeconds(Seconds(root, "expires_in", 60, 31_536_000)) : null;
        string? refresh = null;
        DateTimeOffset? refreshExpires = null;
        if (root.TryGetProperty("refresh_token", out _))
        {
            refresh = Text(root, "refresh_token", 1024);
            if (!refresh.StartsWith("ghr_", StringComparison.Ordinal) || expires is null)
            { throw new InvalidDataException("GitHub returned an incomplete refresh token."); }
            refreshExpires = now.AddSeconds(Seconds(root, "refresh_token_expires_in", 60, 63_072_000));
        }
        return new(access, expires, refresh, refreshExpires);
    }

    private async Task<JsonDocument> PostAsync(Uri endpoint, IEnumerable<KeyValuePair<string, string>> form, CancellationToken token)
    {
        using var http = create();
        if (http.DefaultRequestHeaders.Any()) { throw new InvalidDataException("Ambient HTTP headers cannot enter GitHub sign-in."); }
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new FormUrlEncodedContent(form) };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Kora", null));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        { throw new HttpRequestException("GitHub sign-in did not return a successful response.", null, response.StatusCode); }
        if (response.Content.Headers.ContentLength > MaximumResponseBytes)
        { throw new InvalidDataException("GitHub sign-in response exceeds its bound."); }
        await response.Content.LoadIntoBufferAsync(MaximumResponseBytes, token).ConfigureAwait(false);
        var bytes = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
        try
        {
            var document = JsonDocument.Parse(bytes, Strict);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                document.Dispose();
                throw new InvalidDataException("GitHub sign-in response is not an object.");
            }
            return document;
        }
        catch (JsonException exception) { throw new InvalidDataException("GitHub sign-in response is malformed.", exception); }
    }

    private static string Text(JsonElement root, string name, int maximum) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            && value.GetString() is { Length: > 0 } text && text.Length <= maximum && text.All(character => character is >= '!' and <= '~')
            ? text : throw new InvalidDataException("GitHub sign-in response field " + name + " is missing or malformed.");

    private static int Seconds(JsonElement root, string name, int minimum, int maximum) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var seconds)
            && seconds >= minimum && seconds <= maximum
            ? seconds : throw new InvalidDataException("GitHub sign-in response field " + name + " is missing or out of range.");
}
