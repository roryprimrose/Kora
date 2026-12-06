using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.Windows.Storage;

namespace Kora;

// The live desktop gate can only narrow durable authority, including inside the serialized transition.
internal sealed class NativeInteractionStore(IHostInteractionStore store, Func<bool> canInteract,
    Func<IHostInteractionStore?>? volatileQuestionStore = null,
    Func<HostRequest, Func<bool>?>? captureQuestionInput = null) : IHostInteractionStore
{
    public ValueTask<HostInteractionDecision> TransactAsync(HostRequest request,
        Func<HostInteractionSnapshot, HostInteractionCommit> transition, CancellationToken cancellationToken)
    {
        var input = captureQuestionInput?.Invoke(request);
        var selectedStore = volatileQuestionStore?.Invoke() ?? store;
        var requiresInput = false;
        HostInteractionCommit Transition(HostInteractionSnapshot snapshot)
        {
            // Creating passive attention is permitted; operating an existing pending question requires
            // the original selected-session admission, rechecked inside the serialized transition.
            var pending = snapshot.Questions.Any(question => question.Key.Request == request
                && question.Status == QuestionStatus.Pending);
            requiresInput = pending;
            var gated = canInteract() && (!pending || input?.Invoke() != false) ? snapshot : snapshot with
            {
                Policy = snapshot.Policy with { IsUnlocked = false, OtherMandatoryGatesSatisfied = false },
            };
            var commit = transition(gated);
            return commit with { Snapshot = commit.Snapshot with { Policy = snapshot.Policy } };
        }
        if (input is null) { return selectedStore.TransactAsync(request, Transition, cancellationToken); }
        if (selectedStore is not WindowsSqliteHostInteractionStore native)
        { throw new InvalidOperationException("Selected-session question input requires the authoritative native commit gate."); }
        return native.TransactAsync(request, Transition, () => !requiresInput || input(), cancellationToken);
    }
}
