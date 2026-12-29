using System.Net;
using Kora.Core.Hosting;

namespace Kora.Windows.Dependencies;

internal sealed partial class CopilotFinalRequestHandler
{
    private readonly Func<CancellationToken, ValueTask<bool>>? startupCurrent;
    private readonly Lock startupGate = new();
    private readonly CopilotSdkTurnRuntime.CallbackDrain startup = new();
    private bool startupClosed;
    private bool inferenceReady;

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
        if (Denied || !live()) { throw Reject(); }
        Volatile.Write(ref inferenceReady, true);
    }

    private async Task<HttpResponseMessage> SendStartupAsync(HttpRequestMessage request, string? sdkSessionId,
        string? parentAgentId, string url, CancellationToken token)
    {
        IDisposable lease;
        lock (startupGate)
        {
            if (startupClosed || startupCurrent is null || Denied || !live()
                || provenance.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                || provenance.Request.InvocationId is not null || parentAgentId is not null
                || sdkSessionId is not null && !string.Equals(sdkSessionId, sessionId, StringComparison.Ordinal))
            { throw Reject(); }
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
            { throw Reject(); }

            // Use the owned client's service bearer, never the underlying GitHub sign-in token or arbitrary SDK headers.
            using var outgoing = new HttpRequestMessage(HttpMethod.Get, request.RequestUri)
            {
                Version = HttpVersion.Version11,
                VersionPolicy = HttpVersionPolicy.RequestVersionExact,
                Headers = { Authorization = request.Headers.Authorization, ConnectionClose = true },
            };
            if (!await startupCurrent(token).ConfigureAwait(false)) { throw Reject(); }
            Task<HttpResponseMessage> pending;
            lock (startupGate)
            {
                token.ThrowIfCancellationRequested();
                if (startupClosed || Denied || !live()) { throw Reject(); }
                pending = http.SendAsync(outgoing, HttpCompletionOption.ResponseHeadersRead, token);
            }
            response = await pending.ConfigureAwait(false);
            await response.Content.LoadIntoBufferAsync(CopilotSetupRequestHandler.MaximumResponseBytes, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!await startupCurrent(token).ConfigureAwait(false) || Denied || !live()) { throw Reject(); }
            token.ThrowIfCancellationRequested();
            completed = true;
            return response;
        }
        finally
        {
            if (!completed)
            {
                Interlocked.Exchange(ref denied, 1);
                response?.Dispose();
            }
        }
    }
}
