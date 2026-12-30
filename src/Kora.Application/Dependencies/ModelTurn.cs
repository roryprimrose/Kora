using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Application.Dependencies;

/// <summary>A single-use host capability. Its provider, envelope and authority cannot be replaced by a caller.</summary>
public sealed class ModelTurn : IAsyncDisposable
{
    private readonly Lock toolIoGate = new();
    private readonly CancellationTokenSource toolIoCancellation = new();
    private readonly TaskCompletionSource toolIoJoined = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int ownedToolIo;
    private bool toolIoClosed;
    private Task? toolIoClosure;
    private int ioDisposed;
    internal bool ConsequentialToolDispatched { get; set; }
    private int visibilityRequested;
    internal bool VisibilityRequested => Volatile.Read(ref visibilityRequested) != 0;
    internal bool IsConversationRetry { get; set; }
    internal bool TryRequestVisibility() => Interlocked.Exchange(ref visibilityRequested, 1) == 0;
    internal string? RecordedNotice { get; set; }
    internal Hosting.ScheduledConversation? Scheduled { get; init; }
    internal CancellationToken ToolIoToken => toolIoCancellation.Token;
    internal IDisposable? EnterToolIo()
    {
        lock (toolIoGate)
        {
            if (toolIoClosed) { return null; }
            ownedToolIo++;
            return new ToolIoLease(this);
        }
    }
    internal Task CloseToolIoAsync()
    {
        lock (toolIoGate) { return toolIoClosure ??= CloseToolIoCoreAsync(); }
    }
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD003",
        Justification = "Joins this turn's host-owned callback barrier; continuations are asynchronous.")]
    private async Task CloseToolIoCoreAsync()
    {
        lock (toolIoGate)
        {
            toolIoClosed = true;
            if (ownedToolIo == 0) { toolIoJoined.TrySetResult(); }
        }
        try { await toolIoCancellation.CancelAsync().ConfigureAwait(false); }
        finally { await toolIoJoined.Task.ConfigureAwait(false); }
    }
    public async ValueTask DisposeAsync()
    {
        try { await CloseToolIoAsync().ConfigureAwait(false); }
        finally
        {
            if (Interlocked.Exchange(ref ioDisposed, 1) == 0) { toolIoCancellation.Dispose(); }
        }
    }
    private sealed class ToolIoLease(ModelTurn owner) : IDisposable
    {
        private int disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) { return; }
            lock (owner.toolIoGate)
            {
                owner.ownedToolIo--;
                if (owner.toolIoClosed && owner.ownedToolIo == 0) { owner.toolIoJoined.TrySetResult(); }
            }
        }
    }
    private readonly Lock observationGate = new();
    private readonly List<Kora.Core.Conversation.RetainedLocalObservation> observations = [];
    internal bool RetainLocalObservations { get; set; }
    internal bool RetainsLocalObservations => RetainLocalObservations && ConversationTarget is not null
        && Context.ToolMode is ModelToolMode.ReadOnly or ModelToolMode.InteractiveConversation
        && Provenance.Selection.Provider == ModelProviderIdentity.Ollama
        && Provenance.Request.InvocationId is null;

    internal void CaptureObservation(string id, string input, Kora.Core.Tools.CapabilityReply reply, DateTimeOffset observedAt)
    {
        lock (observationGate)
        {
            if (!IsRunning || observations.Count >= ModelToolProtocol.MaximumCalls)
            { throw new InvalidDataException("The owning observation turn is closed or its bound was exceeded."); }
            observations.Add(Kora.Core.Conversation.RetainedLocalObservation.Capture(id, input, reply, observedAt));
        }
    }

    internal Kora.Core.Conversation.RetainedLocalObservations? SnapshotObservations()
    {
        lock (observationGate)
        {
            return observations.Count == 0 ? null : new(1, [.. observations]);
        }
    }

    private int used;
    private bool running;
    private int retirementReason;
    private int forbiddenToolAttempt;
    private int toolCalls;
    internal bool TryAdmitTool() => Interlocked.Increment(ref toolCalls) <=
        (Context.WebPages?.MaximumCalls ?? Context.Constraints?.MaximumCalls ?? ModelToolProtocol.MaximumCalls);
    internal bool HasForbiddenToolAttempt => Volatile.Read(ref forbiddenToolAttempt) != 0;
    internal void RejectToolAttempt() => Interlocked.Exchange(ref forbiddenToolAttempt, 1);
    internal ModelTurnReason RetirementReason => (ModelTurnReason)Volatile.Read(ref retirementReason);
    internal Action? AuthorityRetired { get; set; }
    internal void Retire(ModelTurnReason reason)
    {
        if (Interlocked.CompareExchange(ref retirementReason, (int)reason, (int)ModelTurnReason.None)
            == (int)ModelTurnReason.None)
        { AuthorityRetired?.Invoke(); }
    }
    internal bool IsRunning
    {
        get => Volatile.Read(ref running) && RetirementReason == ModelTurnReason.None;
        set => Volatile.Write(ref running, value);
    }
    internal ModelTurn(Guid owner, HostActivity issuer, ModelTurnProvenance provenance, ModelContextEnvelope context,
        byte[] wire, HostRevision sessionGeneration, HostRevision taskRevision,
        long controlRevision, ModelProviderRegistration registration, TimeProvider? time = null)
    {
        Owner = owner;
        Issuer = issuer;
        Provenance = provenance;
        Context = context;
        Wire = wire;
        SessionGeneration = sessionGeneration;
        TaskRevision = taskRevision;
        ControlRevision = controlRevision;
        Registration = registration;
        Lifetime = new(provenance.Request, time ?? TimeProvider.System);
    }

    public ModelTurnProvenance Provenance { get; }

    /// <summary>
    /// Pauses every clock of this turn (context expiry, runtime and transport deadlines and ordinary check-ins)
    /// until the returned scope is disposed. Wrap a blocking permission card opened from inside this turn:
    /// <c>using (turn.BeginHostWait()) { await card; }</c>. It confers no authority and never renews admission.
    /// </summary>
    public IDisposable BeginHostWait() => Lifetime.BeginHostWait();

    internal ModelTurnLifetime Lifetime { get; }
    public ProviderProfileTuple? Profile { get; internal set; }
    internal ProviderModelBinding? CapturedModelBinding { get; set; }
    internal (ProviderProfileTuple Profile, ProviderModelBinding Binding)? CapturedProfile =>
        Profile is { } profile && CapturedModelBinding is { } binding ? (profile, binding) : null;
    internal bool ProviderStarted { get; set; }
    public long? SessionPolicyRevision { get; internal set; }
    internal Guid Owner { get; }
    internal HostActivity Issuer { get; }
    internal ModelContextEnvelope Context { get; }
    internal byte[] Wire { get; }
    internal HostRevision SessionGeneration { get; }
    internal HostRevision TaskRevision { get; set; }
    internal Kora.Core.Storage.SessionWorkspaceEntry? ConversationTarget { get; set; }
    internal long ControlRevision { get; }
    internal ModelProviderRegistration Registration { get; set; }
    internal ModelProviderPolicy? Policy { get; set; }
    internal ModelProviderMode? EffectiveProviderMode { get; set; }
    internal ModelTurnResult? TerminalResult { get; set; }
    internal bool ContextCurrent(TimeProvider time) =>
        time.GetUtcNow() >= Context.CreatedAt && time.GetUtcNow() < Lifetime.Extend(Context.ExpiresAt);
    internal Kora.Core.Conversation.SubmittedAnswerContext? SubmittedContext { get; set; }
    internal Kora.Core.Conversation.ConversationResourceLineage? ResourceLineage { get; set; }
    internal LocalUnavailableObservation? LocalUnavailable { get; set; }
    internal RuntimeResourceAllocator.Lease? ResourceLease { get; set; }
    internal bool ResourceDispatched { get; set; }
    internal Kora.Application.Hosting.ConversationQuestionContinuation? QuestionContinuation { get; set; }
    // Offering ask_user in ordinary Ollama or Copilot chat does not make the entire turn a clarification.
    // The question itself still enforces its original expiry before presentation and consumption.
    internal bool RequiresFixedTurnForQuestions => QuestionContinuation is not null
        && (Context.ToolMode != ModelToolMode.InteractiveConversation
            || Provenance.Selection.Provider is not (ModelProviderIdentity.Ollama or ModelProviderIdentity.Copilot));
    internal Func<ModelAnswerUpdate, CancellationToken, ValueTask>? PublishAnswer { get; set; }
    internal Func<CancellationToken, ValueTask<ModelTurnReason>>? ValidateAnswerCommit { get; set; }
    internal LocalRequestProfileReview? RequestProfileReview { get; set; }
    internal Action<Kora.Core.Conversation.ConversationExecutionStep>? PublishExecutionStep { get; set; }
    internal Action<Kora.Core.Conversation.ConversationResourceStatus>? PublishResourceStatus { get; set; }
    internal bool TryUse() => Interlocked.Exchange(ref used, 1) == 0;
}