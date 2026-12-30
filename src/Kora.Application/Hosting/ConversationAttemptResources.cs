using Kora.Application.Dependencies;
using Kora.Core.Conversation;

namespace Kora.Application.Hosting;

internal sealed class ConversationAttemptResources(ModelTurnHost host, ModelTurn turn, bool ordinaryPrompt = false) : IAsyncDisposable
{
    private readonly List<IConversationAttemptBinding> sourceBindings = [];
    private Task? closure;
    private Task? disposal;
    private bool joined;
    private bool settlementRequired = true;

    internal void RetireWithoutSettlement()
    {
        if (closure is not null) { throw new InvalidOperationException("Attempt closure has already started."); }
        settlementRequired = false;
    }

    internal void OwnBinding(IConversationAttemptBinding? binding)
    {
        if (binding is not null) { sourceBindings.Add(binding); }
    }

    internal Task JoinAsync() => closure ??= CloseAsync();

    private async Task CloseAsync()
    {
        try
        {
            var callbacks = turn.CloseToolIoAsync();
            List<Exception> failures = [];
            if (settlementRequired && turn.ResourceLease is not null)
            {
                try { await host.JoinConversationResourcesAsync(turn, CancellationToken.None).ConfigureAwait(false); }
                catch (Exception failure) { failures.Add(failure); }
            }
            try { await callbacks.ConfigureAwait(false); }
            catch (Exception failure) { failures.Add(failure); }
            // Physical I/O ends before settlement; read-only source leases survive the final authority check.
            foreach (var binding in sourceBindings.AsEnumerable().Reverse())
            {
                try { await binding.JoinAsync().ConfigureAwait(false); }
                catch (Exception failure) { failures.Add(failure); }
            }
            if (failures.Count == 1) { throw failures[0]; }
            if (failures.Count != 0) { throw new AggregateException("Conversation I/O closure failed.", failures); }
            joined = settlementRequired;
        }
        catch (Exception failure)
        {
            host.QuarantineConversationBindings(turn, this, failure);
            throw;
        }
    }

    internal ConversationAttemptJoinProof Proof() => joined
        ? new(turn.Provenance, turn.SessionGeneration, turn.TaskRevision,
            turn.ConsequentialToolDispatched ? ConversationAttemptEffects.ConsequentialDispatchObserved
                : ConversationAttemptEffects.NoConsequentialDispatch,
            () => host.HasJoinedConversationLease(turn))
        {
            RetryModel = ordinaryPrompt && turn.CapturedProfile is { } captured
                ? new(captured.Profile.Model, captured.Profile.Reasoning, captured.Profile.Context, captured.Binding) : null,
        }
        : throw new InvalidOperationException("The complete attempt is not physically joined.");

    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());

    private async Task DisposeCoreAsync()
    {
        List<Exception> failures = [];
        try { await JoinAsync().ConfigureAwait(false); }
        catch (Exception failure) { failures.Add(failure); }
        foreach (var binding in sourceBindings.AsEnumerable().Reverse())
        {
            try { await binding.DisposeAsync().ConfigureAwait(false); }
            catch (Exception failure) { failures.Add(failure); }
        }
        try { await turn.DisposeAsync().ConfigureAwait(false); }
        catch (Exception failure) { failures.Add(failure); }
        if (failures.Count == 1) { throw failures[0]; }
        if (failures.Count != 0) { throw new AggregateException("Conversation resource disposal failed.", failures); }
    }
}
