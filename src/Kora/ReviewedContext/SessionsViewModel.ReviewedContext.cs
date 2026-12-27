using Kora.Application.Hosting.ReviewedContext;
using Avalonia.Threading;
using Kora.Core.Artifacts;
using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private MixedContextWorkflow? mixedWorkflow;
    private MixedContextReview? mixedReview;
    private bool mixedOpen;
    private long mixedControl;
    private long mixedSelection;
    private long mixedRevision;
    private string mixedBody = string.Empty;
    private string mixedOutcome = string.Empty;
    private string mixedGuidance = string.Empty;
    private HistoryContextCandidate[] mixedHistoryChoices = [];
    private MemorySummary[] mixedMemoryChoices = [];
    private ArtifactDefinition[] mixedInstructionChoices = [];
    private ConversationHistorySelection[] mixedHistory = [];
    private MemorySummary[] mixedMemories = [];
    private ArtifactDefinition? mixedInstruction;

    private bool MixedCurrent => mixedOpen && !closed && access.CanInspect && access.CanControl
        && mixedControl == access.ControlRevision && mixedSelection == selectionEpoch;
    internal bool MixedContextOpen => mixedOpen;
    internal bool HasMixedContext => MixedCurrent;
    internal void ReportMixedContextFailure(Exception exception)
    {
        Failure(logger, exception.GetType().Name);
        conversationStatus = $"{AssistantNameDisplay.Current.Name} could not add the selected messages and memories. The cause is unknown. Check the current review before confirming; nothing is approved by this error.";
        NotifyConversation();
    }
    public bool CanOpenMixedContext => CanCompose && memories is not null && instructionUse is not null;
    public bool CanEditMixedContext => MixedCurrent && CanCompose;
    public bool CanReviewMixedContext => CanEditMixedContext && mixedHistory.Length != 0
        && mixedMemories.Length != 0 && mixedInstruction is not null && !string.IsNullOrWhiteSpace(mixedBody);
    public bool CanConfirmMixedContext => CanEditMixedContext && mixedReview?.CanConfirm == true;
    public IReadOnlyList<HistoryContextCandidate> MixedHistoryChoices => MixedCurrent ? mixedHistoryChoices : [];
    public IReadOnlyList<MemorySummary> MixedMemoryChoices => MixedCurrent ? mixedMemoryChoices : [];
    public IReadOnlyList<ArtifactDefinition> MixedInstructionChoices => MixedCurrent ? mixedInstructionChoices : [];
    public string MixedReviewText => MixedCurrent ? mixedReview?.Text ?? string.Empty : string.Empty;
    public IReadOnlyList<MixedContextContribution> MixedContributions => MixedCurrent ? mixedReview?.Contributions ?? [] : [];
    internal IReadOnlyList<ConversationHistorySelection> MixedSelectedHistory => mixedHistory;
    internal IReadOnlyList<MemorySummary> MixedSelectedMemories => mixedMemories;
    public string MixedOutcome => MixedCurrent ? mixedOutcome : string.Empty;
    public string MixedGuidance => CanEditMixedContext && mixedReview?.Current != false ? mixedGuidance : string.Empty;
    public bool ShowMixedCancellation => MixedCurrent && (conversationBusy || mixedReview?.Current == true);
    public string MixedBody
    {
        get => MixedCurrent ? mixedBody : string.Empty;
        set
        {
            if (!CanEditMixedContext || string.Equals(value, mixedBody, StringComparison.Ordinal)) { return; }
            RetireMixedReview();
            mixedBody = value;
            NotifyMixedContext();
        }
    }
    public ArtifactDefinition? MixedInstruction
    {
        get => MixedCurrent ? mixedInstruction : null;
        set
        {
            if (!CanEditMixedContext || ReferenceEquals(value, mixedInstruction)
                || value is not null && !mixedInstructionChoices.Contains(value)) { return; }
            RetireMixedReview();
            mixedInstruction = value;
            NotifyMixedContext();
        }
    }

    internal void OpenMixedContext(RequestOrigin origin = RequestOrigin.LocalUi)
    {
        if (!CanOpenMixedContext)
        { throw new InvalidOperationException("Select one Active private session with available source brokers."); }
        ClearMixedContext();
        mixedOpen = true;
        mixedControl = access.ControlRevision;
        mixedSelection = selectionEpoch;
        mixedBody = origin == RequestOrigin.ActivatedVoice ? string.Empty : composerBody;
        mixedHistoryChoices = ConversationMessages.Where(message => message.Outcome is not null)
            .SelectMany(message => message.AssistantResponse is null
                ? new[] { new HistoryContextCandidate(new(message, ConversationHistoryRole.User)) }
                : new[] { new HistoryContextCandidate(new(message, ConversationHistoryRole.User)),
                    new HistoryContextCandidate(new(message, ConversationHistoryRole.Assistant)) }).ToArray();
        mixedMemoryChoices = MemoryRecords.ToArray();
        mixedInstructionChoices = instructionUse!.Choices.ToArray();
        mixedWorkflow = conversation!.CreateMixedContextWorkflow(memories!.CreateContextWorkflow(), instructionUse);
        NotifyMixedContext();
    }

    internal void SelectMixedHistory(IReadOnlyList<HistoryContextCandidate> selection)
    {
        if (!CanEditMixedContext) { return; }
        if (selection.Any(item => !mixedHistoryChoices.Contains(item)))
        { throw new InvalidOperationException("Select only complete messages from the exact observed session page."); }
        RetireMixedReview();
        mixedHistory = selection.Select(item => item.Selection).ToArray();
        NotifyMixedContext();
    }

    internal void SelectMixedMemories(IReadOnlyList<MemorySummary> selection)
    {
        if (!CanEditMixedContext) { return; }
        if (selection.Any(item => !mixedMemoryChoices.Contains(item)))
        { throw new InvalidOperationException("Select only observed metadata from the original session memory list."); }
        RetireMixedReview();
        mixedMemories = selection.ToArray();
        NotifyMixedContext();
    }

    public Task ReviewMixedContextAsync() => ReviewMixedContextAsync(HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi);

    private Task ReviewMixedContextAsync(RequestOrigin origin, Func<bool>? admitted = null) => RunConversationAsync(async (target, live) =>
    {
        RetireMixedReview();
        var version = mixedRevision;
        bool Original() => live() && admitted?.Invoke() != false && MixedCurrent && mixedRevision == version;
        mixedReview = await (mixedWorkflow ?? throw new InvalidOperationException("Open a fresh mixed-context selection."))
            .ReviewAsync(target, mixedBody, mixedHistory,
                mixedInstruction ?? throw new InvalidOperationException("Select one enabled owned instruction."),
                mixedMemories, Original, lifetime.Token, origin);
        mixedReview.Retired += () => Dispatcher.UIThread.Post(NotifyMixedContext);
        mixedGuidance = "Check the sources and your message. Nothing has been sent yet.";
    }, origin: origin);

    public Task ConfirmMixedContextAsync() => ConfirmMixedContextAsync(
        HostActivity.Current?.Request.Origin ?? mixedReview?.Origin ?? RequestOrigin.LocalUi);

    private Task ConfirmMixedContextAsync(RequestOrigin origin, Action<ConversationSubmissionReceipt>? completed = null) => RunConversationAsync(async (_, live) =>
    {
        var review = mixedReview ?? throw new InvalidOperationException("Review the complete mixed context first.");
        var body = mixedBody;
        try
        {
            var receipt = await (mixedWorkflow ?? throw new InvalidOperationException("The source workflow was closed."))
                .ConfirmAsync(review, live, lifetime.Token);
            if (!live() || !MixedCurrent) { throw new OperationCanceledException("The original private selection changed."); }
            PublishConversationCompletion(receipt.Message);
            completed?.Invoke(receipt);
            if (origin != RequestOrigin.ActivatedVoice && string.Equals(composerBody, body, StringComparison.Ordinal))
            { composerBody = string.Empty; Interlocked.Increment(ref composerBufferRevision); }
            RememberUnsent();
            mixedBody = string.Empty;
            mixedOutcome = receipt.Message.AssistantResponse is { } answer
                ? $"{AssistantNameDisplay.Current.Name}\n" + answer.Body
                : TerminalConversationStatus(receipt);
            conversationStatus = receipt.Message.AssistantResponse is null ? mixedOutcome : string.Empty;
        }
        finally { RetireMixedReview(clearOutcome: false); }
    }, submission: true, origin: origin);

    internal Task OmitMixedContributionAsync(MixedContextContribution contribution, Func<bool>? admitted = null) => RunConversationAsync(async (_, live) =>
    {
        var review = mixedReview ?? throw new InvalidOperationException("Inspect the exact complete input before omitting a contribution.");
        var workflow = mixedWorkflow ?? throw new InvalidOperationException("The source workflow was closed.");
        mixedReview = null;
        mixedGuidance = string.Empty;
        NotifyMixedContext();
        try
        {
            var replacement = await workflow.RemoveWholeContributionAsync(review, contribution,
                () => live() && admitted?.Invoke() != false, lifetime.Token);
            if (!live() || admitted?.Invoke() == false || !MixedCurrent)
            { replacement.Dispose(); throw new OperationCanceledException("The original private context selection changed."); }
            mixedReview = replacement;
            mixedHistory = replacement.History.ToArray();
            mixedMemories = replacement.Memory.Selection.ToArray();
            replacement.Retired += () => Dispatcher.UIThread.Post(NotifyMixedContext);
            mixedGuidance = "Removed. Check the updated list and your message.";
        }
        catch
        {
            workflow.Retire();
            review.Dispose();
            throw;
        }
    }, origin: HostActivity.Current?.Request.Origin ?? mixedReview?.Origin ?? RequestOrigin.LocalUi);

    public void CancelMixedContext()
    {
        RetireMixedReview();
        mixedGuidance = "Cancelled. If your message was already sent, it stays in the conversation.";
        NotifyMixedContext();
        NotifyConversation();
    }

    internal void ClearMixedContext()
    {
        mixedOpen = false;
        RetireMixedReview(clearSelection: true);
        mixedWorkflow?.Dispose();
        mixedWorkflow = null;
        mixedBody = string.Empty;
        mixedHistoryChoices = [];
        mixedMemoryChoices = [];
        mixedInstructionChoices = [];
    }

    private void RetireMixedReview(bool clearOutcome = true, bool clearSelection = false)
    {
        mixedRevision++;
        mixedWorkflow?.Retire();
        mixedReview?.Dispose();
        mixedReview = null;
        mixedGuidance = string.Empty;
        if (clearSelection)
        {
            mixedHistory = [];
            mixedMemories = [];
            mixedInstruction = null;
        }
        if (clearOutcome) { mixedOutcome = string.Empty; }
    }

    private void NotifyMixedContext()
    {
        if (mixedOpen && !MixedCurrent) { ClearMixedContext(); }
        foreach (var name in new[] { nameof(CanOpenMixedContext), nameof(CanEditMixedContext),
            nameof(CanReviewMixedContext), nameof(CanConfirmMixedContext), nameof(MixedHistoryChoices),
            nameof(MixedMemoryChoices), nameof(MixedInstructionChoices), nameof(MixedInstruction),
            nameof(MixedBody), nameof(MixedReviewText), nameof(MixedContributions), nameof(MixedGuidance), nameof(MixedOutcome),
            nameof(ShowMixedCancellation) })
        { OnPropertyChanged(name); }
    }
}
