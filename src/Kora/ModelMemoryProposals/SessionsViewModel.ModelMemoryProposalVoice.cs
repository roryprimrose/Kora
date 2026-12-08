using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Memory;
using Kora.Core.Memory.ModelProposals;
using SuggestionOperation = Kora.Core.Commands.ModelMemoryProposalVoiceCommand.OperationKind;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    internal async Task<bool> BindModelMemoryProposalVoiceAsync(MainViewModel.ModelMemoryProposalVoiceCapture capture)
    {
        var target = RequireSelected();
        var source = ObservedConversationMessages.Where(message =>
            message.HasAssistantResponse).MaxBy(message => message.Sequence);
        if (source is null || !CanReviewModelMemoryProposal || !capture.IsAdmitted
            || !ReferenceEquals(target, capture.Conversation.Target)) { return false; }
        var page = conversationPage;
        var completed = completedConversationMessage;
        var selection = selectionEpoch;
        var control = access.ControlRevision;
        bool SourceCurrent() => !closed && capture.HasAuthority && access.CanInspect && access.CanControl
            && access.ControlRevision == control && selectionEpoch == selection && selected == target
            && target.Authority.IsActive && !conversationSourceHeld
            && ReferenceEquals(page, conversationPage) && ReferenceEquals(completed, completedConversationMessage)
            && ReferenceEquals(source, ObservedConversationMessages.Where(message =>
                message.HasAssistantResponse).MaxBy(message => message.Sequence));
        await ReviewModelMemoryProposalAsync(source, RequestOrigin.ActivatedVoice, () => SourceCurrent() && capture.IsAdmitted);
        var review = modelMemoryReview;
        bool Current() => SourceCurrent() && ReferenceEquals(modelMemoryReview, review) && review?.Current == true;
        if (review is null || !Current()) { CancelModelMemoryProposal(); return false; }
        var classification = ModelMemoryProposal.Parse(source.AssistantResponse!.Body).ContentClass;
        var readback = (target.Metadata?.Name.Value ?? "Unnamed conversation") + ". "
            + $"The memory suggestion comes from {AssistantNameDisplay.Current.Name}'s latest answer on the displayed page. "
            + "Classification: " + classification + ". Scope: this Session only. "
            + "The complete value and source are shown on screen and are never spoken. "
            + "Accept alone saves nothing. Save writes this exact session-only memory without granting use, "
            + "tools or hosted disclosure. This review expires after 60 seconds. ";
        async Task<bool> Execute(SuggestionOperation operation)
        {
            if (!Current() || !capture.IsAdmitted) { return false; }
            var result = await ActOnModelMemoryProposalAsync(operation == SuggestionOperation.Save,
                operation == SuggestionOperation.Accept, RequestOrigin.ActivatedVoice,
                () => SourceCurrent() && capture.IsAdmitted);
            return result?.Outcome == MemoryOutcome.Succeeded && SourceCurrent();
        }
        if (!capture.TryBind(Current, Execute, CancelModelMemoryProposal, readback)) { CancelModelMemoryProposal(); return false; }
        return true;
    }
}
