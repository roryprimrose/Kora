using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using Kora.Core.Hosting;

namespace Kora.Windows.Dependencies;

internal sealed partial class CopilotFinalRequestHandler
{
    private readonly Func<CancellationToken, ValueTask<bool>>? startupCurrent;
    internal Action<HttpStatusCode>? StartupFailure { get; init; }
    private readonly Lock startupGate = new();
    private readonly CopilotSdkTurnRuntime.CallbackDrain startup = new();
    private bool startupClosed;
    private bool inferenceReady;

    // The catalogue is client-specific. Keep the verified runtime's own product identity, not
    // arbitrary SDK headers, extra products, comments, request IDs or session metadata.
    private static void CopyCatalogueIdentity(HttpRequestHeaders source, HttpRequestHeaders destination)
    {
        if (source.UserAgent.FirstOrDefault()?.Product is { } product && IsCatalogueProduct(product.ToString()))
        { destination.UserAgent.Add(new ProductInfoHeaderValue(product)); }
        foreach (var name in new[] { "Copilot-Integration-Id", "X-GitHub-Api-Version", "Editor-Version", "Editor-Plugin-Version" })
        {
            if (!source.NonValidated.TryGetValues(name, out var values) || values.Count != 1) { continue; }
            var value = values.ToString();
            var keep = name switch
            {
                "Copilot-Integration-Id" => value is "copilot-sdk" or "copilot-developer-cli",
                "X-GitHub-Api-Version" => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out _),
                _ => IsCatalogueProduct(value),
            };
            if (keep) { destination.Add(name, value); }
        }
    }

    private static bool IsCatalogueProduct(string value) => value.All(char.IsAscii) && CatalogueProduct().IsMatch(value);

    [GeneratedRegex(@"\A(?:github-?)?copilot(?:-?cli|-?sdk)?/[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 100)]
    private static partial Regex CatalogueProduct();

    internal Task CloseStartupAsync()
    {
        lock (startupGate)
        {
            startupClosed = true;
            return startup.Close();
        }
    }

    internal async Task FinishStartupAsync()
    {
        await CloseStartupAsync().ConfigureAwait(false);
        turnToken.ThrowIfCancellationRequested();
        if (Denied || !live()) { throw Reject(Refusal.Startup); }
        Volatile.Write(ref inferenceReady, true);
    }

    private async Task<HttpResponseMessage> SendStartupAsync(HttpRequestMessage request, string? sdkSessionId,
        string? parentAgentId, string url, CancellationToken token)
    {
        IDisposable lease;
        lock (startupGate)
        {
            if (startupClosed) { throw Reject(Refusal.LateRead); }
            if (startupCurrent is null || Denied || !live()
                || provenance.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                || provenance.Request.InvocationId is not null || parentAgentId is not null
                || sdkSessionId is not null && !string.Equals(sdkSessionId, sessionId, StringComparison.Ordinal))
            { throw Reject(Refusal.Startup); }
            lease = startup.Enter();
        }
        using var read = lease;
        var completed = false;
        HttpResponseMessage? response = null;
        try
        {
            if (CopilotSetupRequestHandler.RefusalOf(request, url) is not null
                || request.Headers.Contains("X-Api-Key")
                || request.Headers.Host is { } host && !string.Equals(host, request.RequestUri!.Host, StringComparison.OrdinalIgnoreCase))
            { throw Reject(Refusal.Startup); }

            // Use the owned client's service bearer, never the underlying GitHub sign-in token.
            using var outgoing = new HttpRequestMessage(HttpMethod.Get, request.RequestUri)
            {
                Version = HttpVersion.Version11,
                VersionPolicy = HttpVersionPolicy.RequestVersionExact,
                Headers = { Authorization = request.Headers.Authorization, ConnectionClose = true },
            };
            CopyCatalogueIdentity(request.Headers, outgoing.Headers);
            if (!await startupCurrent(token).ConfigureAwait(false)) { throw Reject(Refusal.Startup); }
            Task<HttpResponseMessage> pending;
            lock (startupGate)
            {
                token.ThrowIfCancellationRequested();
                if (startupClosed || Denied || !live()) { throw Reject(Refusal.Startup); }
                pending = http.SendAsync(outgoing, HttpCompletionOption.ResponseHeadersRead, token);
            }
            response = await pending.ConfigureAwait(false);
            await response.Content.LoadIntoBufferAsync(CopilotSetupRequestHandler.MaximumResponseBytes, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!await startupCurrent(token).ConfigureAwait(false) || Denied || !live()) { throw Reject(Refusal.Startup); }
            token.ThrowIfCancellationRequested();
            if (!response.IsSuccessStatusCode) { StartupFailure?.Invoke(response.StatusCode); }
            completed = true;
            return response;
        }
        finally
        {
            if (!completed)
            {
                Interlocked.CompareExchange(ref firstRefusal, (int)Refusal.Startup, 0);
                response?.Dispose();
            }
        }
    }
}
