using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Tools;

using ScriptTool = Kora.Core.Scripts.ConversationScriptTool;

namespace Kora.Application.Scripts;

/// <summary>
/// Owns one model-written script run within an ordinary conversation turn. The user always reviews the whole script and
/// the model's stated purpose first; the run then uses the same script host, permissions, audit and time limit as a
/// built-in skill, and its bounded result returns to the same turn.
/// </summary>
public sealed class ConversationScriptTool(ScriptRunWorkflow workflow, TimeProvider time)
{
    /// <summary>The same limit as a built-in skill; it pauses while Kora waits for the user's answers.</summary>
    public static readonly TimeSpan TimeLimit = TimeSpan.FromMinutes(2);

    private readonly ScriptRunWorkflow workflow = workflow;
    private readonly TimeProvider time = time;
    private Binding? binding;

    /// <summary>
    /// Binds the native review presenter, the Readiness observation of PowerShell 7 and where a finished run is shown.
    /// The tool is offered to models only while PowerShell 7 is ready.
    /// </summary>
    public void BindPresenter(Func<ScriptPermissionReview, HostRevision, Func<bool>, CancellationToken,
        Task<ScriptPermissionPresentation>> present, Func<bool> ready, Action<ScriptRunReport> publish)
    {
        ArgumentNullException.ThrowIfNull(present);
        ArgumentNullException.ThrowIfNull(ready);
        ArgumentNullException.ThrowIfNull(publish);
        Volatile.Write(ref binding, new(present, ready, publish));
    }

    internal bool IsAvailable => Volatile.Read(ref binding) is { } bound && bound.Ready();

    internal Invocation Bind(ModelTurn turn, Func<bool> current) =>
        new(this, turn, current, Volatile.Read(ref binding)
            ?? throw new InvalidOperationException("The native script reviewer is unavailable."));

    internal sealed record Binding(Func<ScriptPermissionReview, HostRevision, Func<bool>, CancellationToken,
        Task<ScriptPermissionPresentation>> Present, Func<bool> Ready, Action<ScriptRunReport> Publish);

    internal sealed class Invocation(ConversationScriptTool owner, ModelTurn turn, Func<bool> current, Binding bound)
        : IDisposable, IConversationAttemptBinding
    {
        private int invoked;
        private bool joined;
        private bool retired;
        private bool Current => !retired && current() && turn.ContextCurrent(owner.time);

        internal async ValueTask<CapabilityReply> InvokeAsync(string input, CancellationToken token)
        {
            // The script and result limits follow the reply size this turn captured when it started.
            var budget = ModelToolProtocol.TurnOutputUtf8Bytes(turn.Context.Constraints);
            var parsed = CapabilityInputPolicy.Read(ScriptTool.DescriptorFor(budget), input);
            if (parsed.DenialReason is { } reason) { return new(CapabilityOutcome.Denied, reason); }
            if (joined || !Current || Interlocked.Exchange(ref invoked, 1) != 0)
            { return new(CapabilityOutcome.Denied, "model-script-invocation-retired"); }
            var original = turn.Provenance.Request;
            var invocation = new HostId<InvocationIdentity>(Guid.NewGuid());
            var request = new HostRequest(original.RequestId, original.SessionId, original.TaskId, original.Origin, invocation);
            var script = parsed.Script!;
            var identity = ScriptIdentity.ForModelText(turn.Provenance.Selection.Provider == ModelProviderIdentity.Claude
                ? "Claude" : "the on-device model", script.Script, script.Purpose, turn.Profile?.Model.Value);
            // The host's own Readiness check decides whether PowerShell 7 can run; an unready run never reaches review.
            var run = new ScriptRunRequest(request, identity, new(identity.Name, script.Script, TimeLimit),
                (review, admitted, cancellation) => bound.Present(review, turn.SessionGeneration,
                    () => Current && admitted(), cancellation),
                () => Current) { ExecutionAdmitted = AdmitExecutionAsync };
            ScriptRunReport report;
            using (turn.BeginHostWait())
            {
                try { report = await owner.workflow.RunAsync(run, token).ConfigureAwait(false); }
                catch (Exception exception) when (exception is IOException or InvalidOperationException)
                { return new(CapabilityOutcome.Failed, "model-script-run-failed"); }
            }
            if (Current && turn.Scheduled is null) { bound.Publish(report); }
            var reply = ScriptTool.CreateReply(report.Result, budget);
            return reply with
            { ResourceUse = ConversationResourceResultUse.CreateScript(turn.Provenance, invocation, reply, budget) };
        }

        /// <summary>Set by the owning model host; a conversation turn without it can never start a script.</summary>
        internal Func<Func<bool>, CancellationToken, ValueTask<string?>>? EffectBoundary { get; set; }

        // Throwing before the host sends "start" stops the reviewed script without claiming the user declined it.
        private async ValueTask AdmitExecutionAsync(CancellationToken token)
        {
            turn.ConsequentialToolDispatched = true;
            if (turn.ConversationTarget is null) { return; }
            if (EffectBoundary is not { } boundary || await boundary(() => Current, token).ConfigureAwait(false) is not null)
            { throw new InvalidOperationException("The conversation could not be kept out of recovery before the script ran."); }
        }

        internal ValueTask<bool> ValidateAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult(Current);
        }

        public ValueTask JoinAsync()
        {
            joined = true;
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }

        public void Dispose() => retired = true;
    }
}
