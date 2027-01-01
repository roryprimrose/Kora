using System.Net;
using System.Net.Http.Headers;

using Kora.Core.Artifacts;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.Dependencies;

/// <summary>One host-bound native Ollama conversation. Missing evidence never falls back to the legacy reasoner.</summary>
public sealed partial class WindowsOllamaToolTransport : IModelToolTransport, IModelAnswerTransport, IModelVisionCapability
{
    internal static Uri Endpoint { get; } = new("http://127.0.0.1:11434/");
    private readonly Lock gate = new();
    private readonly HttpClient client;
    private readonly Func<ModelToolRequest, WindowsOllamaToolEndpointBinding?> resolveBinding;
    private readonly Func<WindowsOllamaToolEndpointBinding, CancellationToken, Task<bool>> observeProcess;
    private readonly TimeProvider time;
    private readonly ILogger<WindowsOllamaToolTransport> logger;
    private readonly IArtifactUsePolicy? usePolicy;
    private readonly CancellationTokenSource lifetime = new();
    private readonly List<OllamaToolWire.Exchange> exchanges = [];
    private byte[][] admittedHistory = [];
    private TaskCompletionSource? running;
    private Task? disposal;
    private Exception? releaseFailure;
    private bool closed;
    private volatile bool disposed;
    private WindowsOllamaToolEndpointBinding? binding;
    private ModelToolRequest? original;
    private ModelTurnProvenance? completedProvenance;
    private CancellationTokenRegistration revocation;
    private CancellationTokenRegistration callerCancellation;
    private DateTimeOffset deadline;
    private ModelTurnLifetime? turnLifetime;
    private int inputBytes;
    private int outputBytes;
    private ModelClarificationQuestion? issuedQuestion;
    private OllamaChatMessages.NativeQuestion? nativeQuestion;
    private int issuedQuestionIndex;
    private volatile bool observedVision;

    public WindowsOllamaToolTransport()
        : this(static _ => null, TimeProvider.System, NullLogger<WindowsOllamaToolTransport>.Instance) { }

    public WindowsOllamaToolTransport(Func<ModelToolRequest, WindowsOllamaToolEndpointBinding?> resolveBinding,
        TimeProvider time, ILogger<WindowsOllamaToolTransport> logger, IArtifactUsePolicy? usePolicy = null)
        : this(CreateOwnedClient(resolveBinding, time, logger), resolveBinding,
            WindowsOllamaToolProcessObservation.IsCurrentAsync, time, logger, usePolicy)
    { }

    internal WindowsOllamaToolTransport(HttpClient client,
        Func<ModelToolRequest, WindowsOllamaToolEndpointBinding?> resolveBinding,
        Func<WindowsOllamaToolEndpointBinding, CancellationToken, Task<bool>> observeProcess,
        TimeProvider time, ILogger<WindowsOllamaToolTransport> logger, IArtifactUsePolicy? usePolicy = null)
    {
        this.usePolicy = usePolicy;
        this.client = client ?? throw new ArgumentNullException(nameof(client));
        this.resolveBinding = resolveBinding ?? throw new ArgumentNullException(nameof(resolveBinding));
        this.observeProcess = observeProcess ?? throw new ArgumentNullException(nameof(observeProcess));
        this.time = time ?? throw new ArgumentNullException(nameof(time));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken cancellationToken) =>
        CompleteOwnedAsync(request, cancellationToken);

    /// <summary>The latest exact-model catalogue observation for this conversation; nothing observed means no vision.</summary>
    public ValueTask<bool> SupportsVisionAsync(ModelTurnProvenance provenance, Kora.Core.Providers.ProviderProfileTuple? profile,
        CancellationToken token)
    {
        lock (gate)
        {
            return ValueTask.FromResult(observedVision && !closed && !disposed && original is { } turn
                && turn.Provenance == provenance && turn.Profile == profile);
        }
    }

    public Task<ModelToolTransportReply> CompleteWithAnswerAsync(ModelToolRequest request,
        Func<ModelAnswerUpdate, CancellationToken, ValueTask> publish, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(publish);
        return CompleteOwnedAsync(request, cancellationToken, publish);
    }

    private async Task<ModelToolTransportReply> CompleteOwnedAsync(ModelToolRequest request, CancellationToken cancellationToken,
        Func<ModelAnswerUpdate, CancellationToken, ValueTask>? publish = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        TaskCompletionSource completion;
        lock (gate)
        {
            if (running is not null || disposed || releaseFailure is not null)
            { return new(ModelTurnOutcome.Denied, request.Provenance); }
            if (!disposed && closed && completedProvenance is not null && request.Round == 1
                && request.Provenance != completedProvenance)
            {
                exchanges.Clear();
                admittedHistory = [];
                original = null;
                binding = null;
                inputBytes = outputBytes = 0;
                issuedQuestion = null;
                nativeQuestion = null;
                closed = false;
            }
            if (closed)
            { return Finish(request, ModelTurnOutcome.Denied); }
            running = completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        var completed = false;
        ModelTokenUsage? tokenUsage = null;
        try
        {
            var current = HostActivity.Current;
            if (current is null || current.Activity!.IsStopped || current.Outcome != HostOperationOutcome.Unknown
                || !ReferenceEquals(current.Request, request.Provenance.Request))
            { return Finish(request, ModelTurnOutcome.Denied); }
            using var activity = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Runtime);
            ModelToolTransportReply reply;
            try { reply = await ExchangeAsync(request, publish, usage => tokenUsage = usage, cancellationToken).ConfigureAwait(false); }
            catch (Exception) when (releaseFailure is not null)
            { reply = Finish(request, ModelTurnOutcome.Unknown); }
            catch (InvalidDataException) { reply = Finish(request, ModelTurnOutcome.Denied); }
            catch (OperationCanceledException) { reply = Finish(request, ModelTurnOutcome.Unknown); }
            catch (Exception exception) when (exception is HttpRequestException or IOException)
            { reply = Finish(request, ModelTurnOutcome.Unavailable); }
            if (reply.Outcome == ModelTurnOutcome.Succeeded)
            { TransportCompleted(logger, ModelTurnOutcome.Succeeded); }
            activity.Complete(reply.Outcome == ModelTurnOutcome.Succeeded ? HostOperationOutcome.Completed
                : reply.Outcome == ModelTurnOutcome.Cancelled ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            completed = true;
            return reply with { TokenUsage = tokenUsage };
        }
        finally
        {
            lock (gate)
            {
                running = null;
                if (!completed || cancellationToken.IsCancellationRequested || binding?.Revoked.IsCancellationRequested == true)
                { CloseConversation(request.Provenance); }
                completion.TrySetResult();
            }
        }
    }

    private async Task<ModelToolTransportReply> ExchangeAsync(ModelToolRequest request,
        Func<ModelAnswerUpdate, CancellationToken, ValueTask>? publish, Action<ModelTokenUsage?> observeUsage,
        CancellationToken callerToken)
    {
        // Reuse the producer's complete history, provenance, catalogue and byte policy.
        ModelToolProtocol.CreateRequest(request.Provenance, request.Profile, request.Context, request.Messages,
            request.Round, request.Budget, request.ClarificationAllowed);
        if (request.Context.OutputFormat != ModelOutputFormat.Text && publish is not null)
        { return Finish(request, ModelTurnOutcome.Unavailable); }
        if (request.Profile is null) { return Finish(request, ModelTurnOutcome.Unavailable); }
        _ = OllamaChatMessages.Thinking(request);
        if (original is null)
        {
            if (request.Round != 1) { return Finish(request, ModelTurnOutcome.Denied); }
            original = request;
            observedVision = false;
            binding = resolveBinding(request);
            deadline = time.GetUtcNow() + ModelToolProtocol.Deadline;
            turnLifetime = ModelTurnLifetime.For(request.Provenance.Request);
            if (binding is not null)
            {
                revocation = binding.Revoked.Register(CloseInactiveConversation);
                callerCancellation = callerToken.Register(CloseInactiveConversation);
            }
        }
        var selected = binding;
        if (selected is null) { return Finish(request, ModelTurnOutcome.Unavailable); }
        if (!Current(request)) { return Finish(request, ModelTurnOutcome.Denied); }
        if (issuedQuestion is not null && (request.Messages.Length < issuedQuestionIndex + 2
            || !ReferenceEquals(request.Messages[issuedQuestionIndex], issuedQuestion)))
        { return Finish(request, ModelTurnOutcome.Denied); }
        if (request.Messages.Length < admittedHistory.Length
            || admittedHistory.Where((wire, index) => !wire.AsSpan()
                .SequenceEqual(ModelToolProtocol.SerializeMessage(request.Messages[index]))).Any())
        { return Finish(request, ModelTurnOutcome.Denied); }
        var resultBytes = request.Messages.Skip(admittedHistory.Length)
            .Where(message => message is ModelToolResultMessage or ModelQuestionAnswerMessage)
            .Sum(result => ModelToolProtocol.SerializeMessage(result).Length);
        if (!ModelToolImages.Admitted(ModelToolImages.Collect(request.Messages)))
        { return Finish(request, ModelTurnOutcome.Denied); }
        // The owning turn's host waits pause this conversation deadline; check-in turns have none.
        var remaining = turnLifetime?.Remaining(deadline, time.GetUtcNow()) ?? deadline - time.GetUtcNow();
        if (remaining != Timeout.InfiniteTimeSpan && remaining <= TimeSpan.Zero) { return Finish(request, ModelTurnOutcome.TimedOut); }
        using var timeout = new ModelTurnDeadline(turnLifetime, remaining, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(callerToken, lifetime.Token,
            selected.Revoked, timeout.Token);
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            if (!await ObserveAsync(request, linked.Token).ConfigureAwait(false))
            { return Finish(request, ModelTurnOutcome.Denied); }
            var reply = await CompleteSdkAsync(request, selected, Math.Min(request.Budget.OutputUtf8Bytes,
                ModelToolProtocol.TurnOutputUtf8Bytes(request.Context.Constraints) - outputBytes - resultBytes), resultBytes,
                observeUsage, publish, linked.Token).ConfigureAwait(false);
            if (selected.Revoked.IsCancellationRequested) { return Finish(request, ModelTurnOutcome.Denied); }
            if (callerToken.IsCancellationRequested || disposed || lifetime.IsCancellationRequested)
            { return Finish(request, ModelTurnOutcome.Cancelled); }
            linked.Token.ThrowIfCancellationRequested();
            return reply;
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            return Finish(request, selected.Revoked.IsCancellationRequested ? ModelTurnOutcome.Denied
                : callerToken.IsCancellationRequested || lifetime.IsCancellationRequested ? ModelTurnOutcome.Cancelled
                : ModelTurnOutcome.TimedOut);
        }
    }

    private ModelToolTransportReply AcceptReply(ModelToolRequest request, ModelAssistantMessage message,
        byte[] nativeMessage, int inputCharge, int outputCharge)
    {
        if (message is ModelAssistantToolCalls calls)
        {
            if (request.Context.ToolMode == ModelToolMode.None) { return Finish(request, ModelTurnOutcome.Denied); }
            var previousIds = exchanges.SelectMany(exchange => exchange.Calls.Calls).Select(call => call.CallId)
                .ToHashSet(StringComparer.Ordinal);
            var previousCalls = previousIds.Count;
            if (issuedQuestion?.CallId is { } questionId) { previousIds.Add(questionId); }
            if (calls.Calls.Length > ModelToolProtocol.MaximumCalls - previousCalls
                || calls.Calls.Any(call => previousIds.Contains(call.CallId)))
            { return Finish(request, ModelTurnOutcome.Denied); }
            exchanges.Add(new(calls, nativeMessage));
        }
        else if (message is ModelClarificationQuestion question)
        {
            if (!request.ClarificationAllowed || issuedQuestion is not null
                || question.CallId is { } questionId && exchanges.Any(exchange =>
                    exchange.Calls.Calls.Any(call => string.Equals(call.CallId, questionId, StringComparison.Ordinal)))
                || request.Context.ToolMode == ModelToolMode.ReadOnly && question.CallId is null && question.Question.Options.Count == 0)
            { return Finish(request, ModelTurnOutcome.Denied); }
            issuedQuestion = question;
            nativeQuestion = new(question, nativeMessage);
            issuedQuestionIndex = request.Messages.Length;
        }
        else { CloseConversation(request.Provenance); }
        return new(ModelTurnOutcome.Succeeded, request.Provenance, message, new(inputCharge, outputCharge));
    }

    private bool Current(ModelToolRequest request) =>
        binding is not null && original is not null && !disposed && releaseFailure is null && !lifetime.IsCancellationRequested
        && !binding.Revoked.IsCancellationRequested && time.GetUtcNow() < binding.ExpiresAt
        && request.Provenance == original.Provenance && request.Provenance == binding.Provenance
        && request.Profile is not null && request.Profile == binding.Profile && request.Profile == original.Profile
        && request.Context.Wire.AsSpan().SequenceEqual(original.Context.Wire.AsSpan())
        && request.ClarificationAllowed == original.ClarificationAllowed
        && request.Round == exchanges.Count + (issuedQuestion is not null ? 1 : 0) + 1 && binding.IsAdmitted()
        && HostActivity.Current is { Outcome: HostOperationOutcome.Unknown } host && !host.Activity!.IsStopped
        && ReferenceEquals(host.Request, request.Provenance.Request);

    private async Task<bool> ObserveAsync(ModelToolRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Current(request) || !await observeProcess(binding!, token).ConfigureAwait(false)) { return false; }
        token.ThrowIfCancellationRequested();
        return Current(request);
    }

    private async Task<(ModelTurnOutcome Outcome, HttpResponseMessage? Response, int InputCharge)> OpenChatAsync(
        ModelToolRequest request, byte[] body, int imageBytes, bool streaming, int outputLimit, int resultBytes,
        CancellationToken token)
    {
        // Exact screenshot bytes were matched by the SDK guard and have a separate bounded allowance.
        var inputCharge = Math.Max(body.Length - imageBytes, ModelToolProtocol.SerializeRequest(request).Length);
        // One physical request stays within the shared bound, plus any room a larger reply size's script and result need;
        // only a local conversation's cumulative budget is larger.
        var inputLimit = Math.Min(request.Budget.InputUtf8Bytes, Math.Min(
            ModelToolProtocol.RequestInputBudget(request.Context.ToolMode, request.Provenance.Selection.Provider, request.Context.Constraints),
            ModelToolProtocol.InputBudget(request.Context.ToolMode, request.Provenance.Selection.Provider, request.Context.Constraints) - inputBytes));
        if (inputCharge > inputLimit || outputLimit <= 0)
        { return (ModelTurnOutcome.Denied, null, 0); }
        var metadata = await VerifyMetadataAsync(request, outputLimit, imageBytes > 0, token).ConfigureAwait(false);
        if (metadata.Outcome != ModelTurnOutcome.Succeeded) { return (metadata.Outcome, null, 0); }
        if (request.Context.ToolMode == ModelToolMode.InteractiveConversation && metadata.ContextLength is { } limit)
        {
            body = OllamaSdkRequestHandler.WithConversationWindow(body, limit);
            inputCharge = Math.Max(inputCharge, body.Length - imageBytes);
            if (inputCharge > inputLimit) { return (ModelTurnOutcome.Denied, null, 0); }
        }
        inputBytes += inputCharge;
        outputBytes += resultBytes;
        admittedHistory = request.Messages.Select(ModelToolProtocol.SerializeMessage).ToArray();
        if (!await ObserveAsync(request, token).ConfigureAwait(false))
        { return (ModelTurnOutcome.Denied, null, 0); }
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(Endpoint, "api/chat"))
        {
            Content = new ByteArrayContent(body),
        };
        message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        var status = Status(response, message, streaming);
        if (status == ModelTurnOutcome.Succeeded) { return (status, response, inputCharge); }
        DisposeResource(response);
        return (status, null, 0);
    }

    private async Task<(ModelTurnOutcome Outcome, int? ContextLength)> VerifyMetadataAsync(ModelToolRequest request, int outputLimit, bool requireVision,
        CancellationToken token)
    {
        ModelTurnOutcome? denied = null;
        var selected = binding!;
        try
        {
            var observed = await OllamaSdkMetadata.VerifyAsync(selected.RuntimeVersion, selected.Model, selected.ModelDigest,
                SendAsync, token).ConfigureAwait(false);
            observedVision = observed.Vision;
            if (requireVision && !observed.Vision)
            {
                VisionUnavailable(logger);
                return (ModelTurnOutcome.Unavailable, null);
            }
            return (ModelTurnOutcome.Succeeded, observed.ContextLength);
        }
        catch (InvalidDataException) when (denied is not null) { return (denied.Value, null); }

        async Task<byte[]> SendAsync(HttpRequestMessage message, CancellationToken cancellationToken)
        {
            if (client.DefaultRequestHeaders.Any())
            { throw new InvalidDataException("Ambient headers are not admitted by the SDK metadata transport."); }
            if (!await ObserveAsync(request, cancellationToken).ConfigureAwait(false))
            {
                denied = ModelTurnOutcome.Denied;
                throw new InvalidDataException("The SDK metadata exchange is no longer admitted.");
            }
            using var timing = ModelDispatchTiming.Begin(ModelDispatchStage.OllamaMetadataRead, cancellationToken, time);
            var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            try
            {
                var status = Status(response, message);
                if (status != ModelTurnOutcome.Succeeded)
                {
                    denied = status;
                    throw new InvalidDataException("The physical SDK metadata response was not admitted by the host.");
                }
                var bytes = await ReadBoundedAsync(response.Content, outputLimit, cancellationToken,
                    RecordReleaseFailure).ConfigureAwait(false);
                timing?.Complete();
                return bytes;
            }
            finally { DisposeResource(response); }
        }
    }

    internal static ModelTurnOutcome Status(HttpResponseMessage response, HttpRequestMessage request, bool streaming = false)
    {
        if (response.RequestMessage?.RequestUri != request.RequestUri
            || (int)response.StatusCode is >= 300 and < 400)
        { return ModelTurnOutcome.DeniedEgress; }
        if (!response.IsSuccessStatusCode) { return ModelTurnOutcome.Unavailable; }
        var type = response.Content.Headers.ContentType;
        if (type is null || !(string.Equals(type.MediaType, "application/json", StringComparison.OrdinalIgnoreCase)
                || streaming && string.Equals(type.MediaType, "application/x-ndjson", StringComparison.OrdinalIgnoreCase))
            || type.CharSet is { } charset && !string.Equals(charset, "utf-8", StringComparison.OrdinalIgnoreCase)
            || response.Content.Headers.ContentEncoding.Count != 0)
        { return ModelTurnOutcome.Denied; }
        return ModelTurnOutcome.Succeeded;
    }

    internal static async Task<byte[]> ReadBoundedAsync(HttpContent content, int limit, CancellationToken token,
        Action<Exception>? releaseFailed = null)
    {
        if (content.Headers.ContentLength > limit)
        { throw new InvalidDataException("The complete native response exceeds the remaining host output budget."); }
        var stream = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        try
        {
            var bytes = new byte[limit + 1];
            var count = 0;
            while (count < bytes.Length)
            {
                var read = await stream.ReadAsync(bytes.AsMemory(count), token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (read == 0) { return bytes[..count]; }
                count += read;
            }
            throw new InvalidDataException("The complete native response exceeds the remaining host output budget.");
        }
        finally { await OllamaToolWire.DisposeStreamAsync(stream, releaseFailed).ConfigureAwait(false); }
    }

    private ModelToolTransportReply Finish(ModelToolRequest request, ModelTurnOutcome outcome)
    {
        CloseConversation(request.Provenance);
        if (HostActivity.Current is { } current && !current.Activity!.IsStopped)
        { TransportCompleted(logger, outcome); }
        return new(outcome, request.Provenance);
    }

    private void CloseInactiveConversation()
    {
        lock (gate)
        {
            if (running is null && original is not null) { CloseConversation(original.Provenance); }
        }
    }

    private void CloseConversation(ModelTurnProvenance provenance)
    {
        closed = true;
        completedProvenance = provenance;
        revocation.Unregister();
        callerCancellation.Unregister();
        exchanges.Clear();
        nativeQuestion = null;
        issuedQuestion = null;
        issuedQuestionIndex = 0;
        admittedHistory = [];
        original = null;
        binding = null;
    }

    private void RecordReleaseFailure(Exception exception) => releaseFailure ??= exception;

    private void DisposeResource(IDisposable? resource)
    {
        try { resource?.Dispose(); }
        catch (Exception exception) { RecordReleaseFailure(exception); throw; }
    }

    internal static HttpClient CreateClient() => new(CreateHandler())
    { Timeout = Timeout.InfiniteTimeSpan };

    private static HttpClient CreateOwnedClient(
        Func<ModelToolRequest, WindowsOllamaToolEndpointBinding?> resolveBinding,
        TimeProvider time, ILogger<WindowsOllamaToolTransport> logger)
    {
        ArgumentNullException.ThrowIfNull(resolveBinding);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);
        return CreateClient();
    }

    internal static HttpClientHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        UseDefaultCredentials = false,
        Credentials = null,
        AutomaticDecompression = DecompressionMethods.None,
    };

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        lock (gate) { return new(disposal ??= DisposeOwnedAsync()); }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD003",
        Justification = "Waits for this transport's owned exchange completion; no UI dependency or synchronous join.")]
    private async Task DisposeOwnedAsync()
    {
        disposed = true;
        await lifetime.CancelAsync().ConfigureAwait(false);
        Task? pending;
        lock (gate) { pending = running?.Task; }
        if (pending is not null) { await pending.ConfigureAwait(false); }
        if (original is not null) { CloseConversation(original.Provenance); }
        try { DisposeResource(client); }
        finally { lifetime.Dispose(); }
        if (releaseFailure is not null)
        { throw new IOException("Native transport resource release remains unconfirmed.", releaseFailure); }
    }
}