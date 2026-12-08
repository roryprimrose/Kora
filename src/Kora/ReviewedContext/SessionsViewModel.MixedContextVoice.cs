using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using MixedOperation = Kora.Core.Commands.MixedContextVoiceCommand.OperationKind;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    internal async Task OpenMixedContextVoiceAsync(Func<bool> admitted)
    {
        var origin = HostActivity.RequireCurrent().Request.Origin;
        if (origin != RequestOrigin.ActivatedVoice || !admitted() || !CanOpenMixedContext)
        { throw new ConversationRecoveryException("Choose an Active conversation in Sessions and read it before opening context by voice."); }
        if (!MemorySourceCurrent || !memoryListed)
        {
            await ListMemoriesAsync(origin);
            if (!admitted() || !MemorySourceCurrent || !memoryListed)
            { throw new ConversationRecoveryException("The session memory list could not be refreshed. Nothing was selected or sent."); }
        }
        if (deviceProfileMemory)
        { throw new ConversationRecoveryException("Choose SESSION memories in Sessions, not device-profile memories. Nothing was sent."); }
        OpenMixedContext(origin);
    }

    internal Func<bool> CaptureMixedContextVoiceCurrent()
    {
        var page = conversationPage;
        var completed = completedConversationMessage;
        var historyChoices = mixedHistoryChoices;
        var selection = selectionEpoch;
        return () => MixedCurrent && selectionEpoch == selection && ReferenceEquals(conversationPage, page)
            && ReferenceEquals(completedConversationMessage, completed) && ReferenceEquals(mixedHistoryChoices, historyChoices)
            && !conversationHeld && !conversationSourceHeld;
    }

    internal async Task<MainViewModel.MixedContextVoiceResult> ExecuteMixedContextVoiceAsync(
        MixedContextVoiceCommand command, Func<bool> admitted)
    {
        var origin = HostActivity.RequireCurrent().Request.Origin;
        if (origin != RequestOrigin.ActivatedVoice || !command.IsActivated || !admitted() || !CanEditMixedContext)
        { throw new ConversationRecoveryException("The private context selection changed. Open and review it again. Nothing was confirmed."); }
        T[] Rows<T>(IReadOnlyList<T> rows)
        {
            if (command.Positions.Count == 0 || command.Positions.Any(number => number <= 0 || number > rows.Count))
            { throw new ConversationRecoveryException("That number is not in the displayed context list. Open the selection and choose its visible numbers."); }
            return command.Positions.Select(number => rows[number - 1]).ToArray();
        }
        switch (command.Operation)
        {
            case MixedOperation.History:
                SelectMixedHistory(Rows(MixedHistoryChoices));
                return new("Whole history messages selected. Nothing was sent.");
            case MixedOperation.Memories:
                SelectMixedMemories(Rows(MixedMemoryChoices));
                return new("Session memories selected from their displayed metadata. Nothing was sent.");
            case MixedOperation.Instruction:
                if (command.Positions.Count != 1) { throw new ConversationRecoveryException("Choose one displayed instruction number."); }
                MixedInstruction = Rows(MixedInstructionChoices).Single();
                return new("One instruction selected. Nothing was sent.");
            case MixedOperation.Question:
                ConversationText.Validate(command.Body!, submission: true);
                MixedBody = command.Body!;
                return new("Question set for this review only. Your unsent message is unchanged.");
            case MixedOperation.Review:
                if (!CanReviewMixedContext)
                { throw new ConversationRecoveryException("Select history, one instruction, session memories and a question before reviewing."); }
                await ReviewMixedContextAsync(origin, admitted);
                return MixedVoiceReadback(admitted);
            case MixedOperation.Omit:
                var contribution = Rows(MixedContributions).Single();
                if (!contribution.CanOmit)
                { throw new ConversationRecoveryException("That whole contribution is required. Choose an optional contribution or cancel."); }
                await OmitMixedContributionAsync(contribution, admitted);
                return MixedVoiceReadback(admitted);
            case MixedOperation.Confirm:
                if (mixedReview?.Origin != RequestOrigin.ActivatedVoice)
                { throw new ConversationRecoveryException("This review was made on screen. Say review context answer for a fresh voice review before confirming."); }
                if (!CanConfirmMixedContext)
                { throw new ConversationRecoveryException("This review cannot be confirmed. Check its budget and current sources, then review again or cancel."); }
                ConversationSubmissionReceipt? receipt = null;
                await ConfirmMixedContextAsync(origin, value => receipt = value);
                return new(receipt is null ? "Context answer did not complete. No answer claimed."
                    : receipt.Message.AssistantResponse is null
                        ? $"{AssistantNameDisplay.Current.Name} did not answer. Read the outcome in this conversation."
                        : $"{AssistantNameDisplay.Current.Name} answered. Read it in this conversation.", Receipt: receipt);
            default:
                throw new ConversationRecoveryException("Use the displayed context numbers and the exact context answer commands. Nothing was confirmed.");
        }
    }

    private MainViewModel.MixedContextVoiceResult MixedVoiceReadback(Func<bool> admitted)
    {
        var review = mixedReview ?? throw new ConversationRecoveryException("The complete context review could not be prepared. Nothing was sent.");
        bool Current() => admitted() && ReferenceEquals(mixedReview, review) && review.Current
            && review.Origin == RequestOrigin.ActivatedVoice;
        if (!Current()) { throw new ConversationRecoveryException("The exact context review changed. Nothing was confirmed."); }
        var budget = review.CanConfirm ? $"{review.InputUtf8Bytes} of 32768 UTF-8 bytes"
            : $"OVER BUDGET: {review.InputUtf8Bytes} of 32768 UTF-8 bytes";
        var text = (review.Target.Metadata?.Name.Value ?? "Unnamed conversation") + ". "
            + $"{review.History.Length} earlier messages and {review.Memory.Selection.Length} session memories. "
            + "Instruction " + review.Instruction.Name + ". "
            + budget + $"; {review.Contributions.Length} of 16 evidence items. "
            + "LOCAL ONLY, NO TOOLS. Single use within the original two-minute source deadline. "
            + "Selected source bodies are not copied into new history; your new question and the answer follow this conversation's retention. "
            + $"The answer uses the currently selected on-device model if installed and running; otherwise {AssistantNameDisplay.Current.Name} reports an explicit unavailable outcome. An answer is not guaranteed. "
            + "Source bodies and your question are shown on screen, not spoken. "
            + (review.CanConfirm ? "Say exactly confirm context answer or cancel context answer."
                : "Confirmation is unavailable. Omit an optional whole numbered context item and inspect the fresh review, or cancel context answer.");
        return new("Complete context reviewed. Nothing was sent.", text, review.CanConfirm) { ReviewCurrent = Current };
    }
}
