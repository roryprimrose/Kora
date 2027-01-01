using System.Globalization;

using Kora.Application.Dependencies;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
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
    private const string InitialConversationStatus = "Select a session to see its conversation.";
    private string conversationStatusValue = InitialConversationStatus;
    private long conversationStatusRevision;
    private SettingsFeedbackActions? conversationStatusFeedback;
    private bool conversationStatusFailure;
    private bool showingDetailStatus;
    private string conversationStatus
    {
        get => conversationStatusValue;
        set
        {
            conversationStatusValue = value;
            conversationStatusFailure = false;
            showingDetailStatus = false;
            Interlocked.Increment(ref conversationStatusRevision);
            conversationStatusFeedback = null;
            OnPropertyChanged(nameof(IsConversationStatusFailure));
            OnPropertyChanged(nameof(ConversationStatusFeedback));
            OnPropertyChanged(nameof(ShowsChatConversationStatus));
        }
    }
    // Routine receipts stay readable through ConversationStatus; the chat shows only outcomes that need attention.
    private string? routineConversationStatus = InitialConversationStatus;
    internal Func<Task<ComposerDraftDecision>>? DecideComposerDraft { get; set; }
    internal void ReportComposerCloseFailure(Exception exception)
    {
        Failure(logger, exception.GetType().Name);
        SetConversationFailure("This conversation couldn't be closed. Your unsent messages are still here; nothing was saved or sent.");
        NotifyConversation();
    }
    public bool ComposerDirty => composerBody.Length != 0;
    public string ComposerBody
    {
        get => !closed && access.CanInspect && composerControl == access.ControlRevision ? composerBody : string.Empty;
        set
        {
            if (closed || !access.CanInspect || conversationBusy || protectingComposer || selected is { Authority.IsActive: false }) { return; }
            if (selected is null)
            {
                if (value.Length != 0)
                {
                    Interlocked.Increment(ref composerBufferRevision);
                    conversationStatus = "Choose a session before you type a message. Nothing was saved or sent.";
                    NotifyConversation();
                }
                return;
            }
            RestoreUnsent();
            RetireComposerRequest();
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
    public bool IsConversationStatusFailure => conversationStatusFailure;
    public SettingsFeedbackActions? ConversationStatusFeedback => conversationStatusFeedback;
    internal void NotifyAssistantNameFeedback()
    {
        OnPropertyChanged(nameof(AnswerReadStatus));
        OnPropertyChanged(nameof(AnswerReviewStatus));
        OnPropertyChanged(nameof(ContentSearchStatus));
        OnPropertyChanged(nameof(ConversationSearchStatus));
    }

    private Func<bool> CaptureConversationFeedbackSource()
    {
        var target = selected;
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        var buffer = composerBufferRevision;
        return () => !closed && access.CanInspect && access.CanControl && target is not null
            && selected?.Authority == target.Authority && target.Authority.IsActive && epoch == selectionEpoch
            && control == access.ControlRevision && buffer == composerBufferRevision
            && !conversationSourceHeld && !conversationBusy;
    }

    private void SetConversationSettingsFeedback(string text, string path, string label, Func<bool> source)
    {
        SetConversationFailure(text);
        var revision = Interlocked.Read(ref conversationStatusRevision);
        SettingsFeedbackActions? frame = null;
        frame = new([new(ResponseActionKind.OpenSettings, label, path)],
            () => ReferenceEquals(conversationStatusFeedback, frame)
                && revision == Interlocked.Read(ref conversationStatusRevision) && source());
        conversationStatusFeedback = frame;
        OnPropertyChanged(nameof(ConversationStatusFeedback));
    }

    private void SetConversationFailure(string text)
    {
        conversationStatus = text;
        conversationStatusFailure = true;
        OnPropertyChanged(nameof(IsConversationStatusFailure));
    }

    private void SetConversationSettingsResult(bool succeeded, string success, string unconfirmed,
        string path, string label, Func<bool> source)
    {
        if (succeeded) { conversationStatus = success; }
        else { SetConversationSettingsFeedback(unconfirmed, path, label, source); }
    }

    private sealed class ConversationSettingsFeedbackException(string message, string path, string label,
        Func<bool> source, Exception? inner = null) : InvalidOperationException(message, inner)
    {
        internal string Path { get; } = path;
        internal string Label { get; } = label;
        internal Func<bool> SourceCurrent { get; } = source;
    }
    private sealed class ConversationRecoveryException(string message, Exception? inner = null) : InvalidOperationException(message, inner);
    public bool ShowsConversationStatus => conversationStatus.Length != 0
        && !string.Equals(conversationStatus, routineConversationStatus, StringComparison.Ordinal);
    public bool ShowsChatConversationStatus => ShowsConversationStatus
        && (conversationStatusRevision != statusRecoveryRevision
            || !string.Equals(statusRecoveryShown, conversationStatus, StringComparison.Ordinal));
    private void SetRoutineConversationStatus(string routine) => conversationStatus = routineConversationStatus = routine;
    private void SetConversationDetailStatus(string text)
    {
        if (text.Length == 0 && !showingDetailStatus) { return; }
        conversationStatus = text;
        showingDetailStatus = text.Length != 0;
    }
    public string ComposerTarget => selected is { } target
        ? "Conversation: " + (target.Metadata?.Name.Value ?? SessionName.Default)
            + "\nSession: " + target.Authority.SessionId.Value.ToString("D")
        : "Select a session to write a message.";
    public IReadOnlyList<ConversationMessage> ConversationMessages => !ConversationReadingAvailable ? []
        : ActiveMessages();
    public bool CanReadConversation => CanRead && !conversationBusy && selected is not null && conversation is not null;
    public bool CanNextConversation => CanReadConversation && ConversationReadingAvailable && conversationPage?.Next is not null;
    public bool CanOpenConversationDetails => CanReadConversation && openConversationDetail is not null;
    internal bool CanPresentDetails => !closed && access.CanInspect;
    public bool CanShowDetails => CanPresentDetails && (hasDocumentTabs || CanRead && selected is not null
        && (CanOpenConversationDetails && ObservedConversationMessages.Any() || CanOpenHistoryDetail || HasEvidenceDetails));
    public string DetailsAvailability => CanShowDetails ? "Choose a document tab, or open a result from this session's messages or activity."
        : "This session has no details to show yet. Choose a session and open its conversation or activity first.";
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
    internal (ConversationMessage Message, Func<bool> IsCurrent)? CaptureLatestAnswerContext(Func<bool> admitted)
    {
        var target = selected;
        var page = conversationPage;
        var completed = completedConversationMessage;
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        ConversationMessage? Latest() => ObservedConversationMessages.Where(message => message.HasAssistantResponse)
            .MaxBy(message => message.Sequence);
        var answer = Latest();
        bool Current() => admitted() && CanPresentDetails && !conversationSourceHeld
            && target is not null && selected == target && epoch == selectionEpoch
            && control == access.ControlRevision && ReferenceEquals(page, conversationPage)
            && ReferenceEquals(completed, completedConversationMessage) && ReferenceEquals(answer, Latest());
        return CanOpenConversationDetails && page is not null && answer is not null && Current()
            ? (answer, Current) : null;
    }

    public Task OpenConversationDetailAsync(ConversationMessage message, bool assistant = false, Guid? observationId = null,
        Func<bool>? detailAdmission = null, bool submittedContext = false,
        Kora.Core.Presentation.DetailContentReference? expectedReference = null,
        RequestOrigin origin = RequestOrigin.LocalUi) => RunConversationAsync(async (target, live) =>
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
        if (activeConversationPath is { Links.Length: > 0 } && !IsActiveConversationMessage(message))
        {
            const string earlierPath = "This message is from an earlier path. It is not used in the active chat or model context.";
            detailStatus = detailStatus.Length == 0 ? earlierPath : earlierPath + " " + detailStatus;
        }
        SetConversationDetailStatus(detailStatus);
        if (captureDetailsFeedback?.Invoke() is { } feedback)
        {
            var revision = Interlocked.Read(ref conversationStatusRevision);
            SettingsFeedbackActions? frame = null;
            frame = new(feedback.Actions, () => DetailLive()
                && revision == Interlocked.Read(ref conversationStatusRevision)
                && ReferenceEquals(conversationStatusFeedback, frame) && feedback.IsCurrent);
            conversationStatusFeedback = frame;
            OnPropertyChanged(nameof(ConversationStatusFeedback));
        }
        RememberSelectedDetail(submittedContext ? DetailPart.Context : observationId is null ? assistant ? DetailPart.Assistant : DetailPart.Original : DetailPart.Observation,
            message.Request.RequestId.Value, observationId);
    }, sourceRead: true, origin: origin, searchDetailEpoch:
        ConversationSearchMessages.Any(record => ReferenceEquals(record, message)) ? conversationSearchEpoch : null);
    private bool HasEditableComposer => access.CanControl && selected?.Authority.IsActive == true
        && !conversationHeld && !conversationSourceHeld;
    public bool CanCompose => CanReadConversation && !HasCurrentDisposition && HasEditableComposer;
    public bool ComposerEditorEnabled => CanCompose || (changingOtherRow is not null || rowDeleteTarget is not null)
        && CanPresentDetails && conversation is not null && HasEditableComposer;
    public bool HasEditableMessageText => CanCompose && !string.IsNullOrWhiteSpace(composerBody);
    public bool CanSubmitConversation => HasEditableMessageText
        && (!UncertainCopilotReply || CanSendIndependentMessage)
        && (!assistantReply || ReplySourceCurrent);
    public async Task DiscardComposerBufferAsync(Func<bool>? presented = null)
    {
        if (!CanReadConversation) { return; }
        try
        {
            if (!await ConfirmUnsentDiscardAsync(all: false, presented)) { return; }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ReportComposerCloseFailure(exception);
            return;
        }
        composerBody = string.Empty;
        RememberUnsent();
        conversationStatus = "Your unsent message was discarded.";
        NotifyConversation();
    }

    public async Task ReadConversationAsync(bool next = false, RequestOrigin origin = RequestOrigin.LocalUi,
        Func<bool>? admitted = null, bool repairTitle = true)
    {
        await RunConversationAsync(async (target, live) =>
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
        activeConversationPath = await conversation.ReadActivePathAsync(target, live, lifetime.Token);
        if (!live()) { throw new OperationCanceledException("Conversation source or exact selected generation changed."); }
        conversationSourceHeld = false;
        composerAuthority = target.Authority;
        var restored = next || origin != RequestOrigin.LocalUi || await RestoreSavedUnsentAsync(target, live);
        if (!live()) { throw new OperationCanceledException("Conversation source or exact selected generation changed."); }
        RememberUnsent();
        if (!restored) { conversationStatus = $"{AssistantNameDisplay.Current.Name} couldn't bring back the message you hadn't sent here. It's still saved, and {AssistantNameDisplay.Current.Name} will try again next time."; }
        else if (conversationHeld) { SetConversationFailure(UnconfirmedSend); }
        else { SetRoutineConversationStatus(string.Empty); }
        }, sourceRead: true, origin: origin);
        CheckContinuation();
        if (repairTitle && !next && !conversationSourceHeld) { await RepairObservedTitleAsync(origin, admitted); }
    }

    public Task SubmitConversationAsync() => SubmitConversationAsync(null);

    /// <summary>Submits the composer; a null mode uses the Settings Send default, or the Voice default for dictation.</summary>
    public async Task SubmitConversationAsync(PromptSubmissionMode? mode, bool voice = false, Func<bool>? presented = null)
    {
        if (assistantReply) { await ReviewAssistantReplyAsync(); return; }
        if (SettingsFeedbackModel is { } main
            && main.CaptureAutomation(composerBody, selected, RequestOrigin.LocalUi, dictated: voice) is { } management)
        {
            if (voice || !CanSubmitConversation || presented?.Invoke() != true)
            {
                SetConversationFailure("Use Send in the active chat or say my name before a voice command. Nothing was submitted.");
                NotifyConversation();
                return;
            }
            await SubmitAutomation(main, management, presented);
            return;
        }
        SettingsFeedbackModel?.RetireAutomation();
        var feedbackSource = CaptureConversationFeedbackSource();
        var defaults = promptSubmissionDefaults();
        if ((mode ?? (voice ? defaults?.Voice : defaults?.Send)) is not { } resolved)
        {
            SetConversationSettingsFeedback("The send preference could not be read. Nothing was sent. Choose Queue or Stop and send from the Send arrow for this message, or check Message submission defaults.",
                "settings.speech-audio.input.submission-defaults", "Open Message submission defaults", feedbackSource);
            NotifyConversation();
            return;
        }
        if (IsComposerChatCommand && (!voice || SettingsFeedbackModel?.IsPrefixedChatCommand(composerBody) != false))
        { await SubmitChatCommandAsync(resolved, voice); return; }
        await SubmitModelConversationAsync(resolved, feedbackSource);
        await PromoteObservedTitleAsync();
    }

    private async Task SubmitModelConversationAsync(PromptSubmissionMode resolved, Func<bool> feedbackSource)
    {
        await JoinChatModelPreparationAsync();
        if (!feedbackSource()) { return; }
        if (CurrentPending is { Paused: true } && !UncertainCopilotReply)
        {
            SetConversationFailure("Nothing was sent. " + PendingConversationStatus);
            NotifyConversation();
            return;
        }
        try
        {
            if (await ChatModelRefusalAsync(feedbackSource) is { } refusal)
            {
                if (!feedbackSource()) { return; }
                if (refusal is { SettingsPath: { } path, Label: { } label })
                { SetConversationSettingsFeedback(refusal.Message, path, label, feedbackSource); }
                else { SetConversationFailure(refusal.Message); }
                NotifyConversation();
                return;
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            if (feedbackSource())
            {
                SetConversationFailure("Your model settings couldn't be checked. Nothing was sent. Open this session's model picker to check its current choice. Your message is still here.");
                NotifyConversation();
            }
            return;
        }
        if (!feedbackSource()) { return; }
        await NameChatFromFirstMessageAsync();
        if (localHandoff is not null && CanSubmitConversation && selected is { } target)
        {
            ConversationProviderRoute route;
            try { route = await conversation!.ResolveRouteAsync(target.Authority.SessionId, lifetime.Token); }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Failure(logger, exception.GetType().Name);
                SetConversationSettingsFeedback("Kora couldn't confirm this chat's model. Nothing was sent. Choose an available model in this chat's model picker.",
                    "settings.providers", "Open Models", feedbackSource);
                NotifyConversation();
                return;
            }
            if (!feedbackSource()) { return; }
            if (route == ConversationProviderRoute.LocalFirst)
            {
                await SubmitConversationCoreAsync(allowQuestion: false, localFirst: true);
                return;
            }
        }
        await SubmitOrdinaryConversationAsync(localAnswer: false, resolved);
    }
    public async Task SubmitLocalAnswerAsync()
    {
        if (assistantReply) { await SubmitConversationCoreAsync(allowQuestion: false, localAnswer: true); return; }
        await NameChatFromFirstMessageAsync();
        await SubmitOrdinaryConversationAsync(localAnswer: true, PromptSubmissionMode.Queue);
    }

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
        var submitted = TerminalConversationStatus(receipt);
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
        bool submission = false, bool sourceRead = false, long? searchDetailEpoch = null,
        RequestOrigin origin = RequestOrigin.LocalUi, bool replyOperation = false, bool requireOriginalInput = false,
        Kora.Application.Presentation.DetailsOfferRequest? detailsOffer = null,
        IEnumerable<System.Diagnostics.ActivityLink>? activityLinks = null)
    {
        if (!CanReadConversation) { return; }
        if (replyOperation || requireOriginalInput)
        {
            try { Kora.Application.Hosting.SessionConversationService.RequireOriginalSource(origin); }
            catch (InvalidOperationException exception)
            {
                Failure(logger, exception.GetType().Name);
                conversationStatus = $"This can only be done by you in the {AssistantNameDisplay.Current.Name} window. Nothing was sent.";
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
            activityLinks ?? detailsOffer?.Causes);
        try
        {
            if (submission && assistantReply && !replyOperation)
            { throw new ConversationRecoveryException("Reply mode requires its own exact source review and separate local-only confirmation. Cancel reply before another submission route. Nothing was sent."); }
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
                conversationStatus = $"The search changed before {AssistantNameDisplay.Current.Name} could show that match. Search again. Your unsent message is unchanged.";
            }
            else if (sourceRead && exception is Kora.Application.Configuration.MarkdownDisplayConfigurationService.CaptureUnavailableException
                && Live())
            {
                conversationStatus = "The conversation match could not be opened. The cause is unknown. Search again for a current match. Your unsent message is unchanged.";
            }
            else if (sourceRead && exception is ConversationSnapshotChangedException && Live())
            {
                revokeConversationDetails?.Invoke(target.Authority.SessionId);
                ClearConversationSearch();
                conversationPage = null;
                completedConversationMessage = null;
                conversationUpdates = false;
                conversationSourceHeld = true;
                conversationStatus = $"The conversation changed while {AssistantNameDisplay.Current.Name} was loading it. Open it again. Your unsent message is kept and wasn't sent.";
            }
            else if (sourceRead)
            {
                revokeConversationDetails?.Invoke(target.Authority.SessionId);
                ClearConversationSearch();
                conversationPage = null;
                completedConversationMessage = null;
                conversationSourceHeld = true;
                conversationStatus = $"{AssistantNameDisplay.Current.Name} couldn't load this conversation. Your unsent message is kept and wasn't sent. Select the session again to retry.";
            }
            else if (Live())
            {
                conversationHeld |= submission && exception is ConversationSubmissionUnconfirmedException;
                if (exception is ConversationSettingsFeedbackException feedback)
                {
                    SetConversationSettingsFeedback(feedback.Message, feedback.Path, feedback.Label, feedback.SourceCurrent);
                }
                else if (exception is McpOptionsException options)
                {
                    if (stagedMcpAccounts) { mcpOptionsIssue = options.Message; }
                    else { SetConversationFailure(options.Message); }
                }
                else if (exception is ConversationRecoveryException recovery)
                {
                    conversationStatus = recovery.Message;
                }
                else
                {
                    conversationStatus = $"{AssistantNameDisplay.Current.Name} could not confirm whether this message was sent. Check its original conversation before sending again.";
                }
                if (exception is ConversationSubmissionUnconfirmedException)
                {
                    conversationStatus += " It may still have been sent.";
                }
            }
            else if (closed || !access.CanInspect || access.ControlRevision != revision) { ClearConversation(); }
            else
            {
                conversationPage = null;
                completedConversationMessage = null;
                conversationHeld |= submission;
                conversationStatus = $"You changed sessions before {AssistantNameDisplay.Current.Name} finished sending. The message is kept with its original session; check that conversation before sending again.";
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
        completedClarifications.Clear();
        ClearAnswerReviews();
        CancelTaskOutputReview();
        ClearNativeProjection();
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
        conversationStatus = string.Empty;
    }

    private void NotifyConversation()
    {
        NotifyMetrics();
        NotifyComposerRequest();
        NotifyClarificationExchange();
        NotifyAnswerReviews();
        NotifyTaskOutput();
        NotifyNativeRetry();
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
            nameof(ConversationMessages), nameof(DisplayedConversationMessages), nameof(HasDisplayedConversationContent),
            nameof(HasConversationContent), nameof(ConversationStatus), nameof(ShowsConversationStatus), nameof(ShowsChatConversationStatus), nameof(CanReadConversation), nameof(CanNextConversation),
            nameof(CanOpenConversationDetails), nameof(CanExportExactAnswer), nameof(ComposerEditorEnabled), nameof(CanCompose),
            nameof(HasEditableMessageText), nameof(CanSubmitConversation),
            nameof(CanShowDetails), nameof(DetailsAvailability),
            nameof(HasEvidenceDetails), nameof(EvidenceDetails), nameof(ObservationChoices),
            nameof(DetailsOfferMessage), nameof(HasDetailsOffer),
            nameof(ComposerDraftSizeFeedback), nameof(CanSubmitConversationWithClarification),
            nameof(McpServers), nameof(McpAccounts), nameof(SelectedMcpServer), nameof(SelectedMcpAccount), nameof(IsMcpActive), nameof(McpResultText), nameof(McpContentText) })
        { OnPropertyChanged(name); }
        NotifyMcpChoices();
    }
}
