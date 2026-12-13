using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Kora.Core.Auditing;
using Kora.Core.Context;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;
using OllamaSharp;
using OllamaSharp.Models;

namespace Kora.Windows.Dependencies;

/// <summary>Explicit, operation-only embeddings through the observed owned local runtime, never an alternate endpoint.</summary>
public sealed class WindowsMarkdownEmbeddings : ILocalMarkdownEmbeddings
{
    private readonly IWindowsOllamaModelSource models;
    private readonly IWindowsOllamaRuntimeObservation observation;
    private readonly ISecurityAuditLog audit;
    private readonly TimeProvider time;
    private readonly Func<HttpClient> createClient;
    private readonly Dictionary<LocalMarkdownEmbeddingModel, WindowsOllamaModelReceipt> choices = [];
    private readonly Lock gate = new();

    public WindowsMarkdownEmbeddings(IWindowsOllamaModelSource models, IWindowsOllamaRuntimeObservation observation,
        ISecurityAuditLog audit, TimeProvider time)
        : this(models, observation, audit, time, WindowsOllamaToolTransport.CreateClient) { }

    internal WindowsMarkdownEmbeddings(IWindowsOllamaModelSource models, IWindowsOllamaRuntimeObservation observation,
        ISecurityAuditLog audit, TimeProvider time, Func<HttpClient> createClient)
    {
        this.models = models;
        this.observation = observation;
        this.audit = audit;
        this.time = time;
        this.createClient = createClient;
    }

    public async Task<IReadOnlyList<LocalMarkdownEmbeddingModel>> ListAsync(CancellationToken token)
    {
        var receipt = await models.ReadAsync(token).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The installed local runtime has no current models.");
        var result = receipt.Digests.Select(pair => new LocalMarkdownEmbeddingModel(pair.Key, pair.Value)).ToArray();
        lock (gate)
        {
            choices.Clear();
            foreach (var item in result) { choices.Add(item, receipt); }
        }
        return Array.AsReadOnly(result);
    }

    public async Task<ILocalMarkdownEmbeddingSession> OpenAsync(LocalMarkdownEmbeddingModel model,
        Func<CancellationToken, Task> validateSource, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(validateSource);
        WindowsOllamaModelReceipt receipt;
        lock (gate)
        {
            if (!choices.TryGetValue(model, out receipt!))
            { throw new InvalidOperationException("Refresh the installed models and select the embedding model again."); }
        }
        var session = new Session(this, model, receipt, validateSource);
        try
        {
            await session.VerifyAsync(token).ConfigureAwait(false);
            return session;
        }
        catch { await session.DisposeAsync().ConfigureAwait(false); throw; }
    }

    private sealed class Session(WindowsMarkdownEmbeddings owner, LocalMarkdownEmbeddingModel model,
        WindowsOllamaModelReceipt receipt, Func<CancellationToken, Task> validateSource) : ILocalMarkdownEmbeddingSession
    {
        private readonly HttpClient physical = owner.createClient();
        private readonly List<float[]> vectors = [];
        private bool disposed;
        private int dimensions;
        private int calls;

        private async Task ValidateAsync(CancellationToken token)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            token.ThrowIfCancellationRequested();
            var host = HostActivity.RequireCurrent();
            if (host.Request.Origin != RequestOrigin.LocalUi || host.Request.InvocationId is not null
                || host.Outcome != HostOperationOutcome.Unknown || !receipt.IsCurrent(owner.time.GetUtcNow()))
            { throw new InvalidOperationException("Local semantic processing is no longer admitted."); }
            await validateSource(token).ConfigureAwait(false);
            if (!ReferenceEquals(receipt, await owner.models.ReadAsync(token).ConfigureAwait(false))
                || !await owner.observation.IsCurrentAsync(receipt.Runtime, token).ConfigureAwait(false))
            { throw new InvalidOperationException("The selected local model or runtime changed."); }
            await validateSource(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
        }

        internal async Task VerifyAsync(CancellationToken token)
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(new { model = model.Name });
            try
            {
                using var document = OllamaToolWire.ReadJson(await SendAsync("api/show", body, token).ConfigureAwait(false), 128 * 1024);
                var root = document.RootElement;
                if (root.TryGetProperty("remote_model", out _) || root.TryGetProperty("remote_host", out _)
                    || !string.Equals(root.GetProperty("details").GetProperty("format").GetString(), "gguf", StringComparison.Ordinal)
                    || string.IsNullOrWhiteSpace(root.GetProperty("model_info").GetProperty("general.architecture").GetString())
                    || root.GetProperty("capabilities").ValueKind != JsonValueKind.Array
                    || !root.GetProperty("capabilities").EnumerateArray().Any(item =>
                        string.Equals(item.GetString(), "embedding", StringComparison.Ordinal)))
                { throw new InvalidDataException("Select an installed GGUF embedding model, not a cloud or text-only model."); }
            }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException)
            { throw new InvalidDataException("The selected model's local embedding capability could not be verified.", exception); }
        }

        public async Task<ReadOnlyMemory<float>> GenerateAsync(string text, CancellationToken token)
        {
            if (text.Length is < 1 or > LocalFileRetrievalPolicy.MaximumChunkCharacters
                || ++calls > MarkdownHybridRetrieval.MaximumCandidates + 1)
            { throw new InvalidDataException("The local embedding operation exceeds its input or call limit."); }
            var entry = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation,
                "knowledge.embedding.local", SecurityAuditOutcome.Requested,
                SecurityAuditInitiator.LocalUser, "knowledge.selected-retained");
            owner.audit.Write(entry);
            using var activity = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Runtime);
            try
            {
                await VerifyAsync(token).ConfigureAwait(false);
                using var sdkHttp = new HttpClient(new RequestHandler(async (request, cancellation) =>
                {
                    if (request.Method != HttpMethod.Post || request.RequestUri != new Uri(WindowsOllamaToolTransport.Endpoint, "api/embed")
                        || request.Headers.Any() || request.Content is null)
                    { throw new InvalidDataException("Only the selected local embedding request is admitted."); }
                    // Send the host-owned native request rather than accepting SDK defaults such as truncation.
                    var body = JsonSerializer.SerializeToUtf8Bytes(new
                    {
                        model = model.Name, input = new[] { text }, truncate = false, keep_alive = 0,
                    });
                    var bytes = await SendAsync("api/embed", body, cancellation).ConfigureAwait(false);
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        RequestMessage = request,
                        Content = new ByteArrayContent(bytes)
                        { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } },
                    };
                }))
                { BaseAddress = WindowsOllamaToolTransport.Endpoint, Timeout = Timeout.InfiniteTimeSpan };
                using var sdk = new OllamaApiClient(sdkHttp, model.Name);
                var response = await sdk.EmbedAsync(new EmbedRequest
                { Model = model.Name, Input = [text], Truncate = false }, token).ConfigureAwait(false);
                var vector = response.Embeddings.Single().Select(value => (float)value).ToArray();
                if (vector.Length is < 1 or > MarkdownHybridRetrieval.MaximumDimensions
                    || dimensions != 0 && dimensions != vector.Length
                    || vector.Any(value => !float.IsFinite(value)) || vector.All(value => value == 0))
                { throw new InvalidDataException("The local embedding model returned incompatible vectors."); }
                dimensions = vector.Length;
                vectors.Add(vector);
                await ValidateAsync(token).ConfigureAwait(false);
                owner.audit.Write(entry.WithOutcome(SecurityAuditOutcome.Succeeded));
                activity.Complete(HostOperationOutcome.Completed);
                return vector;
            }
            catch (OperationCanceledException)
            {
                owner.audit.Write(entry.WithOutcome(SecurityAuditOutcome.Cancelled));
                activity.Complete(HostOperationOutcome.Cancelled);
                throw;
            }
            catch
            {
                owner.audit.Write(entry.WithOutcome(SecurityAuditOutcome.Failed));
                activity.Complete(HostOperationOutcome.Failed);
                throw;
            }
        }

        private async Task<byte[]> SendAsync(string path, byte[] body, CancellationToken token)
        {
            await ValidateAsync(token).ConfigureAwait(false);
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(WindowsOllamaToolTransport.Endpoint, path))
            {
                Content = new ByteArrayContent(body) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } },
            };
            using var response = await SendRequestAsync(request, token).ConfigureAwait(false);
            if (WindowsOllamaToolTransport.Status(response, request) != ModelTurnOutcome.Succeeded)
            { throw new InvalidDataException("The local embedding request failed or was redirected; no fallback is used."); }
            var bytes = await WindowsOllamaToolTransport.ReadBoundedAsync(response.Content, 128 * 1024, token).ConfigureAwait(false);
            await ValidateAsync(token).ConfigureAwait(false);
            try
            {
                using var json = OllamaToolWire.ReadJson(bytes, 128 * 1024);
                if (string.Equals(path, "api/embed", StringComparison.Ordinal)
                    && (!string.Equals(json.RootElement.GetProperty("model").GetString(), model.Name, StringComparison.Ordinal)
                    || json.RootElement.GetProperty("embeddings").GetArrayLength() != 1
                    || json.RootElement.GetProperty("prompt_eval_count").GetInt32() is < 1 or > 8192))
                { throw new InvalidDataException("The embedding response differs from the selected local operation."); }
            }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
            { throw new InvalidDataException("The local embedding response is malformed.", exception); }
            return bytes;
        }

        private async Task<HttpResponseMessage> SendRequestAsync(HttpRequestMessage request, CancellationToken token)
        {
            try
            {
                return await physical.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            }
            catch (HttpRequestException exception)
            {
                throw new IOException("The selected local embedding runtime could not be reached.", exception);
            }
        }

        public ValueTask DisposeAsync()
        {
            disposed = true;
            foreach (var vector in vectors) { Array.Clear(vector); }
            vectors.Clear();
            physical.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class RequestHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request, token);
    }
}
