using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Copilot;

namespace Kora.Windows.Dependencies;

#pragma warning disable MCPSDK001 // Account setup is never allowed to perform inference or open an inference socket.
/// <summary>
/// The account-setup boundary. Current Copilot CLIs read service metadata and the model catalogue through this hook, so
/// only two kinds of read-only request are forwarded: an HTTPS GET of <c>/meta</c> or <c>/models</c> (optionally versioned
/// as <c>/v1/models</c> or with a trailing slash) on a Copilot API host, with no body, query, cookies or user info. Every
/// other request, including all inference, and every socket is refused; the refusal callback receives only the method,
/// host and the failed check (for a path, its route template with identifiers removed), never headers, query or body.
/// </summary>
internal sealed partial class CopilotSetupRequestHandler : CopilotRequestHandler
{
    internal const int MaximumResponseBytes = 4 * 1024 * 1024;
    private static readonly string[] ApiHosts =
        ["api.githubcopilot.com", "api.individual.githubcopilot.com", "api.business.githubcopilot.com", "api.enterprise.githubcopilot.com"];
    private readonly HttpClient http;
    private readonly Action<string, string, string>? refused;

    internal CopilotSetupRequestHandler(HttpClient http, Action<string, string, string>? refused = null) : base(http)
    {
        this.http = http;
        this.refused = refused;
    }

    protected override Task<HttpResponseMessage> SendRequestAsync(HttpRequestMessage request, CopilotRequestContext ctx) =>
        SendSetupAsync(request, ctx.Url, ctx.CancellationToken);

    protected override Task<CopilotWebSocketHandler> OpenWebSocketAsync(CopilotRequestContext ctx) =>
        Task.FromException<CopilotWebSocketHandler>(new NotSupportedException("Sockets are not admitted during account setup."));

    internal async Task<HttpResponseMessage> SendSetupAsync(HttpRequestMessage request, string url, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (RefusalOf(request, url) is { } reason)
        {
            refused?.Invoke(request.Method.Method,
                request.RequestUri is { IsAbsoluteUri: true } target ? target.Host : "(none)", reason);
            throw new NotSupportedException("Only the model list is admitted during account setup.");
        }
        using var outgoing = new HttpRequestMessage(HttpMethod.Get, request.RequestUri)
        {
            Version = HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
        foreach (var header in request.Headers) { outgoing.Headers.TryAddWithoutValidation(header.Key, header.Value); }
        outgoing.Headers.ConnectionClose = true;
        return await http.SendAsync(outgoing, HttpCompletionOption.ResponseContentRead, token).ConfigureAwait(false);
    }

    // Setup and inference share exact host names, not methods, paths or disclosure authority.
    internal static bool IsApiHost(string host) => ApiHosts.Contains(host, StringComparer.OrdinalIgnoreCase);

    /// <summary>Names the first failed check for a refused request, or null for an admitted metadata or catalogue read.</summary>
    internal static string? RefusalOf(HttpRequestMessage request, string url) =>
        request.Method != HttpMethod.Get ? "method"
        : request.RequestUri is not { IsAbsoluteUri: true } uri ? "uri"
        : !string.Equals(url, uri.AbsoluteUri, StringComparison.Ordinal) ? "url-mismatch"
        : !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) ? "scheme"
        : !uri.IsDefaultPort ? "port"
        : uri.UserInfo.Length != 0 ? "user-info"
        : uri.Query.Length != 0 || uri.Fragment.Length != 0 ? "query"
        : !IsApiHost(uri.Host) ? "host"
        : !CataloguePath().IsMatch(uri.AbsolutePath) ? "path " + RouteTemplate(uri.AbsolutePath)
        : request.Content is not (null or { Headers.ContentLength: 0 }) ? "body"
        : request.Headers.Contains("Cookie") || request.Headers.Contains("Proxy-Authorization") ? "credential-header"
        : !string.Equals(request.Headers.Authorization?.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(request.Headers.Authorization?.Parameter) ? "authorization"
        : null;

    /// <summary>
    /// The shape of a refused path for diagnostics: known API words and other plain words (letters, <c>_</c> and <c>-</c>
    /// only) are kept, and every segment with digits, dots or other characters becomes <c>{x}</c>, so identifiers such
    /// as model or account names never reach the log.
    /// </summary>
    internal static string RouteTemplate(string path)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var shown = segments.Take(8).Select(segment => KnownSegment().IsMatch(segment) || PlainWord().IsMatch(segment)
            ? segment.ToLowerInvariant() : "{x}");
        return "/" + string.Join('/', shown) + (segments.Length > 8 ? "/…" : path.EndsWith('/') && segments.Length > 0 ? "/" : "");
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z_\-]{0,23}\z", RegexOptions.CultureInvariant, 100)]
    private static partial Regex PlainWord();

    [GeneratedRegex(@"^(?:(?:/v[0-9]{1,2})?/models/?|/meta)\z", RegexOptions.CultureInvariant, 100)]
    private static partial Regex CataloguePath();

    [GeneratedRegex(@"^(?:v[0-9]{1,2}|models|model|session|sessions|policy|policies|catalog|catalogue|list|chat|completions|responses|agents|user|token)\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 100)]
    private static partial Regex KnownSegment();
}
#pragma warning restore MCPSDK001
