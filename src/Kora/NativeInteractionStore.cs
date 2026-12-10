using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.Windows.Storage;
using BackgroundQuestionAdmission = Kora.ResponseWindow.BackgroundQuestionAdmission;

namespace Kora;

// The live desktop gate can only narrow durable authority, including inside the serialized transition.
internal sealed class NativeInteractionStore(IHostInteractionStore store, Func<bool> canInteract,
    Func<IHostInteractionStore?>? volatileQuestionStore = null,
    Func<HostRequest, Func<bool>?>? captureQuestionInput = null,
    Func<HostRequest, BackgroundQuestionAdmission?>? captureBackgroundAnswer = null) : IHostInteractionStore
{
    public ValueTask<HostInteractionDecision> TransactAsync(HostRequest request,
        Func<HostInteractionSnapshot, HostInteractionCommit> transition, CancellationToken cancellationToken)
    {
        var input = captureQuestionInput?.Invoke(request);
        var background = captureBackgroundAnswer?.Invoke(request);
        var selectedStore = volatileQuestionStore?.Invoke() ?? store;
        var requiresInput = false;
        HostInteractionCommit Transition(HostInteractionSnapshot snapshot)
        {
            // Creating passive attention is permitted; operating an existing pending question requires
            // the original selected-session admission, rechecked inside the serialized transition.
            var pending = snapshot.Questions.Any(question => question.Key.Request == request
                && question.Status == QuestionStatus.Pending);
            requiresInput = pending;
            var backgroundAdmitted = background?.Claim(request, snapshot) == true;
            var gated = canInteract() && (!pending || input?.Invoke() != false || backgroundAdmitted) ? snapshot : snapshot with
            {
                Policy = snapshot.Policy with { IsUnlocked = false, OtherMandatoryGatesSatisfied = false },
            };
            var commit = transition(gated);
            if (background is not null && (!backgroundAdmitted || !background.Matches(commit)))
            { throw new InvalidOperationException("The exact single-use background decision admission was refused."); }
            return commit with { Snapshot = commit.Snapshot with { Policy = snapshot.Policy } };
        }
        if (input is null && background is null) { return selectedStore.TransactAsync(request, Transition, cancellationToken); }
        if (selectedStore is not WindowsSqliteHostInteractionStore native)
        { throw new InvalidOperationException("Selected-session question input requires the authoritative native commit gate."); }
        return native.TransactAsync(request, Transition,
            () => !requiresInput || (background is not null ? background.Current() : input!.Invoke()), cancellationToken);
    }
}
