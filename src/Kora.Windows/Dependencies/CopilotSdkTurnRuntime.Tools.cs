using System.Text;
using System.Text.Json;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Microsoft.Copilot;
using Microsoft.Extensions.AI;
using ValidationFailure = Kora.Windows.Dependencies.CopilotToolTransport.ValidationFailure;

namespace Kora.Windows.Dependencies;

public sealed partial class CopilotSdkTurnRuntime
{
    public async Task<IModelToolTransport?> OpenToolTurnAsync(ModelTurnProvenance provenance,
        ProviderProfileTuple profile, ModelContextEnvelope context,
        Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admit,
        Func<CancellationToken, ValueTask<bool>> current, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(provenance);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(admit);
        ArgumentNullException.ThrowIfNull(current);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed), this);
        token.ThrowIfCancellationRequested();
        var host = HostActivity.Current;
        if (host is null || host.Activity!.IsStopped || host.Outcome != HostOperationOutcome.Unknown
            || !ReferenceEquals(host.Request, provenance.Request) || !ReferenceEquals(context.Request, provenance.Request)
            || provenance.Selection.Provider != ModelProviderIdentity.Copilot || profile.Service != ProviderService.Copilot
            || context.ToolMode != ModelToolMode.InteractiveConversation
            || !await current(token).ConfigureAwait(false))
        { return null; }
        var parsed = ModelToolProtocol.ReadContext(context.Serialize(), provenance);
        if (Interlocked.CompareExchange(ref occupied, 1, 0) != 0) { return null; }
        ToolTurn? transport = null;
        var opened = false;
        try
        {
            transport = new(this, provenance, profile, parsed, admit, current, token);
            opened = await transport.OpenAsync().ConfigureAwait(false);
            toolTurn = transport;
            opened = opened && !Volatile.Read(ref disposed);
            return opened ? transport : null;
        }
        catch (RemoteRpcException exception)
        {
            RpcFailed(logger, transport?.Operation ?? RpcOperation.Start, exception.ErrorCode);
            token.ThrowIfCancellationRequested();
            return null;
        }
        catch (CopilotEgressDeniedException exception)
        {
            TransmissionDenied(logger, exception.GetType().Name);
            token.ThrowIfCancellationRequested();
            return null;
        }
        finally
        {
            if (!opened)
            {
                if (transport is not null)
                {
                    toolTurn = transport;
                    await transport.DisposeAsync().ConfigureAwait(false);
                }
                else { Volatile.Write(ref occupied, 0); }
            }
        }
    }

#pragma warning disable MCPSDK001 // Pinned final-request interception; no native transport fallback.
    private sealed class ToolTurn : IModelToolTransport, IModelVisionCapability
    {
        private readonly CopilotSdkTurnRuntime owner;
        private readonly ModelTurnProvenance provenance;
        private readonly ProviderProfileTuple profile;
        private readonly ModelToolContext context;
        private readonly Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admit;
        private readonly Func<CancellationToken, ValueTask<bool>> current;
        private readonly Func<HostActivity> continuation;
        private readonly CancellationTokenSource lifetime;
        private readonly CallbackDrain drain = new();
        private readonly Lock gate = new();
        private readonly Dictionary<string, TaskCompletionSource<object>> held = new(StringComparer.Ordinal);
        private readonly HashSet<string> callIds = new(StringComparer.Ordinal);
        private readonly HttpClient http;
        private readonly CopilotFinalRequestHandler handler;
        private CopilotExecutionAccount? account;
        private CopilotVision? vision;
        private HostedLeaseRenewal? renewal;
        private CopilotVolatileSessionFiles? files;
        private ICopilotSdkClient? client;
        private ICopilotSdkSession? session;
        private Task<string?>? send;
        private Task? disposal;
        private TaskCompletionSource? exchange;
        private TaskCompletionSource<ModelAssistantMessage> ready = NewReply();
        private ModelToolRequest? request;
        private ModelAssistantMessage? proposal;
        private byte[][] history = [];
        private int inputCharge;
        private int outputCharge;
        private int totalInput;
        private int totalOutput;
        private bool sent;
        private bool closed;
        private bool invalid;
        private bool asked;
        private int validationFailureReported;
        internal RpcOperation Operation { get; private set; }

        internal ToolTurn(CopilotSdkTurnRuntime owner, ModelTurnProvenance provenance,
            ProviderProfileTuple profile, ModelToolContext context,
            Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admit,
            Func<CancellationToken, ValueTask<bool>> current, CancellationToken token)
        {
            this.owner = owner;
            this.provenance = provenance;
            this.profile = profile;
            this.context = context;
            this.admit = admit;
            this.current = current;
            continuation = HostActivity.CaptureContinuation(HostActivityLayer.Windows, HostOperation.Runtime);
            lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
            http = new(owner.createTransport()) { Timeout = Timeout.InfiniteTimeSpan,
                MaxResponseContentBufferSize = CopilotTransmission.MaximumTextBodyBytes * 2 };
            handler = new(http, provenance, profile, SessionId, Live, AdmitAsync, lifetime.Token, ObserveAsync,
                owner.StartupCheck(provenance, current, Live, () => account))
            { StartupFailure = status => CatalogueReadFailed(owner.logger, (int)status) };
        }

        private string SessionId => provenance.Turn.Value.ToString("D");
        private static TaskCompletionSource<ModelAssistantMessage> NewReply() =>
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool Live() => !Volatile.Read(ref closed) && !Volatile.Read(ref invalid)
            && !Volatile.Read(ref owner.disposed) && !lifetime.IsCancellationRequested
            && account is not null && account.ExpiresAt > owner.time.GetUtcNow();
        private async ValueTask<bool> CurrentAsync(CancellationToken token) =>
            Live() && await current(token).ConfigureAwait(false)
            && ReferenceEquals(await owner.accounts.ResolveAsync(profile, token).ConfigureAwait(false), account) && Live();

        public async ValueTask<bool> SupportsVisionAsync(ModelTurnProvenance turn, ProviderProfileTuple? selected, CancellationToken token) =>
            ReferenceEquals(turn, provenance) && selected == profile && vision is not null
            && await CurrentAsync(token).ConfigureAwait(false);

        internal async Task<bool> OpenAsync()
        {
            account = await owner.accounts.ResolveAsync(profile, lifetime.Token).ConfigureAwait(false);
            if (account is null || account.Profile != profile || !await CurrentAsync(lifetime.Token).ConfigureAwait(false))
            { return false; }
            renewal = HostedLeaseRenewal.Start(ModelTurnLifetime.For(provenance.Request), () => account.ExpiresAt,
                token => owner.accounts.RenewAsync(account, token), owner.time,
                exception => LeaseRenewalFailed(owner.logger, exception.GetType().Name), lifetime.Token);
            files = new(account.WorkingDirectory);
            using var sdkStartup = ModelDispatchTiming.Begin(ModelDispatchStage.CopilotSdkStartupInclusive, lifetime.Token, owner.time);
            client = owner.createClient(new()
            {
                Mode = CopilotClientMode.Empty,
                Runtime = RuntimeConnection.ForSpawnedStdio(account.ExecutablePath, args: [],
                    environment: account.Environment, workingDirectory: account.WorkingDirectory,
                    baseDirectory: account.BaseDirectory, sessionIdleTimeoutSeconds: 0),
                GitHub = new() { Token = account.Token, UseLoggedInUser = false },
                Plugins = new() { BuiltinDirectories = [] },
                Observability = new() { LogLevel = CopilotLogLevel.None },
                Models = new() { RequestHandler = handler },
                SessionFs = new() { InitialWorkingDirectory = account.WorkingDirectory, SessionStatePath = account.BaseDirectory,
                    Conventions = Microsoft.Copilot.Rpc.SessionFsSetProviderConventions.Windows,
                    Capabilities = new() { Sqlite = true, Binary = true } },
            });
            Operation = RpcOperation.Authenticate;
            var auth = await client.AuthenticateAsync(lifetime.Token).ConfigureAwait(false);
            if (!auth.IsAuthenticated || !string.Equals(auth.Login, account.Login, StringComparison.Ordinal)
                || auth.AuthType is not ("token" or "env") || auth.Host is not ("github.com" or "https://github.com"))
            { return false; }
            Operation = RpcOperation.ListModels;
            var models = await client.ModelsAsync(lifetime.Token).ConfigureAwait(false);
            var model = models.SingleOrDefault(item => string.Equals(item.Id, profile.Model.Value, StringComparison.Ordinal));
            if (AdmitModel(model, profile) is not { } contextOption) { return false; }
            vision = CopilotVision.From(model!.Capabilities);
            var functions = context.Tools.Where(descriptor => vision is not null
                || !string.Equals(descriptor.Id, ScreenTools.Capture, StringComparison.Ordinal)).Select(descriptor =>
            {
                var name = NativeName(descriptor.Id);
                return CopilotTool.DefineTool((string input, ToolInvocation invocation, CancellationToken token) =>
                    HoldAsync(descriptor.Id, input, invocation, token),
                    new() { SkipPermission = true }, new() { Name = name, MarshalResult = MarshalToolResult,
                        Description = string.Equals(descriptor.Id, NotifyUserTool.Id, StringComparison.Ordinal) ? NotifyUserTool.Policy
                            : string.Equals(descriptor.Id, SurfaceVisibilityTool.Id, StringComparison.Ordinal) ? SurfaceVisibilityTool.Policy
                            : ScreenTools.FindExact(descriptor.Id) is not null ? ScreenTools.Description(descriptor.Id) : null });
            }).Append(CopilotTool.DefineTool((string input, ToolInvocation invocation, CancellationToken token) =>
                HoldAsync(ModelToolProtocol.AskUserToolName, input, invocation, token),
                new() { SkipPermission = true }, new() { Name = ModelToolProtocol.AskUserToolName,
                    Description = ModelToolProtocol.AskUserDescription })).ToArray();
            if (functions.Select(function => function.Name).Distinct(StringComparer.Ordinal).Count() != functions.Length)
            { return false; }
            var configuration = CreateSessionConfiguration(account, SessionId, files, functions, contextOption,
                SensitiveDataInstruction.IsIncluded(owner.usePolicy));
            Operation = RpcOperation.CreateSession;
            session = await client.CreateAsync(configuration, lifetime.Token).ConfigureAwait(false);
            Operation = RpcOperation.ConfirmContext;
            if (!string.Equals(session.SessionId, SessionId, StringComparison.Ordinal)
                || !await ContextConfirmedAsync(session, profile, contextOption, lifetime.Token).ConfigureAwait(false))
            { return false; }
            await handler.FinishStartupAsync().ConfigureAwait(false);
            sdkStartup?.Complete();
            return await CurrentAsync(lifetime.Token).ConfigureAwait(false);
        }

        public async Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest next, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(next);
            var host = HostActivity.Current;
            if (host is null || host.Activity!.IsStopped || host.Outcome != HostOperationOutcome.Unknown
                || !ReferenceEquals(host.Request, provenance.Request))
            { return Fail(ModelTurnOutcome.Denied); }
            TaskCompletionSource completion;
            lock (gate)
            {
                if (closed || exchange is not null) { return new(ModelTurnOutcome.Denied, provenance); }
                exchange = completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            await using var caller = cancellationToken.Register(() => lifetime.Cancel());
            using var activity = continuation();
            try
            {
                var (validated, requestWire) = ModelToolProtocol.CreateSerializedRequest(next.Provenance, next.Profile,
                    next.Context, next.Messages, next.Round, next.Budget, next.ClarificationAllowed, next.ChatMessages);
                if (!ReferenceEquals(validated.Context, next.Context)
                    || !ReferenceEquals(next.Provenance, provenance) || next.Profile != profile
                    || !next.Context.Wire.AsSpan().SequenceEqual(context.Wire.AsSpan())
                    || next.Messages.Length < history.Length
                    || request is not null && next.ClarificationAllowed != request.ClarificationAllowed
                    || next.Budget.InputUtf8Bytes > ModelToolProtocol.InputBudget(context.ToolMode,
                        provenance.Selection.Provider, context.Constraints) - totalInput
                    || next.Budget.OutputUtf8Bytes > (context.Constraints?.OutputUtf8Bytes
                        ?? ModelToolProtocol.MaximumOutputUtf8Bytes) - totalOutput
                    || history.Where((bytes, index) => !bytes.AsSpan().SequenceEqual(
                        ModelToolProtocol.SerializeMessage(next.Messages[index]))).Any()
                    || !await CurrentAsync(lifetime.Token).ConfigureAwait(false))
                { return Fail(ModelTurnOutcome.Denied); }
                var canonicalBytes = requestWire.Length;
                lock (gate)
                {
                    if (invalid || next.Round != (request?.Round ?? 0) + 1) { return Fail(ModelTurnOutcome.Denied); }
                    var previous = proposal;
                    request = validated;
                    inputCharge = canonicalBytes;
                    outputCharge = 0;
                    sent = false;
                    proposal = null;
                    ready = NewReply();
                    if (previous is ModelAssistantToolCalls calls)
                    {
                        var results = next.Messages.Skip(history.Length).ToArray();
                        if (results.Length != calls.Calls.Length
                            || calls.Calls.Where((call, index) => results[index] is not ModelToolResultMessage result
                                || !string.Equals(call.CallId, result.CallId, StringComparison.Ordinal)
                                || !string.Equals(call.CapabilityId, result.CapabilityId, StringComparison.Ordinal)).Any()
                            || held.Count != calls.Calls.Length)
                        { return Fail(ModelTurnOutcome.Denied); }
                        var images = ModelToolImages.Collect(results);
                        if (!images.IsEmpty && (vision is null || !vision.Admits(images)
                            || !handler.TryAdmitImages(images, vision.MaximumImages)))
                        {
                            ImagesWithheld(owner.logger, vision is null ? ModelToolImages.ModelVisionUnavailable
                                : ModelToolImages.ModelImageLimitExceeded);
                            return Fail(ModelTurnOutcome.Denied);
                        }
                        foreach (var result in results.Cast<ModelToolResultMessage>())
                        { held[result.CallId].SetResult(ImageResult(Encoding.UTF8.GetString(result.Result.AsSpan()), result.Images)); }
                        held.Clear();
                    }
                    else if (previous is ModelClarificationQuestion question)
                    {
                        if (!next.ClarificationAllowed || next.Messages.Length != history.Length + 1
                            || next.Messages[^1] is not ModelQuestionAnswerMessage answer
                            || !ReferenceEquals(answer.Question, question) || held.Count != 1
                            || question.CallId is null || !held.TryGetValue(question.CallId, out var waiting))
                        { return Fail(ModelTurnOutcome.Denied); }
                        waiting.SetResult(Encoding.UTF8.GetString(ModelToolProtocol.SerializeMessage(answer)));
                        held.Clear();
                    }
                    else if (send is not null || !next.Messages.IsEmpty) { return Fail(ModelTurnOutcome.Denied); }
                }
                if (send is null)
                {
                    var prompt = Encoding.UTF8.GetString(requestWire);
                    handler.MarkSdkSend(owner.time);
                    send = session!.SendAsync(prompt, Timeout.InfiniteTimeSpan, lifetime.Token);
                }
                var messageTask = ready.Task;
                await Task.WhenAny(messageTask, send).WaitAsync(lifetime.Token).ConfigureAwait(false);
                if (send.IsCompleted)
                {
                    await send.ConfigureAwait(false);
                    if (!messageTask.IsCompletedSuccessfully || messageTask.Result is not ModelFinalResponse)
                    { return Fail(ModelTurnOutcome.Denied); }
                }
                var message = await messageTask.WaitAsync(lifetime.Token).ConfigureAwait(false);
                var wire = ModelToolProtocol.SerializeMessage(message);
                if (message is ModelFinalResponse)
                {
                    var answer = await send.WaitAsync(lifetime.Token).ConfigureAwait(false);
                    // Compare the whole observed answer, including any title suffix removed from the display text.
                    using var canonical = JsonDocument.Parse(wire);
                    if (!canonical.RootElement.GetProperty("answer").ValueEquals(answer))
                    { return Fail(ModelTurnOutcome.Denied); }
                }
                if (!await CurrentAsync(lifetime.Token).ConfigureAwait(false) || invalid || handler.Denied || !sent)
                { return Fail(ModelTurnOutcome.DeniedEgress); }
                if (wire.Length > next.Budget.OutputUtf8Bytes || outputCharge > next.Budget.OutputUtf8Bytes
                    || inputCharge < canonicalBytes || outputCharge < wire.Length)
                { return Fail(ModelTurnOutcome.Denied); }
                history = [.. next.Messages.Select(ModelToolProtocol.SerializeMessage), wire];
                totalInput += inputCharge;
                totalOutput += outputCharge;
                activity.Complete(HostOperationOutcome.Completed);
                return new(ModelTurnOutcome.Succeeded, provenance, message, new(inputCharge, outputCharge));
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
            { activity.Complete(HostOperationOutcome.Cancelled); return Fail(ModelTurnOutcome.Cancelled); }
            catch (RemoteRpcException exception)
            {
                RpcFailed(owner.logger, RpcOperation.Send, exception.ErrorCode);
                lifetime.Token.ThrowIfCancellationRequested();
                if (handler.Denied && handler.ModelCalls == 0) { return Fail(ModelTurnOutcome.DeniedEgress); }
                activity.Complete(HostOperationOutcome.Unknown);
                return Fail(ModelTurnOutcome.Unknown);
            }
            catch (InvalidOperationException exception) when (ReferenceEquals(send?.Exception?.InnerException, exception))
            {
                lifetime.Token.ThrowIfCancellationRequested();
                var outcome = owner.SessionFailure(handler, exception);
                if (outcome == ModelTurnOutcome.Unknown) { activity.Complete(HostOperationOutcome.Unknown); }
                return Fail(outcome);
            }
            catch (Exception exception) when (exception is InvalidDataException or JsonException or CopilotEgressDeniedException)
            {
                TransmissionDenied(owner.logger, exception.GetType().Name);
                return Fail(ModelTurnOutcome.DeniedEgress);
            }
            finally
            {
                await caller.DisposeAsync().ConfigureAwait(false);
                lock (gate) { exchange = null; completion.TrySetResult(); }
                activity.Complete(HostOperationOutcome.Failed);
            }
        }

        private ModelToolTransportReply Fail(ModelTurnOutcome outcome)
        {
            Volatile.Write(ref invalid, true);
            ToolExchangeDenied(owner.logger, outcome);
            return new(outcome, provenance);
        }

        private async ValueTask<bool> AdmitAsync(CopilotTransmission transmission, ModelDispatchTiming.CopilotHandlerEntry? entry,
            CancellationToken token)
        {
            using var lease = drain.Enter();
            using var activity = continuation();
            bool duplicate;
            lock (gate)
            {
                duplicate = sent;
                if (duplicate) { invalid = true; }
                else
                {
                    if (request is null || invalid || proposal is not null
                        || !CopilotToolTransport.ResultsMatch(transmission, request))
                    { invalid = true; return false; }
                    var textBytes = transmission.Body.Length - ModelToolImages.Collect(request.Messages)
                        .Sum(image => ModelToolImages.Base64Length(image.Png.Length));
                    inputCharge = Math.Max(textBytes, inputCharge);
                    if (inputCharge > request.Budget.InputUtf8Bytes) { invalid = true; return false; }
                    sent = true;
                }
            }
            if (duplicate)
            {
                DuplicateSubmissionBlocked(owner.logger);
                return false;
            }
            var accepted = await CurrentAsync(token).ConfigureAwait(false);
            if (accepted)
            {
                if (!token.IsCancellationRequested) { entry?.RecordToReview(); }
                accepted = await admit(transmission, token).ConfigureAwait(false)
                    && await CurrentAsync(token).ConfigureAwait(false);
            }
            activity.Complete(accepted ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            return accepted;
        }

        private async Task<object> HoldAsync(string capability, string input, ToolInvocation invocation, CancellationToken token)
        {
            using var lease = drain.Enter();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, token);
            using var activity = continuation();
            if (!await CurrentAsync(linked.Token).ConfigureAwait(false))
            { throw new InvalidDataException("Copilot callback account authority changed."); }
            TaskCompletionSource<object> result;
            lock (gate)
            {
                var calls = proposal as ModelAssistantToolCalls;
                var question = proposal as ModelClarificationQuestion;
                var expected = calls?.Calls.SingleOrDefault(call => string.Equals(call.CallId, invocation.ToolCallId, StringComparison.Ordinal));
                var questionMatches = question?.CallId is { } questionId
                    && string.Equals(capability, ModelToolProtocol.AskUserToolName, StringComparison.Ordinal)
                    && string.Equals(questionId, invocation.ToolCallId, StringComparison.Ordinal)
                    && CopilotToolTransport.SameQuestion(question, input);
                if (invalid || !sent || calls is null && question is null
                    || string.IsNullOrWhiteSpace(invocation.ToolCallId)
                    || !string.Equals(invocation.SessionId, SessionId, StringComparison.Ordinal) || invocation.AgentId is not null
                    || !string.Equals(invocation.ToolName, NativeName(capability), StringComparison.Ordinal)
                    || !questionMatches && (expected is null
                        || !string.Equals(expected.CapabilityId, capability, StringComparison.Ordinal)
                        || !CopilotToolTransport.SameInput(expected.InputJson, input))
                    || held.ContainsKey(invocation.ToolCallId))
                {
                    invalid = true;
                    ready.TrySetException(new InvalidDataException("Copilot callback does not match the complete response batch."));
                    throw new InvalidDataException("Copilot callback is not admitted.");
                }
                result = new(TaskCreationOptions.RunContinuationsAsynchronously);
                held.Add(invocation.ToolCallId, result);
                if (held.Count == (calls?.Calls.Length ?? 1)) { ready.TrySetResult(proposal!); }
            }
            var value = await result.Task.WaitAsync(linked.Token).ConfigureAwait(false);
            if (!await CurrentAsync(linked.Token).ConfigureAwait(false))
            { throw new InvalidDataException("Copilot result account authority changed."); }
            activity.Complete(HostOperationOutcome.Completed);
            return value;
        }

        private async Task ObserveAsync(Uri uri, HttpResponseMessage response, CancellationToken token)
        {
            using var lease = drain.Enter();
            var failure = ValidationFailure.Read;
            try
            {
                var bytes = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                ValidateResponse(bytes, uri, response, ref failure);
            }
            catch (Exception exception) when (exception is InvalidDataException or OperationCanceledException
                or HttpRequestException or IOException or JsonException or FormatException)
            {
                if (Interlocked.Exchange(ref validationFailureReported, 1) == 0)
                {
                    using var activity = continuation();
                    var cancelled = exception is OperationCanceledException;
                    ValidationFailed(owner.logger, cancelled ? ValidationFailure.Cancelled : failure);
                    activity.Complete(cancelled ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
                }
                throw;
            }
        }

        private void ValidateResponse(byte[] bytes, Uri uri, HttpResponseMessage response, ref ValidationFailure failure)
        {
            failure = ValidationFailure.ExchangeState;
            ModelToolRequest active;
            lock (gate)
            {
                active = request ?? throw new InvalidDataException("Copilot sent outside a host exchange.");
                if (invalid || !sent || proposal is not null)
                { throw new InvalidDataException("Copilot response exceeds the current exchange."); }
            }
            var (parsed, nativeBytes) = CopilotToolTransport.Parse(bytes, uri.AbsolutePath,
                response.Content.Headers.ContentType?.MediaType, active, ref failure);
            var charge = Math.Max(nativeBytes, ModelToolProtocol.SerializeMessage(parsed).Length);
            if (charge > active.Budget.OutputUtf8Bytes)
            {
                failure = ValidationFailure.CanonicalOutputLimit;
                throw new InvalidDataException("Copilot response exceeds the current exchange.");
            }
            if (parsed is ModelClarificationQuestion)
            {
                if (asked)
                {
                    failure = ValidationFailure.RepeatedQuestion;
                    throw new InvalidDataException("Copilot repeated its clarification.");
                }
                asked = true;
            }
            if (parsed is ModelAssistantToolCalls batch
                && batch.Calls.Length > (context.Constraints?.MaximumCalls ?? ModelToolProtocol.MaximumCalls)
                    - callIds.Count + (asked ? 1 : 0))
            {
                failure = ValidationFailure.CallLimit;
                throw new InvalidDataException("Copilot exceeded the cumulative call limit.");
            }
            var ids = parsed is ModelAssistantToolCalls calls ? calls.Calls.Select(call => call.CallId)
                : parsed is ModelClarificationQuestion question ? [question.CallId!] : Array.Empty<string>();
            foreach (var id in ids)
            {
                if (!callIds.Add(id))
                {
                    failure = ValidationFailure.RepeatedCallId;
                    throw new InvalidDataException("Copilot repeated a tool call ID.");
                }
            }
            lock (gate)
            {
                outputCharge = charge;
                proposal = parsed;
                if (parsed is ModelFinalResponse) { ready.TrySetResult(parsed); }
            }
        }

        private static string NativeName(string capability) => capability is ModelToolProtocol.AskUserToolName or NotifyUserTool.Id
            ? capability : "kora_" + capability.Replace('.', '_');

        public ValueTask DisposeAsync()
        {
            lock (gate)
            {
                if (disposal is null || disposal.IsFaulted) { disposal = CloseAsync(); }
                return new(disposal);
            }
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD003",
            Justification = "Joins this transport's own exchange completion off the UI context before releasing its lease.")]
        private async Task CloseAsync()
        {
            Volatile.Write(ref closed, true);
            var startup = handler.CloseStartupAsync();
            var drained = drain.Close();
            var joined = false;
            try
            {
                await lifetime.CancelAsync().ConfigureAwait(false);
                await startup.ConfigureAwait(false);
                if (renewal is not null)
                {
                    await renewal.DisposeAsync().ConfigureAwait(false);
                    renewal = null;
                }
                if (client is not null)
                {
                    await client.StopAsync().ConfigureAwait(false);
                    await client.DisposeAsync().ConfigureAwait(false);
                }
                if (send is not null)
                {
                    try { await send.ConfigureAwait(false); }
                    catch (Exception exception) { LateOutputDiscarded(owner.logger, exception.GetType().Name); }
                }
                Task? active;
                lock (gate) { active = exchange?.Task; }
                if (active is not null) { await active.ConfigureAwait(false); }
                await drained.ConfigureAwait(false);
                joined = true;
            }
            finally
            {
                if (joined)
                {
                    http.Dispose();
                    files?.Dispose();
                    lifetime.Dispose();
                    owner.toolTurn = null;
                    Volatile.Write(ref owner.occupied, 0);
                    if (invalid && handler.ModelCalls != 0)
                    { FirstModelResponse(owner.logger, handler.FirstResponseStage, handler.FirstStatusCode); }
                    if (handler.Denied) { RequestBlocked(owner.logger, handler.FirstRefusal, handler.ModelCalls); }
                }
                else { StopUnconfirmed(owner.logger); }
            }
        }
    }
#pragma warning restore MCPSDK001
}
