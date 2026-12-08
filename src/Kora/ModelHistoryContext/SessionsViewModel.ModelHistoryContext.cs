using Kora.Application.Hosting.ModelHistoryContext;
using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using MixedOperation = Kora.Core.Commands.MixedContextVoiceCommand.OperationKind;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private ModelHistoryContextSource? modelHistorySource;
    private long modelHistoryContextEpoch;
    public bool CanOpenModelHistoryContext => CanCompose && !assistantReply
        && SelectedAnswerRecord?.AssistantResponse is { } answer && ModelHistoryContextProposal.IsAdvisory(answer.Body);
    public string ModelHistoryContextQuestion => modelHistorySource is { IsCurrent: true } source
        ? "Your original message (" + source.Origin + "). Answered on this device, without tools:\n" + source.OriginalQuestion
        : string.Empty;
    internal bool HasModelHistoryContext => historyContextOpen && modelHistorySource?.IsCurrent == true;

    internal Task OpenModelHistoryContextAsync(Func<bool>? presenterAdmission = null,
        RequestOrigin origin = RequestOrigin.LocalUi) =>
        RunConversationAsync(async (target, live) =>
        {
            ClearHistoryContext();
            var message = SelectedAnswerRecord;
            if (assistantReply || !access.CanControl || conversationSourceHeld
                || message?.AssistantResponse is null
                || !ObservedConversationMessages.Any(row => ReferenceEquals(row, message)))
            { throw new InvalidOperationException("Select the exact retained model history advisory in this Active conversation."); }
            var page = conversationPage;
            var completed = completedConversationMessage;
            var epoch = modelHistoryContextEpoch;
            var buffer = composerBufferRevision;
            var selection = answerSelectionRevision;
            bool Original() => live() && access.CanControl && !assistantReply && !conversationSourceHeld
                && modelHistoryContextEpoch == epoch && composerBufferRevision == buffer
                && answerSelectionRevision == selection && ReferenceEquals(SelectedAnswerRecord, message)
                && ReferenceEquals(page, conversationPage) && ReferenceEquals(completed, completedConversationMessage)
                && presenterAdmission?.Invoke() != false;
            var source = await conversation!.BindModelHistoryContextAsync(target, message, Original, lifetime.Token);
            if (!Original()) { source.Dispose(); throw new OperationCanceledException("The exact advisory selection changed."); }
            modelHistorySource = source;
            historyContextOpen = true;
            historyContextControl = access.ControlRevision;
            historyContextSelectionEpoch = selectionEpoch;
            historyContextCandidates = ConversationMessages
                .Where(row => row.Outcome is not null && row.Sequence < message.Sequence)
                .SelectMany(row => row.AssistantResponse is null
                    ? new[] { new HistoryContextCandidate(new(row, ConversationHistoryRole.User)) }
                    : new[] { new HistoryContextCandidate(new(row, ConversationHistoryRole.User)),
                        new HistoryContextCandidate(new(row, ConversationHistoryRole.Assistant)) }).ToArray();
            conversationStatus = $"Choose which earlier messages {AssistantNameDisplay.Current.Name} can use. Nothing is chosen or sent yet. "
                + "Your unsent message is unchanged.";
        }, origin: origin);

    internal async Task OpenModelHistoryContextVoiceAsync(Func<bool> admitted)
    {
        if (HostActivity.RequireCurrent().Request.Origin != RequestOrigin.ActivatedVoice
            || !admitted() || !CanCompose || assistantReply)
        { throw new ConversationRecoveryException("Choose an Active conversation in Sessions and read it before opening advisory context by voice."); }
        var advisory = ConversationMessages.Where(message => message.AssistantResponse is { } answer
            && ModelHistoryContextProposal.IsAdvisory(answer.Body)).MaxBy(message => message.Sequence)
            ?? throw new ConversationRecoveryException("There is no retained model history advisory on this displayed conversation page. Nothing was sent.");
        SelectedAnswerRecord = advisory;
        await OpenModelHistoryContextAsync(admitted, RequestOrigin.ActivatedVoice);
        if (!admitted() || !HasModelHistoryContext)
        { throw new ConversationRecoveryException("The exact advisory selection could not be opened. Read the conversation and try again. Nothing was sent."); }
    }

    internal Func<bool> CaptureModelHistoryContextVoiceCurrent()
    {
        var source = modelHistorySource;
        var candidates = historyContextCandidates;
        return () => source is not null && ReferenceEquals(modelHistorySource, source)
            && ReferenceEquals(historyContextCandidates, candidates) && HasModelHistoryContext
            && !conversationHeld && !conversationSourceHeld;
    }

    internal async Task<MainViewModel.MixedContextVoiceResult> ExecuteModelHistoryContextVoiceAsync(
        MixedContextVoiceCommand command, Func<bool> admitted)
    {
        if (HostActivity.RequireCurrent().Request.Origin != RequestOrigin.ActivatedVoice
            || !command.IsActivated || !admitted() || !HasModelHistoryContext || !CanSelectHistoryContext)
        { throw new ConversationRecoveryException("The advisory context selection changed. Open and review it again. Nothing was confirmed."); }
        switch (command.Operation)
        {
            case MixedOperation.History:
                if (command.Positions.Count == 0 || command.Positions.Any(number => number <= 0 || number > historyContextCandidates.Length))
                { throw new ConversationRecoveryException("That number is not in the displayed advisory context list. Choose its visible message numbers."); }
                SelectHistoryContext(command.Positions.Select(number => historyContextCandidates[number - 1]));
                return new("Earlier whole messages selected for the original question. Nothing was sent.");
            case MixedOperation.Review:
                if (!CanReviewHistoryContext)
                { throw new ConversationRecoveryException("Select earlier whole message numbers before reviewing the original question."); }
                await ReviewHistoryContextAsync();
                var source = modelHistorySource;
                var review = historyContextReview;
                bool Current() => admitted() && source is not null && ReferenceEquals(modelHistorySource, source)
                    && source.IsCurrent && review is not null && ReferenceEquals(historyContextReview, review) && review.IsCurrent;
                if (!Current())
                { throw new ConversationRecoveryException("The complete advisory context review could not be prepared. Nothing was sent."); }
                var text = (selected?.Metadata?.Name.Value ?? "Unnamed conversation") + ". "
                    + $"{historyContextSelection.Length} earlier messages selected. "
                    + $"Your original question is resubmitted unchanged under its original {source!.Origin} channel. "
                    + "LOCAL ONLY, NO TOOLS. Single use within the original 60-second advisory binding; reviewing does not renew it. "
                    + $"The answer uses the currently selected on-device model if installed and running; otherwise {AssistantNameDisplay.Current.Name} reports an explicit unavailable outcome. An answer is not guaranteed. "
                    + "Message bodies and the original question are shown on screen, not spoken. Your unsent message is unchanged. "
                    + "Say exactly confirm context answer or cancel context answer.";
                return new("Complete advisory context reviewed. Nothing was sent.", text, true) { ReviewCurrent = Current };
            case MixedOperation.Confirm:
                if (!CanConfirmHistoryContext)
                { throw new ConversationRecoveryException("Review the current advisory context before confirming. Nothing was sent."); }
                var previous = completedConversationMessage;
                await ConfirmHistoryContextAsync();
                return new(ReferenceEquals(previous, completedConversationMessage) || completedConversationMessage is null
                    ? "Advisory context answer did not complete. No answer claimed."
                    : completedConversationMessage.AssistantResponse is null
                        ? $"{AssistantNameDisplay.Current.Name} did not answer. Read the outcome in this conversation."
                        : $"{AssistantNameDisplay.Current.Name} answered. Read it in this conversation.");
            default:
                throw new ConversationRecoveryException("Advisory context uses only displayed history numbers and review, confirm or cancel context answer. The original question cannot be replaced.");
        }
    }

    internal void RefreshModelHistoryContextAvailability() => NotifyHistoryContext();

    internal bool IsModelHistoryContextSelected(HistoryContextCandidate candidate) =>
        historyContextSelection.Contains(candidate.Selection);

    internal void ReportModelHistoryContextFailure(Exception exception)
    {
        Failure(logger, exception.GetType().Name);
        ClearHistoryContext();
        conversationStatus = $"{AssistantNameDisplay.Current.Name} isn't sure whether that worked. Your unsent message is unchanged. Check the conversation before trying again.";
        NotifyConversation();
    }
}
