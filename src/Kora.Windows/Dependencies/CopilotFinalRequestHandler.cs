using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Copilot;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Providers;
using Kora.Core.Screen;

namespace Kora.Windows.Dependencies;

#pragma warning disable MCPSDK001 // The pinned SDK's only final-request boundary; no hook-only or native transport fallback is permitted.
internal sealed partial class CopilotFinalRequestHandler : CopilotRequestHandler
{
    private readonly HttpClient http;
    private readonly ModelTurnProvenance provenance;
    private readonly ProviderProfileTuple profile;
    private readonly string sessionId;
    private readonly Func<bool> live;
    private readonly Func<CopilotTransmission, ModelDispatchTiming.CopilotHandlerEntry?, CancellationToken, ValueTask<bool>> admit;
    private ModelDispatchTiming.CopilotSend? firstSend;
    private readonly CancellationToken turnToken;
    private readonly Func<Uri, HttpResponseMessage, CancellationToken, Task>? observeResponse;
    private readonly Lock imageGate = new();
    private readonly List<byte[]> deliveredImages = [];
    internal enum Refusal
    {
        None, Startup, LateRead, WebSocket, NotReady, Retired, MissingSession, ForeignSession, Subagent,
        Method, UrlMismatch, Scheme, Port, UserInfo, Query, Fragment, Host, Path, HostHeader, CredentialHeader,
        MissingBearer, MissingContent, BodyLimit, BodyBuffer, InvalidJson, ModelMismatch, Review,
    }

    private int firstRefusal;
    private int successfulTransmission;
    private int modelCalls;
    internal Refusal FirstRefusal => (Refusal)Volatile.Read(ref firstRefusal);
    internal bool Denied => FirstRefusal != Refusal.None;
    internal bool HasSuccessfulTransmission => Volatile.Read(ref successfulTransmission) != 0;
    internal int ModelCalls => Volatile.Read(ref modelCalls);
    internal enum ResponseStage { AwaitingHeaders, Buffering, HttpError, Validating, Accepted }
    internal ResponseStage FirstResponseStage { get; private set; }
    internal int? FirstStatusCode { get; private set; }

    internal CopilotFinalRequestHandler(HttpClient http, ModelTurnProvenance provenance, ProviderProfileTuple profile,
        string sessionId, Func<bool> live,
        Func<CopilotTransmission, ModelDispatchTiming.CopilotHandlerEntry?, CancellationToken, ValueTask<bool>> admit,
        CancellationToken turnToken,
        Func<Uri, HttpResponseMessage, CancellationToken, Task>? observeResponse = null,
        Func<CancellationToken, ValueTask<bool>>? startupCurrent = null) : base(http)
    {
        this.http = http;
        this.provenance = provenance;
        this.profile = profile;
        this.sessionId = sessionId;
        this.live = live;
        this.admit = admit;
        this.turnToken = turnToken;
        this.observeResponse = observeResponse;
        this.startupCurrent = startupCurrent;
        inferenceReady = startupCurrent is null;
    }

    internal void MarkSdkSend(TimeProvider time) =>
        Interlocked.Exchange(ref firstSend, ModelDispatchTiming.BeginCopilotSend(time));

    protected override Task<HttpResponseMessage> SendRequestAsync(HttpRequestMessage request, CopilotRequestContext ctx) =>
        SendFinalAsync(request, ctx.SessionId, ctx.ParentAgentId, ctx.Url, ctx.CancellationToken);

    internal async Task<HttpResponseMessage> SendFinalAsync(HttpRequestMessage request, string? sdkSessionId,
        string? parentAgentId, string url, CancellationToken cancellationToken)
    {
        var entry = request.Method == HttpMethod.Post ? Interlocked.Exchange(ref firstSend, null)?.EnterHandler() : null;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(turnToken, cancellationToken);
        var token = linked.Token;
        token.ThrowIfCancellationRequested();
        if (request.Method == HttpMethod.Get)
        {
            return await SendStartupAsync(request, sdkSessionId, parentAgentId, url, token).ConfigureAwait(false);
        }
        if (!Volatile.Read(ref inferenceReady)) { throw Reject(Refusal.NotReady); }
        if (Denied || !live()) { throw Reject(Refusal.Retired); }
        if (string.IsNullOrEmpty(sdkSessionId)) { throw Reject(Refusal.MissingSession); }
        if (!string.Equals(sdkSessionId, sessionId, StringComparison.Ordinal)) { throw Reject(Refusal.ForeignSession); }
        if (parentAgentId is not null) { throw Reject(Refusal.Subagent); }
        if (request.Method != HttpMethod.Post) { throw Reject(Refusal.Method); }
        if (request.RequestUri is not { IsAbsoluteUri: true } uri || !string.Equals(url, uri.AbsoluteUri, StringComparison.Ordinal))
        { throw Reject(Refusal.UrlMismatch); }
        var destination = DestinationRefusal(uri);
        if (destination != Refusal.None) { throw Reject(destination); }
        if (request.Content is null) { throw Reject(Refusal.MissingContent); }
        if (request.Headers.Contains("Cookie") || request.Headers.Contains("Proxy-Authorization") || request.Headers.Contains("X-Api-Key"))
        { throw Reject(Refusal.CredentialHeader); }
        if (!string.Equals(request.Headers.Authorization?.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(request.Headers.Authorization?.Parameter))
        { throw Reject(Refusal.MissingBearer); }
        if (request.Headers.Host is { } host && !string.Equals(host, uri.Host, StringComparison.OrdinalIgnoreCase))
        { throw Reject(Refusal.HostHeader); }
        // Buffer with a hard bound before review. Never forward streams, attachments, credentials, redirects or a changed body.
        var images = DeliveredImages();
        var limit = CopilotTransmission.MaximumTextBodyBytes + images.Sum(image => image.Length + CopilotTransmission.ImageFramingBytes);
        if (request.Content.Headers.ContentLength > limit) { throw Reject(Refusal.BodyLimit); }
        try { await request.Content.LoadIntoBufferAsync(limit, token).ConfigureAwait(false); }
        catch (HttpRequestException exception) { throw Reject(Refusal.BodyBuffer, exception); }
        var bytes = await request.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
        var imageBytes = 0;
        foreach (var group in images.GroupBy(image => Encoding.ASCII.GetString(image), StringComparer.Ordinal))
        {
            imageBytes += Math.Min(Occurrences(bytes, group.First()), group.Count()) * group.First().Length;
        }
        if (bytes.Length - imageBytes > CopilotTransmission.MaximumTextBodyBytes)
        { throw Reject(Refusal.BodyLimit); }
        using var document = ParseBody(bytes);
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || document.RootElement.EnumerateObject().Count(item => string.Equals(item.Name, "model", StringComparison.Ordinal)) != 1
            || !document.RootElement.TryGetProperty("model", out var model)
            || model.ValueKind != JsonValueKind.String || !string.Equals(model.GetString(), profile.Model.Value, StringComparison.Ordinal))
        {
            throw Reject(Refusal.ModelMismatch);
        }
        using var outgoing = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Version = HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new ByteArrayContent(bytes),
        };
        foreach (var header in request.Headers) { outgoing.Headers.TryAddWithoutValidation(header.Key, header.Value); }
        foreach (var header in request.Content.Headers) { outgoing.Content.Headers.TryAddWithoutValidation(header.Key, header.Value); }
        outgoing.Headers.ConnectionClose = true;
        outgoing.Content.Headers.ContentLength = bytes.Length;
        var headers = outgoing.Headers.Where(header => !string.Equals(header.Key, "Authorization", StringComparison.OrdinalIgnoreCase))
            .Concat(outgoing.Content.Headers).Select(header => KeyValuePair.Create(header.Key, string.Join(", ", header.Value)));
        var transmission = new CopilotTransmission(provenance, profile, uri, bytes, headers);
        if (!await admit(transmission, entry, token).ConfigureAwait(false) || Denied || !live())
        {
            throw Reject(Refusal.Review);
        }
        token.ThrowIfCancellationRequested();
        var first = Interlocked.Increment(ref modelCalls) == 1;
        var response = await http.SendAsync(outgoing, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        try
        {
            if (first)
            {
                FirstStatusCode = (int)response.StatusCode;
                FirstResponseStage = ResponseStage.Buffering;
            }
            await response.Content.LoadIntoBufferAsync(http.MaxResponseContentBufferSize, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!response.IsSuccessStatusCode)
            {
                if (first) { FirstResponseStage = ResponseStage.HttpError; }
                return response;
            }
            if (first) { FirstResponseStage = ResponseStage.Validating; }
            if (observeResponse is not null) { await observeResponse(uri, response, token).ConfigureAwait(false); }
            if (first) { FirstResponseStage = ResponseStage.Accepted; }
            Interlocked.Exchange(ref successfulTransmission, 1);
            return response;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    protected override Task<CopilotWebSocketHandler> OpenWebSocketAsync(CopilotRequestContext ctx) =>
        Task.FromException<CopilotWebSocketHandler>(Reject(Refusal.WebSocket));

    private JsonDocument ParseBody(byte[] bytes)
    {
        try { return JsonDocument.Parse(bytes); }
        catch (JsonException exception) { throw Reject(Refusal.InvalidJson, exception); }
    }

    private CopilotEgressDeniedException Reject(Refusal reason, Exception? exception = null)
    {
        Interlocked.CompareExchange(ref firstRefusal, (int)reason, 0);
        return new(exception);
    }

    /// <summary>
    /// Records exact screenshots delivered to the SDK for this turn. Only their exact base64 bytes are exempt from the
    /// text body bound; any re-encoding, duplication or other content still counts as text and fails closed.
    /// </summary>
    internal bool TryAdmitImages(IReadOnlyCollection<CapturedScreenImage> images, int maximum)
    {
        lock (imageGate)
        {
            if (deliveredImages.Count + images.Count > Math.Min(maximum, ModelToolImages.MaximumImagesPerRequest)) { return false; }
            deliveredImages.AddRange(images.Select(image => Encoding.ASCII.GetBytes(ModelToolImages.Base64(image))));
            return true;
        }
    }

    private byte[][] DeliveredImages()
    {
        lock (imageGate) { return [.. deliveredImages]; }
    }

    private static int Occurrences(byte[] body, byte[] image)
    {
        var count = 0;
        var remaining = body.AsSpan();
        for (var index = remaining.IndexOf(image); index >= 0; index = remaining.IndexOf(image))
        {
            count++;
            remaining = remaining[(index + image.Length)..];
        }
        return count;
    }

    private static Refusal DestinationRefusal(Uri uri) =>
        !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) ? Refusal.Scheme
        : !uri.IsDefaultPort ? Refusal.Port
        : uri.UserInfo.Length != 0 ? Refusal.UserInfo
        : uri.Query.Length != 0 ? Refusal.Query
        : uri.Fragment.Length != 0 ? Refusal.Fragment
        : !CopilotSetupRequestHandler.IsApiHost(uri.Host) ? Refusal.Host
        : uri.AbsolutePath is not ("/chat/completions" or "/responses") ? Refusal.Path
        : Refusal.None;
}
#pragma warning restore MCPSDK001
