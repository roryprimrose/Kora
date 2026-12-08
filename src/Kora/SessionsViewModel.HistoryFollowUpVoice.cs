using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using MixedOperation = Kora.Core.Commands.MixedContextVoiceCommand.OperationKind;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private RequestOrigin? historyFollowUpOrigin;
    private string historyFollowUpQuestion = string.Empty;
    private Func<bool>? historyFollowUpCurrent;

    public bool HasHistoryFollowUpVoice => historyFollowUpOrigin is RequestOrigin.ActivatedVoice;
    public string HistoryContextQuestion
    {
        get => HasHistoryFollowUpVoice ? historyFollowUpQuestion : ComposerBody;
        set
        {
            if (!HasHistoryFollowUpVoice) { ComposerBody = value; return; }
            if (!CanSelectHistoryContext) { return; }
            RetireHistoryContextReview();
            historyFollowUpQuestion = value;
            NotifyHistoryContext();
        }
    }

    internal Task OpenHistoryFollowUpVoiceAsync(Func<bool> admitted)
    {
        var origin = HostActivity.RequireCurrent().Request.Origin;
        if (origin != RequestOrigin.ActivatedVoice || !admitted() || !CanOpenHistoryContext || assistantReply)
        { throw new ConversationRecoveryException("Choose an Active conversation in Sessions and read it before opening a history follow-up. Nothing was sent."); }
        OpenHistoryContext();
        historyFollowUpOrigin = origin;
        var page = conversationPage;
        var completed = completedConversationMessage;
        historyFollowUpCurrent = () => ReferenceEquals(page, conversationPage)
            && ReferenceEquals(completed, completedConversationMessage) && !conversationHeld && !conversationSourceHeld;
        NotifyHistoryContext();
        return Task.CompletedTask;
    }

    internal Func<bool> CaptureHistoryFollowUpVoiceCurrent()
    {
        var candidates = historyContextCandidates;
        return () => HasHistoryFollowUpVoice && HasHistoryContext
            && ReferenceEquals(candidates, historyContextCandidates);
    }

    internal async Task<MainViewModel.MixedContextVoiceResult> ExecuteHistoryFollowUpVoiceAsync(
        MixedContextVoiceCommand command, Func<bool> admitted)
    {
        if (HostActivity.RequireCurrent().Request.Origin != RequestOrigin.ActivatedVoice
            || !command.IsActivated || !admitted() || !HasHistoryFollowUpVoice || !CanSelectHistoryContext)
        { throw new ConversationRecoveryException("The history follow-up selection changed. Open and review it again. Nothing was confirmed."); }
        switch (command.Operation)
        {
            case MixedOperation.History:
                if (command.Positions.Count == 0 || command.Positions.Any(number => number <= 0 || number > historyContextCandidates.Length))
                { throw new ConversationRecoveryException("That number is not in the displayed history list. Choose its visible message numbers."); }
                SelectHistoryContext(command.Positions.Select(number => historyContextCandidates[number - 1]));
                return new("Earlier whole messages selected. Nothing was sent.");
            case MixedOperation.Question:
                HistoryContextQuestion = command.Body!;
                return new("History follow-up question set for review only. Your unsent message is unchanged. Nothing was sent.");
            case MixedOperation.Review:
                if (!CanReviewHistoryContext)
                { throw new ConversationRecoveryException("Select earlier whole message numbers and set context question before reviewing."); }
                await ReviewHistoryContextAsync();
                var review = historyContextReview;
                bool Current() => admitted() && HasHistoryContext && review is not null
                    && ReferenceEquals(review, historyContextReview) && review.IsCurrent;
                if (!Current())
                { throw new ConversationRecoveryException("The complete history follow-up review could not be prepared. Nothing was sent."); }
                var text = (selected?.Metadata?.Name.Value ?? "Unnamed conversation") + ". "
                    + $"{historyContextSelection.Length} earlier messages selected. LOCAL ONLY, NO TOOLS. "
                    + "Single use within 60 seconds. "
                    + $"The answer uses the currently selected on-device model if installed and running; otherwise {AssistantNameDisplay.Current.Name} reports an explicit unavailable outcome. An answer is not guaranteed. "
                    + "Message bodies and the new question are shown on screen, not spoken. Your unsent message is unchanged. "
                    + "Say exactly confirm context answer or cancel context answer.";
                return new("Complete history follow-up reviewed. Nothing was sent.", text, true) { ReviewCurrent = Current };
            case MixedOperation.Confirm:
                if (!CanConfirmHistoryContext)
                { throw new ConversationRecoveryException("Review the current history follow-up before confirming. Nothing was sent."); }
                var previous = completedConversationMessage;
                await ConfirmHistoryContextAsync();
                return new(ReferenceEquals(previous, completedConversationMessage) || completedConversationMessage is null
                    ? "History follow-up did not complete. No answer claimed."
                    : completedConversationMessage.AssistantResponse is null
                        ? $"{AssistantNameDisplay.Current.Name} did not answer. Read the outcome in this conversation."
                        : $"{AssistantNameDisplay.Current.Name} answered. Read it in this conversation.");
            default:
                throw new ConversationRecoveryException("History follow-up uses only displayed context history numbers, context question, and review, confirm or cancel context answer. Memories, instructions and omit are not available here.");
        }
    }
}
