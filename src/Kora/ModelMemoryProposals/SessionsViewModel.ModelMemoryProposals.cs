using Kora.Application.Memory.ModelProposals;
using Kora.Core.Conversation;
using Kora.Core.Memory;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private ModelMemoryProposalReview? modelMemoryReview;
    private long modelMemoryReviewEpoch;
    public bool CanReviewModelMemoryProposal => CanReadConversation && access.CanControl
        && selected?.Authority.IsActive == true && !conversationSourceHeld && memories is not null;
    public bool CanAcceptModelMemoryProposal => CanReviewModelMemoryProposal && modelMemoryReview?.CanAccept == true;
    public bool CanRejectModelMemoryProposal => CanReviewModelMemoryProposal && modelMemoryReview?.CanReject == true;
    public bool CanAdmitModelMemoryProposal => CanReviewModelMemoryProposal && modelMemoryReview?.CanAdmit == true;
    public string ModelMemoryProposalDescription => modelMemoryReview?.Description ?? string.Empty;
    private long preparingModelMemoryEpoch = -1;
    public bool IsModelMemoryProposalActive => modelMemoryReview is not null
        || preparingModelMemoryEpoch == Volatile.Read(ref modelMemoryReviewEpoch);

    public Task ReviewModelMemoryProposalAsync(ConversationMessage message,
        RequestOrigin origin = RequestOrigin.LocalUi, Func<bool>? admitted = null)
    {
        if (!CanReadConversation) { return Task.CompletedTask; }
        var epoch = RetireModelMemoryProposal();
        preparingModelMemoryEpoch = epoch;
        NotifyModelMemoryProposal();
        return RunConversationAsync(async (target, live) =>
        {
            try
            {
                if (memories is null || !access.CanControl || !target.Authority.IsActive || conversationSourceHeld
                    || !ObservedConversationMessages.Any(row => ReferenceEquals(row, message)))
                { throw new InvalidOperationException("Select the exact retained ASSISTANT answer in this Active session."); }
                var page = conversationPage;
                var completed = completedConversationMessage;
                bool Current() => Volatile.Read(ref modelMemoryReviewEpoch) == epoch
                    && live() && access.CanControl && !conversationSourceHeld
                    && admitted?.Invoke() != false
                    && ReferenceEquals(page, conversationPage) && ReferenceEquals(completed, completedConversationMessage);
                var review = await memories.ReviewModelProposalAsync(target, message, Current, lifetime.Token);
                if (!Current()) { review.Dispose(); throw new OperationCanceledException("Model-memory source revoked."); }
                modelMemoryReview = review;
                conversationStatus = "Check the suggested memory and where it came from, below. "
                    + "Accept it, then save it. Nothing has been saved yet.";
            }
            finally
            {
                if (preparingModelMemoryEpoch == epoch) { preparingModelMemoryEpoch = -1; }
                OnPropertyChanged(nameof(IsModelMemoryProposalActive));
            }
        }, origin: origin, requireOriginalInput: true);
    }

    public Task AcceptModelMemoryProposalAsync() => ActOnModelMemoryProposalAsync(admit: false, accept: true);
    public Task RejectModelMemoryProposalAsync() => ActOnModelMemoryProposalAsync(admit: false, accept: false);
    public Task AdmitModelMemoryProposalAsync() => ActOnModelMemoryProposalAsync(admit: true, accept: false);

    private async Task<MemoryResult?> ActOnModelMemoryProposalAsync(bool admit, bool accept,
        RequestOrigin origin = RequestOrigin.LocalUi, Func<bool>? admitted = null)
    {
        MemoryResult? result = null;
        await RunConversationAsync(async (_, live) =>
        {
            if (!live() || admitted?.Invoke() == false)
            { throw new OperationCanceledException("The exact memory suggestion input changed."); }
            var review = modelMemoryReview ?? throw new InvalidOperationException("Review the exact model-memory proposal first.");
            result = await memories!.ActOnModelProposalAsync(review, admit, accept, lifetime.Token);
            conversationStatus = result.Outcome != MemoryOutcome.Succeeded
                ? $"{AssistantNameDisplay.Current.Name} couldn't save that memory (" + result.Outcome + ", " + result.Reason + "). Check this session's memories before trying again."
                : admit ? string.Empty
                : accept ? "Accepted but not saved yet. Save it, reject it, or cancel."
                : string.Empty;
            if (admit || !accept || result.Outcome != MemoryOutcome.Succeeded) { CancelModelMemoryProposal(); }
        }, origin: origin, requireOriginalInput: true);
        return result;
    }

    public void CancelModelMemoryProposal()
    {
        RetireModelMemoryProposal();
        NotifyModelMemoryProposal();
    }

    private long RetireModelMemoryProposal()
    {
        var epoch = Interlocked.Increment(ref modelMemoryReviewEpoch);
        modelMemoryReview?.Dispose();
        modelMemoryReview = null;
        return epoch;
    }

    private void NotifyModelMemoryProposal()
    {
        if (modelMemoryReview is { Current: false })
        {
            modelMemoryReview.Dispose();
            modelMemoryReview = null;
        }
        OnPropertyChanged(nameof(CanReviewModelMemoryProposal));
        OnPropertyChanged(nameof(CanAcceptModelMemoryProposal));
        OnPropertyChanged(nameof(CanRejectModelMemoryProposal));
        OnPropertyChanged(nameof(CanAdmitModelMemoryProposal));
        OnPropertyChanged(nameof(ModelMemoryProposalDescription));
        OnPropertyChanged(nameof(IsModelMemoryProposalActive));
    }
}
