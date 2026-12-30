using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private ConversationHistoryReview? historyContextReview;
    private ConversationHistorySelection[] historyContextSelection = [];
    private HistoryContextCandidate[] historyContextCandidates = [];
    private long historyContextEpoch;
    private long historyContextControl;
    private long historyContextSelectionEpoch;
    private bool historyContextOpen;

    private bool HistoryContextCurrent => !closed && access.CanInspect && access.CanControl
        && access.ControlRevision == historyContextControl && selectionEpoch == historyContextSelectionEpoch
        && modelHistorySource?.IsCurrent != false && historyFollowUpCurrent?.Invoke() != false;
    public IReadOnlyList<HistoryContextCandidate> HistoryContextCandidates =>
        HistoryContextCurrent && historyContextOpen ? historyContextCandidates : [];
    public string HistoryContextReviewText => historyContextReview?.Text ?? string.Empty;
    public string HistoryContextGuidance => CanConfirmHistoryContext
        ? "Check the earlier messages and your question before sending. Nothing has been sent yet."
        : HasModelHistoryContext && historyContextSelection.Length == 0
            ? "Choose which earlier messages to use. Your unsent message is unchanged."
            : string.Empty;
    internal bool HasHistoryContext => historyContextOpen && HistoryContextCurrent;
    public bool CanOpenHistoryContext => CanCompose && ConversationMessages.Any(message => message.Outcome is not null);
    public bool CanSelectHistoryContext => CanCompose && historyContextOpen && HistoryContextCurrent;
    public bool CanReviewHistoryContext => CanSelectHistoryContext
        && (modelHistorySource is not null || (historyFollowUpOrigin is not null ? historyFollowUpQuestion.Length != 0 : ComposerDirty))
        && historyContextSelection.Length != 0;
    public bool CanConfirmHistoryContext => CanSelectHistoryContext && historyContextReview?.IsCurrent == true;

    internal void OpenHistoryContext()
    {
        if (!CanOpenHistoryContext) { throw new InvalidOperationException("Read the exact conversation before selecting earlier messages."); }
        ClearHistoryContext();
        historyContextOpen = true;
        historyContextControl = access.ControlRevision;
        historyContextSelectionEpoch = selectionEpoch;
        historyContextCandidates = ConversationMessages.Where(message => message.Outcome is not null)
            .SelectMany(message => message.AssistantResponse is null
                ? new[] { new HistoryContextCandidate(new(message, ConversationHistoryRole.User)) }
                : new[] { new HistoryContextCandidate(new(message, ConversationHistoryRole.User)),
                    new HistoryContextCandidate(new(message, ConversationHistoryRole.Assistant)) })
            .Select((candidate, index) => candidate with { Number = index + 1 }).ToArray();
        NotifyHistoryContext();
    }

    internal void SelectHistoryContext(IEnumerable<HistoryContextCandidate> candidates)
    {
        if (!CanSelectHistoryContext) { return; }
        var selectedCandidates = candidates.ToArray();
        if (selectedCandidates.Any(candidate => !historyContextCandidates.Contains(candidate)))
        { throw new InvalidOperationException("Select only whole messages from this exact observed conversation page."); }
        RetireHistoryContextReview();
        historyContextSelection = selectedCandidates.Select(candidate => candidate.Selection).ToArray();
        NotifyHistoryContext();
    }

    public Task ReviewHistoryContextAsync() => RunConversationAsync(async (target, live) =>
    {
        if (!historyContextOpen || historyContextSelection.Length == 0)
        { throw new InvalidOperationException("Select earlier whole USER or ASSISTANT messages explicitly."); }
        RetireHistoryContextReview();
        var epoch = historyContextEpoch;
        var buffer = composerBufferRevision;
        var body = historyFollowUpOrigin is not null ? historyFollowUpQuestion : composerBody;
        var source = modelHistorySource;
        var voice = historyFollowUpOrigin;
        bool Original() => live() && historyContextOpen && HistoryContextCurrent && historyContextEpoch == epoch
            && (voice is not null || composerBufferRevision == buffer);
        var review = source is null
            ? await conversation!.ReviewHistoryAsync(target, body, historyContextSelection, Original, lifetime.Token,
                voice ?? RequestOrigin.LocalUi)
            : await conversation!.ReviewModelHistoryContextAsync(source, historyContextSelection, Original, lifetime.Token);
        if (!Original()) { review.Dispose(); throw new OperationCanceledException("Original history selection or new request changed."); }
        historyContextReview = review;
    }, origin: modelHistorySource?.Origin ?? historyFollowUpOrigin ?? RequestOrigin.LocalUi);

    public Task ConfirmHistoryContextAsync() => RunConversationAsync(async (_, live) =>
    {
        var review = historyContextReview ?? throw new InvalidOperationException("Review the exact selected history and request first.");
        var body = composerBody;
        var modelAdvisory = modelHistorySource is not null;
        var voiceFollowUp = historyFollowUpOrigin is not null;
        try
        {
            bool Original() => live() && HistoryContextCurrent && ReferenceEquals(historyContextReview, review);
            var receipt = await conversation!.SubmitHistoryAsync(review, Original, lifetime.Token);
            if (!live()) { throw new OperationCanceledException("Private conversation presentation changed."); }
            if (!modelAdvisory && !voiceFollowUp && string.Equals(composerBody, body, StringComparison.Ordinal))
            { composerBody = string.Empty; Interlocked.Increment(ref composerBufferRevision); }
            RememberUnsent();
            PublishConversationCompletion(receipt.Message);
            conversationStatus = receipt.Message.AssistantResponse is null
                ? TerminalConversationStatus(receipt)
                : string.Empty;
        }
        finally { ClearHistoryContext(); }
    }, submission: true, origin: modelHistorySource?.Origin ?? historyFollowUpOrigin ?? RequestOrigin.LocalUi);

    internal void ClearHistoryContext()
    {
        RetireHistoryContextReview();
        modelHistoryContextEpoch++;
        modelHistorySource?.Dispose();
        modelHistorySource = null;
        historyFollowUpOrigin = null;
        historyFollowUpQuestion = string.Empty;
        historyFollowUpCurrent = null;
        historyContextOpen = false;
        historyContextSelection = [];
        historyContextCandidates = [];
        NotifyHistoryContext();
    }

    private void RetireHistoryContextReview()
    {
        historyContextEpoch++;
        historyContextReview?.Dispose();
        historyContextReview = null;
    }

    internal void RefreshHistoryContextReview()
    {
        if (historyContextOpen && !HistoryContextCurrent
            || historyContextReview is { IsCurrent: false }) { ClearHistoryContext(); }
        NotifyHistoryContext();
    }

    private void NotifyHistoryContext()
    {
        foreach (var name in new[] { nameof(HistoryContextCandidates), nameof(HistoryContextReviewText), nameof(HistoryContextGuidance), nameof(CanOpenHistoryContext),
            nameof(CanSelectHistoryContext), nameof(CanReviewHistoryContext), nameof(CanConfirmHistoryContext),
            nameof(CanOpenModelHistoryContext), nameof(ModelHistoryContextQuestion), nameof(HistoryContextQuestion),
            nameof(HasHistoryFollowUpVoice) })
        { OnPropertyChanged(name); }
    }

    internal sealed record HistoryContextCandidate(ConversationHistorySelection Selection)
    {
        public int Number { get; init; }
        public string Role => Selection.Role == ConversationHistoryRole.User ? "You" : $"{AssistantNameDisplay.Current.Name}";
        public long Sequence => Selection.Message.Sequence;
        public string Body => Selection.Role == ConversationHistoryRole.User
            ? Selection.Message.Body : Selection.Message.AssistantResponse!.Body;
    }
}
