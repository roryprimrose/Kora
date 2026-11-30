using System.Globalization;

using Kora.Application.Dependencies;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private string composerBody = string.Empty;
    private ConversationPage? conversationPage;
    private ConversationMessage? completedMessage;
    private IReadOnlyList<ConversationMessage> completionMessages = [];
    private ConversationMessage? completedConversationMessage
    {
        get => completedMessage;
        set
        {
            if (value is null) { completedDetailPublication = null; }
            if (ReferenceEquals(completedMessage, value)) { return; }
            completedMessage = value;
            if (value is { } message) { AddCompletionMessage(message); }
            else { completionMessages = []; }
        }
    }

    // Every turn completed since the page was read stays visible, not only the latest one. Detail offers and
    // reading continue to use the latest completion.
    private void AddCompletionMessage(ConversationMessage message) =>
        completionMessages = [.. completionMessages.Where(item => item.Sequence != message.Sequence)
            .Append(message).OrderBy(item => item.Sequence)];
    private bool conversationHeld;
    private bool conversationSourceHeld;
    private bool conversationBusy;
    private bool protectingComposer;
    private long composerBufferRevision;
    internal long ComposerRevision => Interlocked.Read(ref composerBufferRevision);
    private const string InitialConversationStatus = "Select a session. Unsent messages stay in memory per session; nothing is autosaved.";
    private string conversationStatus = InitialConversationStatus;
    // Routine receipts stay readable through ConversationStatus; the chat shows only outcomes that need attention.
    private string? routineConversationStatus = InitialConversationStatus;
    internal Func<Task<ComposerDraftDecision>>? DecideComposerDraft { get; set; }
    internal void ReportComposerCloseFailure(Exception exception)
    {
        Failure(logger, exception.GetType().Name);
        conversationStatus = "Discard/close is unconfirmed; unsent messages remain in memory. Nothing was saved or submitted.";
        NotifyConversation();
    }
    public bool ComposerDirty => composerBody.Length != 0;
    public string ComposerBody
    {
        get => !closed && access.CanInspect && composerControl == access.ControlRevision ? composerBody : string.Empty;
        set
        {
            if (closed || !access.CanInspect || conversationBusy || protectingComposer) { return; }
            if (selected is null)
            {
                if (value.Length != 0)
                {
                    Interlocked.Increment(ref composerBufferRevision);
                    conversationStatus = "Unsent input refused: select an exact session first. Pending native input admission was retired; nothing saved or submitted.";
                    NotifyConversation();
                }
                return;
            }
            RestoreUnsent();
            RetireComposerRequest();
            CancelLocalRequestProfile();
            ClearExpiredOrdinary();
            CancelTaskOutputReview();
            RetireReplyReview();
            composerBody = value;
            Interlocked.Increment(ref composerBufferRevision);
            RememberUnsent();
            NotifyConversation();
        }
    }
    public string ConversationStatus => conversationStatus;
    public bool ShowsConversationStatus => conversationStatus.Length != 0
        && !string.Equals(conversationStatus, routineConversationStatus, StringComparison.Ordinal);
    private void SetRoutineConversationStatus(string routine) => conversationStatus = routineConversationStatus = routine;
    public string ComposerTarget => selected is { } target
        ? "Conversation: " + (target.Metadata?.Name.Value ?? SessionName.Default)
            + "\nSession: " + target.Authority.SessionId.Value.ToString("D")
        : "Select an exact session to write a message.";
    public IReadOnlyList<ConversationMessage> ConversationMessages => !ConversationReadingAvailable ? []
        : conversationPage is { Messages.Length: > 0 } page ? page.Messages
        : completionMessages;
    public bool CanReadConversation => CanRead && !conversationBusy && selected is not null && conversation is not null;
    public bool CanNextConversation => CanReadConversation && ConversationReadingAvailable && conversationPage?.Next is not null;
    public bool CanOpenConversationDetails => CanReadConversation && openConversationDetail is not null;
    internal bool CanPresentDetails => !closed && access.CanInspect;
    public bool CanShowDetails => CanPresentDetails && (hasDocumentTabs || CanRead && selected is not null
        && (CanOpenConversationDetails && ObservedConversationMessages.Any() || CanOpenHistoryDetail || HasEvidenceDetails));
    public string DetailsAvailability => CanShowDetails ? "Select an exact document tab or open a result from this session's observed messages or selected activity."
        : "No available details on the selected session's observed page. Select a session and explicitly read conversation or activity.";
    public ConversationMessage? DetailsOfferMessage => ConversationReadingAvailable
        && completedDetailPublication is { Dismissed: false, Message: { AssistantResponse: { } response } message } publication
        && (detailPresentation is null || detailPresentation.IsOfferCurrent(publication.OfferEpoch))
        && Kora.Core.Presentation.AnswerPresentation.From(response.Body).HasDetails ? message : null;
    public bool HasDetailsOffer => DetailsOfferMessage is not null;
    internal void DismissDetailsOffer(ConversationMessage message)
    {
        if (!ReferenceEquals(message, DetailsOfferMessage)) { return; }
        RetireSessionDetailsOffer();
        NotifyConversation();
    }
    public Task OpenConversationDetailAsync(ConversationMessage message, bool assistant = false, Guid? observationId = null,
        Func<bool>? detailAdmission = null, bool submittedContext = false,
        Kora.Core.Presentation.DetailContentReference? expectedReference = null) => RunConversationAsync(async (target, live) =>
    {
        var offered = ReferenceEquals(message, DetailsOfferMessage);
        if (!offered && !ObservedConversationMessages.Concat(ConversationSearchMessages).Any(record => ReferenceEquals(record, message)))
        { throw new InvalidOperationException("Select an actual record from the currently observed exact conversation page."); }
        noticeResultOrigin = null;
        var searchMatch = ConversationSearchMessages.Any(record => ReferenceEquals(record, message));
        var searchEpoch = conversationSearchEpoch;
        bool DetailLive() => live() && (detailAdmission?.Invoke() ?? true)
            && (!offered || ReferenceEquals(message, DetailsOfferMessage))
            && (!searchMatch || conversationSearchEpoch == searchEpoch);
        if (searchMatch) { conversationSearchDetailTarget = target; }
        var content = await conversation!.ReadDetailAsync(target, message, DetailLive, lifetime.Token,
            assistant, observationId, submittedContext);
        if (expectedReference is { } reference && content.Reference != reference)
        { throw new InvalidDataException("The exact document tab revision is unavailable; no replacement was opened."); }
        if (!DetailLive()) { throw new OperationCanceledException("The original conversation selection or search changed."); }
        var beginValidation = HostActivity.CaptureContinuation(HostActivityLayer.Desktop, HostOperation.Storage);
        async Task<Kora.Core.Presentation.AdmittedDetailContent> Resolve(CancellationToken token)
        {
            using var validation = beginValidation();
            try
            {
                var exact = await conversation.ReadDetailAsync(target, message, DetailLive, token,
                    assistant, observationId, submittedContext);
                validation.Complete(HostOperationOutcome.Completed);
                return exact;
            }
            catch (OperationCanceledException)
            {
                validation.Complete(HostOperationOutcome.Cancelled);
                throw;
            }
            catch
            {
                validation.Complete(HostOperationOutcome.Failed);
                throw;
            }
        }
        var detailStatus = await (openConversationDetail
            ?? throw new InvalidOperationException("The native conversation detail viewer is unavailable."))(
                content, DetailLive, Resolve, lifetime.Token);
        if (!DetailLive()) { throw new OperationCanceledException("Search match navigation was revoked."); }
        conversationStatus = detailStatus;
        RememberSelectedDetail(submittedContext ? DetailPart.Context : observationId is null ? assistant ? DetailPart.Assistant : DetailPart.Original : DetailPart.Observation,
            message.Request.RequestId.Value, observationId);
    }, sourceRead: true, searchDetailEpoch:
        ConversationSearchMessages.Any(record => ReferenceEquals(record, message)) ? conversationSearchEpoch : null);
    public bool CanCompose => CanReadConversation && access.CanControl && selected?.Authority.IsActive == true
        && !conversationHeld && !conversationSourceHeld;
    public bool CanSubmitConversation => CanCompose && !string.IsNullOrWhiteSpace(composerBody)
        && (!assistantReply || ReplySourceCurrent);
    public async Task DiscardComposerBufferAsync()
    {
        if (!CanReadConversation) { return; }
        try
        {
            if (!await ConfirmUnsentDiscardAsync(all: false)) { return; }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ReportComposerCloseFailure(exception);
            return;
        }
        composerBody = string.Empty;
        RememberUnsent();
        conversationStatus = "This session's unsent message explicitly discarded. Legacy saved text and submitted history are unchanged.";
        NotifyConversation();
    }

    public Task ReadConversationAsync(bool next = false, RequestOrigin origin = RequestOrigin.LocalUi,
        Func<bool>? admitted = null) => RunConversationAsync(async (target, live) =>
    {
        if (admitted?.Invoke() == false) { throw new OperationCanceledException("The original conversation read input was retired."); }
        if (next && !ConversationReadingAvailable)
        { throw new InvalidOperationException("The original private conversation page is retired. Read again explicitly."); }
        var observedCompletion = completedConversationMessage;
        var page = await conversation!.ReadPageAsync(target.Authority.SessionId,
            next ? conversationPage?.Next ?? throw new InvalidOperationException("No conversation continuation; refresh the exact source.") : null,
            25, lifetime.Token);
        if (!live() || admitted?.Invoke() == false || page.Session != target.Authority)
        { throw new OperationCanceledException("Conversation source or exact selected generation changed."); }
        conversationPage = page;
        conversationReadingControl = access.ControlRevision;
        if (!next)
        {
            RetireReadCompletion(observedCompletion, page);
        }
        await ReadKoraEntriesAsync(target);
        if (!live()) { throw new OperationCanceledException("Conversation source or exact selected generation changed."); }
        conversationSourceHeld = false;
        composerAuthority = target.Authority;
        RememberUnsent();
        var readStatus = "Observed " + page.Messages.Length.ToString(CultureInfo.InvariantCulture)
            + " exact immutable user messages with any separately retained ASSISTANT answer. HOST status is not assistant prose. "
            + (page.Next is null ? "End of this sequence snapshot." : "More bounded records available.")
            + (conversationHeld ? " Submission uncertainty remains held; inspect task receipts/restart recovery, never retry automatically." : string.Empty);
        if (conversationHeld) { conversationStatus = readStatus; }
        else { SetRoutineConversationStatus(readStatus); }
    }, sourceRead: true, origin: origin);

    public Task SubmitConversationAsync() => SubmitConversationAsync(null);

    /// <summary>Submits the composer; a null mode uses the Settings Send default, or the Voice default for dictation.</summary>
    public async Task SubmitConversationAsync(PromptSubmissionMode? mode, bool voice = false)
    {
        if (assistantReply) { await ReviewAssistantReplyAsync(); return; }
        var defaults = promptSubmissionDefaults();
        if ((mode ?? (voice ? defaults?.Voice : defaults?.Send)) is not { } resolved)
        {
            conversationStatus = "Submission default unavailable. Choose Queue or Stop and send from the Send arrow, or inspect Settings. Nothing was submitted.";
            NotifyConversation();
            return;
        }
        if (IsComposerChatCommand) { await SubmitChatCommandAsync(resolved); return; }
        if (await ChatModelRefusalAsync() is { } refusal)
        {
            conversationStatus = refusal;
            NotifyConversation();
            return;
        }
        if (localHandoff is not null && CanSubmitConversation && selected is { } target)
        {
            ConversationProviderRoute route;
            try { route = await conversation!.ResolveRouteAsync(target.Authority.SessionId, lifetime.Token); }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Failure(logger, exception.GetType().Name);
                conversationStatus = "The Settings-selected provider could not be resolved. Nothing was submitted; inspect Settings > Providers.";
                NotifyConversation();
                return;
            }
            if (route == ConversationProviderRoute.LocalFirst)
            {
                await SubmitConversationCoreAsync(allowQuestion: false, localFirst: true);
                return;
            }
        }
        await SubmitOrdinaryConversationAsync(localAnswer: false, resolved);
    }
    public Task SubmitLocalAnswerAsync() => assistantReply
        ? SubmitConversationCoreAsync(allowQuestion: false, localAnswer: true)
        : SubmitOrdinaryConversationAsync(localAnswer: true, PromptSubmissionMode.Queue);

    private Task SubmitConversationCoreAsync(bool allowQuestion, Uri? pageAddress = null,
        bool useMcp = false, string? mcpBody = null, RequestOrigin mcpOrigin = RequestOrigin.LocalUi,
        Func<bool>? mcpCallerAdmission = null,
        ModelToolMode clarificationTools = ModelToolMode.None, bool localAnswer = false,
        bool localFirst = false, CancellationToken mcpToken = default) => RunConversationAsync(async (target, live) =>
    {
        if (conversationHeld) { throw new InvalidOperationException("An unconfirmed submission is held; inspect without retry."); }
        var body = mcpBody ?? composerBody;
        var presenter = allowQuestion ? QuestionPresenter
            ?? throw new InvalidOperationException("The exact native clarification presenter is unavailable. Nothing was submitted.") : null;
        if (useMcp && !HasCurrentMcpOptions)
        { throw new InvalidOperationException("Refresh explicit MCP options for this exact session before submission."); }
        var mcpRevision = Interlocked.Read(ref mcpSelectionRevision);
        var receipt = localFirst
            ? await (localHandoff ?? throw new InvalidOperationException("The verified local-first operation is not composed."))
                .RunAsync(target, body, live, lifetime.Token)
            : useMcp
            ? await conversation!.SubmitMcpAsync(target, body,
                mcpServer is { } server && mcpServers.Any(item => ReferenceEquals(item, server)) ? server.Id
                    : throw new InvalidOperationException("Select an actual app-included MCP server from refreshed options."),
                await conversation.ResolveMcpIdentityAsync(mcpServer!.Id,
                    mcpAccount is { } account && mcpAccounts.Any(item => ReferenceEquals(item, account)) ? account.Reference : null, mcpToken),
                McpPresenter ?? throw new InvalidOperationException("The exact native MCP review presenter is unavailable."),
                McpSelector ?? throw new InvalidOperationException("The exact native MCP tool selector is unavailable."),
                () => live() && Interlocked.Read(ref mcpSelectionRevision) == mcpRevision
                    && mcpCallerAdmission?.Invoke() != false, mcpToken, mcpOrigin, (request, result) =>
                {
                    if (!live() || Interlocked.Read(ref mcpSelectionRevision) != mcpRevision) { return; }
                    mcpResult = result;
                    mcpResultRequest = request;
                    mcpResultControl = access.ControlRevision;
                })
            : localAnswer
            ? await conversation!.SubmitLocalAnswerAsync(target, body, live, lifetime.Token)
            : clarificationTools == ModelToolMode.ReadOnly
            ? await conversation!.SubmitReadOnlyWithClarificationAsync(target, body, live, presenter!, lifetime.Token)
            : pageAddress is null
            ? await conversation!.SubmitAsync(target, body, live, lifetime.Token, questionPresenter: presenter)
            : await conversation!.SubmitWebPageAsync(target, body, pageAddress, WebPagePresenter
                ?? throw new InvalidOperationException("The exact native page approval presenter is unavailable. Nothing was submitted."),
                live, lifetime.Token);
        if (!live()) { throw new OperationCanceledException("The selected private presentation changed."); }
        if (string.Equals(composerBody, body, StringComparison.Ordinal)) { composerBody = string.Empty; }
        RememberUnsent();
        PublishConversationCompletion(receipt.Message);
        var submitted = "Original user message retained exactly; request " + receipt.Message.Request.RequestId.Value.ToString("D")
            + " | sequence " + receipt.Message.Sequence.ToString(CultureInfo.InvariantCulture)
            + " | HOST " + receipt.Message.Outcome + " / " + receipt.Message.Reason
            + " | task " + receipt.Task.State
            + (receipt.Message.AssistantResponse is null ? ". No assistant answer retained." : ". Genuine ASSISTANT answer retained separately below.")
            + " No fallback or automatic retry. Read latest messages for a fresh bounded page; the earlier page is unchanged.";
        if (receipt.Message.AssistantResponse is null) { conversationStatus = submitted; }
        else { SetRoutineConversationStatus(submitted); }
    }, submission: true, origin: mcpOrigin);

    internal Task<bool> ProtectComposerAsync(Func<bool>? admitted = null)
    {
        if (admitted?.Invoke() == false) { throw new OperationCanceledException("Original composer navigation admission changed."); }
        RememberUnsent();
        return Task.FromResult(!protectingComposer);
    }

    private async Task RunConversationAsync(Func<Kora.Core.Storage.SessionWorkspaceEntry, Func<bool>, Task> operation,
        bool submission = false, bool sourceRead = false, long? searchDetailEpoch = null, bool legacyRecovery = false,
        RequestOrigin origin = RequestOrigin.LocalUi, bool replyOperation = false, bool requireOriginalInput = false,
        Kora.Application.Presentation.DetailsOfferRequest? detailsOffer = null)
    {
        if (!CanReadConversation) { return; }
        if (replyOperation || requireOriginalInput)
        {
            try { Kora.Application.Hosting.SessionConversationService.RequireOriginalSource(origin); }
            catch (InvalidOperationException exception)
            {
                Failure(logger, exception.GetType().Name);
                conversationStatus = "This operation requires live original native user authority without channel relabelling. Nothing submitted.";
                NotifyConversation();
                return;
            }
        }
        var target = RequireSelected();
        var epoch = selectionEpoch;
        var revision = access.ControlRevision;
        bool Live() => !closed && access.CanInspect && access.ControlRevision == revision
            && selectionEpoch == epoch && selected == target;
        conversationBusy = true;
        busy = true;
        Notify();
        var presentationRequest = detailsOffer is null ? new HostRequest(new(Guid.NewGuid()), target.Authority.SessionId,
            new(Guid.NewGuid()), origin) : detailsOffer.PresentationRequest
                ?? throw new InvalidOperationException("The exact Details offer has no admitted presentation control.");
        using var activity = HostActivity.BeginRoot(presentationRequest, HostActivityLayer.Desktop, HostOperation.Request,
            detailsOffer?.Causes);
        try
        {
            if (submission && assistantReply && !replyOperation)
            { throw new InvalidOperationException("Reply mode requires its own exact source review and separate local-only confirmation. Cancel reply before another submission route."); }
            if (submission && (conversationHeld || conversationSourceHeld))
            { throw new InvalidOperationException("Submission is held; inspect the exact conversation/task receipts before proceeding."); }
            await operation(target, Live);
            if (!Live()) { throw new OperationCanceledException("Private conversation presentation was revoked."); }
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            var searchNavigationRevoked = searchDetailEpoch is { } searchEpoch && searchEpoch != conversationSearchEpoch && Live();
            if (searchNavigationRevoked)
            {
                conversationStatus = "Search match navigation revoked. Composer and saved draft unchanged; explicit fresh Search required.";
            }
            else if (legacyRecovery && Live())
            {
                conversationStatus = "Legacy recovery unavailable: " + exception.Message
                    + " Unsent input and conversation history unchanged. Nothing saved, removed or submitted; a fresh explicit recovery reads the source again.";
            }
            else if (sourceRead && exception is Kora.Application.Configuration.MarkdownDisplayConfigurationService.CaptureUnavailableException
                && Live())
            {
                conversationStatus = exception.Message
                    + " Existing admitted readers, retained page and unsent input are unchanged. No new reader was published; no automatic retry.";
            }
            else if (sourceRead && exception is ConversationSnapshotChangedException && Live())
            {
                revokeConversationDetails?.Invoke(target.Authority.SessionId);
                ClearConversationSearch();
                conversationPage = null;
                completedConversationMessage = null;
                conversationUpdates = false;
                conversationSourceHeld = true;
                conversationStatus = "Terminal snapshot changed; read the exact conversation again. Unsent input retained and held; no retry or submission.";
            }
            else if (sourceRead)
            {
                revokeConversationDetails?.Invoke(target.Authority.SessionId);
                ClearConversationSearch();
                conversationPage = null;
                completedConversationMessage = null;
                conversationSourceHeld = true;
                conversationStatus = "Exact conversation source unavailable or changed. Unsent input retained and held; refresh the exact session before proceeding.";
            }
            else if (Live())
            {
                conversationHeld |= submission && exception is ConversationSubmissionUnconfirmedException;
                conversationStatus = "Unconfirmed: " + exception.Message
                    + " Memory draft retained; no retry, rollback or successful submission inferred. Read exact conversation/task receipts.";
                if (exception is ConversationSubmissionUnconfirmedException uncertain)
                {
                    conversationStatus += " Request " + uncertain.Request.RequestId.Value.ToString("D")
                        + " | task " + uncertain.Request.TaskId.Value.ToString("D") + ".";
                }
            }
            else if (closed || !access.CanInspect || access.ControlRevision != revision) { ClearConversation(); }
            else
            {
                conversationPage = null;
                completedConversationMessage = null;
                conversationHeld |= submission;
                conversationStatus = "The original selection changed during admission; its memory draft remains held, never retargeted. Inspect exact receipts.";
            }
            Failure(logger, exception.GetType().Name);
            activity.Complete(searchNavigationRevoked || exception is OperationCanceledException
                ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
        }
        finally
        {
            RememberUnsent();
            conversationBusy = false;
            busy = false;
            Notify();
            if (closed && !changingConversationNotice && !refreshingWork && !changingRoutineQuiet && !changingQueueControl) { lifetime.Dispose(); }
        }
    }

    private void ClearConversation(bool preserveUnsent = true)
    {
        RetireMcpContent();
        RetireComposerRequest();
        ClearClarificationExchange();
        ClearAnswerReviews();
        CancelTaskOutputReview();
        CancelLocalRequestProfile();
        ClearFailedRetry();
        ClearExpiredOrdinary();
        ClearMixedContext();
        ClearAnswerRead();
        ClearInstructionContext();
        ClearHistoryContext();
        ClearConversationCancellation();
        CancelRegisteredSettingSuggestion(reportCancellation: false);
        CancelModelMemoryProposal();
        if (preserveUnsent) { RememberUnsent(); }
        ClearAssistantReply();
        if (selected is { } target) { revokeConversationDetails?.Invoke(target.Authority.SessionId); }
        ClearConversationSearch();
        composerBody = string.Empty;
        conversationPage = null;
        completedConversationMessage = null;
        conversationUpdates = false;
        ClearTerminalDetailPublications();
        conversationHeld = false;
        conversationSourceHeld = false;
        composerSession = null;
        conversationStatus = "Private conversation cleared. Explicitly read an exact session before restoring saved data.";
    }

    private void NotifyConversation()
    {
        NotifyMetrics();
        NotifyComposerRequest();
        NotifyClarificationExchange();
        NotifyAnswerReviews();
        NotifyTaskOutput();
        NotifyLocalRequestProfile();
        NotifyFailedRetry();
        NotifyExpiredOrdinary();
        RestoreUnsent();
        NotifyAssistantReply();
        NotifyMixedContext();
        NotifyModelMemoryProposal();
        NotifyAnswerRead();
        ObserveConversationCancellation();
        NotifyConversationCancellation();
        if (appearanceReview is { Available: false }) { CancelAppearanceSuggestion(reportCancellation: false); }
        OnPropertyChanged(nameof(AppearanceSuggestionDescription));
        OnPropertyChanged(nameof(CanConfirmAppearanceSuggestion));
        OnPropertyChanged(nameof(CanReviewAppearanceSuggestion));
        if (speechSummaryReview is { Available: false }) { CancelSpeechSummarySuggestion(reportCancellation: false); }
        OnPropertyChanged(nameof(SpeechSummarySuggestionDescription));
        OnPropertyChanged(nameof(CanConfirmSpeechSummarySuggestion));
        OnPropertyChanged(nameof(CanReviewSpeechSummarySuggestion));
        if (playbackVolumeReview is { Available: false }) { CancelPlaybackVolumeSuggestion(reportCancellation: false); }
        OnPropertyChanged(nameof(PlaybackVolumeSuggestionDescription));
        OnPropertyChanged(nameof(CanConfirmPlaybackVolumeSuggestion));
        OnPropertyChanged(nameof(CanReviewPlaybackVolumeSuggestion));
        NotifyRegisteredSettings();
        NotifyInstructionContext();
        NotifyHistoryContext();
        NotifyConversationSearch();
        NotifyConversationReading();
        ObserveScreenshots();
        NotifyKoraEntries();
        foreach (var name in new[] { nameof(ComposerBody), nameof(ComposerDirty), nameof(ComposerTarget),
            nameof(ConversationMessages), nameof(ConversationStatus), nameof(ShowsConversationStatus), nameof(CanReadConversation), nameof(CanNextConversation),
            nameof(CanOpenConversationDetails), nameof(CanExportExactAnswer), nameof(CanReviewOriginalMessageReuse), nameof(CanCompose), nameof(CanSubmitConversation),
            nameof(CanShowDetails), nameof(DetailsAvailability),
            nameof(HasEvidenceDetails), nameof(EvidenceDetails), nameof(ObservationChoices),
            nameof(DetailsOfferMessage), nameof(HasDetailsOffer),
            nameof(CanRecoverConversationDraft), nameof(ComposerDraftSizeFeedback), nameof(CanSubmitConversationWithClarification),
            nameof(McpServers), nameof(McpAccounts), nameof(SelectedMcpServer), nameof(SelectedMcpAccount), nameof(IsMcpActive), nameof(McpResultText), nameof(McpContentText) })
        { OnPropertyChanged(name); }
    }
}
