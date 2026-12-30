using Kora.Application.Hosting;
using Kora.Application.Hosting.SessionRouting;
using Kora.Application.Diagnostics;
using Kora.Application.Presentation;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private SessionWorkspaceService? sessionCommands;
    private SessionRequestCommandService? sessionRequests;
    private SessionPermissionCommandService? sessionPermissionCommands;
    private ConversationSearchCommandService? conversationSearchCommands;
    private bool conversationSearchPresentation;
    private SessionAttachmentCommandService? attachmentCommands;
    public void BindSessionAttachmentCommands(SessionAttachmentCommandService service) => attachmentCommands = service;
    private ISessionKnowledgeSourceOpener? sessionKnowledgeSourceOpener;
    public void BindSessionKnowledgeSourceOpener(ISessionKnowledgeSourceOpener? opener) => sessionKnowledgeSourceOpener = opener;
    private readonly HashSet<Guid> sessionPresentationSources = [];
    private long conversationDispatchInputRevision;

    public void RevokeSessionPresentation(HostId<SessionIdentity> session)
    {
        RetireSelectedSessionWork();
        Interlocked.Increment(ref knowledgeAnswerRevision);
        OnPropertyChanged(nameof(KnowledgeSourceAnswerRevision));
        if (!sessionPresentationSources.Contains(session.Value)) { return; }
        RetireSessionCommandReviews();
        sessionPresentationSources.Clear();
        ResponseBody = "Session presentation revoked by inactivity retention. Refresh the exact retained session before inspecting it again.";
    }

    public void BindSessionCommands(SessionWorkspaceService service, SessionRequestCommandService? requests = null,
        ConversationSearchCommandService? searches = null, SessionPermissionCommandService? permissions = null)
    {
        RetireSelectedSessionWork();
        RetireRemainingWorkBinding();
        conversationSearchCommands?.Retire();
        sessionRequests?.Retire();
        sessionPermissionCommands?.Retire();
        SetForegroundRequestReview(null);
        if (sessionCommands is not null) { sessionCommands.NoticeRecorded -= OnFreshSessionNotice; }
        sessionCommands = service;
        service.NoticeRecorded += OnFreshSessionNotice;
        service.BindAttentionPlayback(ReadAttentionOnceAsync);
        sessionRequests = requests;
        BindDetailsOfferRequestAdmission();
        sessionPermissionCommands = permissions;
        requests?.BindTaskResponseOutput(ReviewTaskResponseOutput,
            () => Kora.Core.Voice.ResponseOutputModeResolver.Resolve(DefaultResponseMode, QueueResponseMode, TaskResponseMode)
                != Kora.Core.Voice.ResponseOutputMode.VisualOnly);
        conversationSearchCommands = searches;
        PrivacyClosureRequested -= OnSessionRequestPrivacyClosure;
        PrivacyClosureRequested += OnSessionRequestPrivacyClosure;
    }

    private void OnSessionRequestPrivacyClosure(object? sender, EventArgs args)
    {
        RetireSelectedSessionWork();
        retireSessionInstructionScopes?.Invoke();
        RetireSessionCommandReviews();
        if (SessionCommand.Parse(CommandText, AssistantName) is { } command
            && (command.Operation == SessionCommandOperation.RequestReview || command.IsRetentionCommand || command.IsConversationSearch
                || command.IsPendingClear || command.IsPermissionCommand))
        { CommandText = string.Empty; }
    }

    internal async Task ExecuteSessionCommandAsync(SessionCommand command, SecurityAuditInitiator initiator,
        Func<bool>? originalScopeEligibility = null, bool scopeActivationPrefixed = false,
        long? originalScopeNameRevision = null, ForegroundConversationTarget? foregroundTarget = null,
        Func<bool>? permissionReviewSource = null, Func<string, SessionRoutingVoiceRequest>? createVoiceRequest = null,
        SessionPermissionPolicy? readbackPermission = null, Func<bool>? readbackVoiceAdmission = null,
        Action<SessionCommandResult>? selectedResult = null, SessionPermissionPolicy? selectedPermissionPolicy = null)
    {
        if (disposed) { return; }
        if (command.UseSelectedTarget || command.TaskNumber is not null || command.TaskCancellationDecision is not null
            || command.LifecycleDecision is not null || command.HistoryNumber is not null
            || command.QueueNumber is not null || command.QueueChoiceDecision is not null)
        {
            await ExecuteSelectedSessionWorkAsync(command, initiator, originalScopeEligibility, scopeActivationPrefixed);
            return;
        }
        if (selectedResult is null)
        {
            numberedQueueChoice = null;
            if (command.Operation is SessionCommandOperation.QueueList or SessionCommandOperation.QueueStatus
                or SessionCommandOperation.QueueCancel or SessionCommandOperation.QueueRemove)
            { selectedQueueSnapshot = null; }
            selectedLifecycleReview = null;
            if (command.Operation is SessionCommandOperation.History or SessionCommandOperation.HistorySearch
                or SessionCommandOperation.HistoryGet)
            { selectedHistorySnapshot = null; }
            if (command.IsPermissionCommand) { selectedPermissionReview = null; }
            if (command.IsRetentionCommand) { selectedRetentionReview = null; }
            if (command.Operation == SessionCommandOperation.Inspect) { selectedWorkSnapshot = null; }
        }
        if (command.Operation == SessionCommandOperation.Metrics
            || string.Equals(command.Error, SessionCommand.MetricsSyntax, StringComparison.Ordinal))
        {
            await ExecuteMetricsCommandAsync(command, initiator, originalScopeEligibility, scopeActivationPrefixed, foregroundTarget);
            return;
        }
        if (command.IsRemainingWork || string.Equals(command.Error, SessionCommand.RemainingWorkSyntax, StringComparison.Ordinal))
        {
            await ExecuteRemainingWorkCommandAsync(command, initiator, originalScopeEligibility, scopeActivationPrefixed);
            return;
        }
        if (command.Operation == SessionCommandOperation.Invalid)
        {
            RetireSelectedSessionWork();
            RetireSessionCommandReviews();
            ShowInformation("Session command not accepted.", command.Error switch
            {
                SessionCommand.RetentionSyntax => "Use session retention status selected to check the dates, or session retention help for examples.",
                SessionCommand.PermissionSyntax => "Use session permission status selected to check the conversation's approval rules.",
                SessionCommand.PendingClearSyntax => "Use session pending clear <session-id> to review waiting requests. Copy the full ID from session list.",
                SessionCommand.ConversationDispatchSyntax => "Use session dispatch status selected, session dispatch pause selected or session dispatch resume selected.",
                SessionCommand.ConversationSearchSyntax => "Copy the full lowercase ID from session list. Use conversation search <session-id> -- followed by your search words.",
                _ => command.Error!,
            });
            return;
        }
        var origin = initiator switch
        {
            SecurityAuditInitiator.VoiceCommand => RequestOrigin.ActivatedVoice,
            SecurityAuditInitiator.LocalUser or SecurityAuditInitiator.TypedCommand => RequestOrigin.LocalUi,
            _ => RequestOrigin.HostSystem,
        };
        var callRevision = CallPolicyRevision;
        var recoveryRevision = Volatile.Read(ref voiceRecoveryRevision);
        var originalName = AssistantName;
        var topologyRevision = privacyObservation.Current.TopologyRevision;
        var dispatchInputRevision = Interlocked.Read(ref conversationDispatchInputRevision);
        var dispatchRouteRevision = Interlocked.Read(ref workspaceSurfaceInputRevision);
        var dispatchInput = CommandText;
        var requestCommand = command.Operation is SessionCommandOperation.RequestReview
            or SessionCommandOperation.RequestConfirm or SessionCommandOperation.RequestCancel || command.IsPendingClear;
        var originalRequests = sessionRequests;
        if (requestCommand) { RetireSpeechSummarySuggestions(); }
        var attachmentCommand = command.Operation == SessionCommandOperation.AttachmentInspect;
        var knowledgeSourceCommand = command.Operation == SessionCommandOperation.KnowledgeSourceOpen;
        var originalOpener = sessionKnowledgeSourceOpener;
        var knowledgeEligibility = knowledgeSourceCommand ? CaptureKnowledgeSourceAnswerEligibility(origin) : null;
        var sourceBoundCommand = requestCommand || command.IsRetentionCommand || attachmentCommand || knowledgeSourceCommand || command.IsConversationDispatch
            || command.IsPermissionCommand;
        SessionRoutingVoiceRequest? automaticVoiceSource = null;
        long? joinedReadbackGeneration = null;
        var automaticReadback = false;
        bool StableEligible() => !disposed && IsHostInputEligible && CallPolicyRevision == callRevision
            && (!knowledgeSourceCommand || knowledgeEligibility!() && CanRevealPrivatePresentation
                && ReferenceEquals(originalOpener, sessionKnowledgeSourceOpener)
                && originalScopeEligibility?.Invoke() == true
                && originalScopeNameRevision == assistantNameConfiguration.Get().Revision
                && privacyObservation.Current.TopologyRevision == topologyRevision)
            && (!requestCommand || ReferenceEquals(originalRequests, sessionRequests))
            && automaticVoiceSource?.IsLive != false
            && (!command.RequestForegroundTarget || (automaticVoiceSource?.IsLive
                ?? (joinedReadbackGeneration is { } joined
                    ? voiceRecognition.Generation == joined && readbackVoiceAdmission?.Invoke() == true
                    : originalScopeEligibility?.Invoke())) == true
                && (origin == RequestOrigin.ActivatedVoice
                    ? foregroundTarget?.IsResourceCurrent : foregroundTarget?.IsCurrent) == true
                && originalScopeNameRevision == assistantNameConfiguration.Get().Revision
                && privacyObservation.Current.TopologyRevision == topologyRevision
                && Volatile.Read(ref voiceRecoveryRevision) == recoveryRevision
                && string.Equals(originalName, AssistantName, StringComparison.Ordinal))
            && (!(command.IsRetentionCommand || command.IsPendingClear || command.IsConversationDispatch || command.IsPermissionCommand)
                || privacyObservation.Current.TopologyRevision == topologyRevision
                && Volatile.Read(ref voiceRecoveryRevision) == recoveryRevision
                && string.Equals(originalName, AssistantName, StringComparison.Ordinal))
            && (!command.IsPendingClear || originalScopeEligibility?.Invoke() == true
                && originalScopeNameRevision == assistantNameConfiguration.Get().Revision)
            && (!command.IsConversationDispatch || originalScopeEligibility?.Invoke() == true
                && originalScopeNameRevision == assistantNameConfiguration.Get().Revision
                && dispatchInputRevision == Interlocked.Read(ref conversationDispatchInputRevision)
                && dispatchRouteRevision == Interlocked.Read(ref workspaceSurfaceInputRevision)
                && string.Equals(dispatchInput, CommandText, StringComparison.Ordinal))
            && (origin != RequestOrigin.ActivatedVoice || (IsVoiceEnabled && HasVoiceConsent
                && CallObservation.AllowActivation && Volatile.Read(ref voiceRecoveryRevision) == recoveryRevision
                && (command.Operation != SessionCommandOperation.RetentionPreview
                    || originalScopeEligibility?.Invoke() == true
                    && originalScopeNameRevision == assistantNameConfiguration.Get().Revision)
                && (!sourceBoundCommand || !IsProtectedCall && string.Equals(originalName, AssistantName, StringComparison.Ordinal))
                && (!command.IsConversationSearch
                    || isAssistantNameAvailable && string.Equals(originalName, AssistantName, StringComparison.Ordinal))));
        bool Eligible() => StableEligible() && (!command.IsPermissionCommand || originalScopeEligibility?.Invoke() == true
            && originalScopeNameRevision == assistantNameConfiguration.Get().Revision);
        bool PermissionReviewSource() => StableEligible() && permissionReviewSource?.Invoke() == true;
        if (sessionCommands is null)
        {
            ShowInformation("Session commands unavailable.", "The conversation service isn't connected. Open Sessions to check which conversations are available.");
            return;
        }
        if (initiator is not (SecurityAuditInitiator.LocalUser or SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand))
        {
            ShowFailure("Session command not confirmed.",
                "Session commands require the original trusted user input. Type the command yourself in the unlocked app, or start a new voice command.");
            return;
        }
        if (!Eligible())
        {
            if (knowledgeSourceCommand)
            {
                ShowInformation("Conversation source window not opened.",
                    $"The conversation source window needs a private, available {AssistantName} window outside a protected call. Show Sessions and start a fresh request when those conditions are met.");
                return;
            }
            ShowInformation("Session command denied.", "The originating channel, call observation or private host changed. Initiate a fresh command.");
            return;
        }
        if (origin == RequestOrigin.ActivatedVoice && IsProtectedCall
            && command.Operation is SessionCommandOperation.Create or SessionCommandOperation.Rename
                or SessionCommandOperation.Done or SessionCommandOperation.Resume)
        {
            ShowInformation("Voice session mutation unavailable during a protected call.",
                "The workspace mutation gate requires a clear/unavailable call observation. No delayed mutation or later confirmation is queued.");
            return;
        }
        var originalForegroundReview = foregroundRequestReview;
        var inputEligible = command.IsPendingClear ? BindPendingClearInput(command, origin, Eligible) : Eligible;
        string? failureReason = null;
        if (command.IsPendingClear) { SetPendingClearReview(null); }
        try
        {
            var foregroundConfirmation = originalForegroundReview is not null;
            if (requestCommand) { SetForegroundRequestReview(null); }
            if (command.IsInstructionScope)
            {
                await ExecuteSessionInstructionScopeAsync(command, origin,
                    () => Eligible() && !IsProtectedCall && originalScopeEligibility?.Invoke() == true
                        && originalScopeNameRevision == assistantNameConfiguration.Get().Revision,
                    scopeActivationPrefixed);
                return;
            }
            if (command.IsConversationSearch)
            {
                var page = await (conversationSearchCommands
                    ?? throw new InvalidOperationException("The canonical conversation search command service is unavailable."))
                    .ExecuteAsync(command, origin, Eligible, CancellationToken.None);
                if (!Eligible()) { return; }
                PresentResponse(AssistantState.Information, "Exact conversation search.",
                    page is null ? "Host-held search cancelled. No content, submission or session change."
                        : SessionRequestText.Search(page),
                    refreshOutput: false, sourceAssigned: () =>
                    {
                        conversationSearchPresentation = true;
                        forceVisualResponse = true;
                    });
                sessionPresentationSources.Add(command.SessionId!.Value);
                return;
            }
            if (attachmentCommand)
            {
                await (attachmentCommands ?? throw new InvalidOperationException("The native retained attachment viewer is unavailable."))
                    .Execute(command, origin, Eligible, CancellationToken.None);
                if (Eligible())
                {
                    ShowInformation("Retained attachment inspection opened.",
                        "Exact historical source opened only in the private native inert viewer. No capture, session renewal, model use or speech.");
                }
                return;
            }
            if (knowledgeSourceCommand)
            {
                SessionConversationService.RequireOriginalSource(origin);
                using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()),
                    new(command.SessionId!.Value), new(Guid.NewGuid()), origin),
                    HostActivityLayer.Application, HostOperation.Request);
                var audit = await StartAuditAsync(SecurityAuditCategory.ApplicationExecution,
                    "session.source.open", initiator, command.SessionId.Value.ToString("D"));
                var outcome = SecurityAuditOutcome.Failed;
                try
                {
                    await (originalOpener ?? throw new InvalidOperationException("Show Sessions and choose More session actions > What Kora uses to answer > Knowledge source..."))
                        .OpenAsync(new(command.SessionId.Value), origin, Eligible,
                            origin == RequestOrigin.ActivatedVoice
                                ? (text, current, token) => SpeakExactQuestionAsync(text, current, token)
                                : null, CancellationToken.None);
                    if (!Eligible()) { throw new OperationCanceledException("Conversation source opening admission changed."); }
                    outcome = SecurityAuditOutcome.Succeeded;
                    activity.Complete(HostOperationOutcome.Completed);
                    ShowInformation("Conversation source window opened.",
                        "Choose Review link or Open linked source in that window. No source was linked or read, and no question was asked.");
                }
                catch (OperationCanceledException)
                {
                    outcome = SecurityAuditOutcome.Cancelled;
                    activity.Complete(HostOperationOutcome.Cancelled);
                    throw;
                }
                catch
                {
                    activity.Complete(HostOperationOutcome.Failed);
                    throw;
                }
                finally { await CompleteAuditAsync(audit, outcome); }
                return;
            }
            var result = command.PermissionDefault
                ? await (sessionPermissionCommands ?? throw new InvalidOperationException("Default permission commands are unavailable."))
                    .ExecuteDefaultAsync(command, origin, Eligible, PermissionReviewSource,
                        () => ((sessionPermissionDefaults
                            ?? throw new InvalidOperationException("Default session permission preferences are unavailable.")).Load(),
                            Interlocked.Read(ref newSessionPermissionRevision)),
                        (desired, current) => SetNewSessionPermissionAsync(desired, initiator, current),
                        (text, current, token) => SpeakExactQuestionAsync(text,
                            () => current() && voiceOwnershipEligible() && !IsProtectedCall, token),
                        CancellationToken.None)
                : command.IsPermissionCommand
                ? await (sessionPermissionCommands ?? throw new InvalidOperationException("The exact-session permission command service is unavailable."))
                    .ExecuteAsync(command, origin, Eligible, CancellationToken.None, PermissionReviewSource, selectedPermissionPolicy)
                : command.IsRetentionCommand
                ? await ExecuteSessionRetentionCommandAsync(command, origin, Eligible, CancellationToken.None)
                : requestCommand || command.IsConversationDispatch
                ? await (originalRequests ?? throw new InvalidOperationException("The canonical retained-request command service is unavailable."))
                    .ExecuteAsync(command, origin, inputEligible, CancellationToken.None, foregroundTarget,
                        readbackPermission: readbackPermission)
                : await sessionCommands.ExecuteCommandAsync(command, origin, Eligible, CancellationToken.None);
            if (!Eligible()) { return; }
            selectedResult?.Invoke(result);
            if (result.RequestReview is { Origin: RequestOrigin.ActivatedVoice, TaskResponseMode: null } spokenReview
                && createVoiceRequest is not null)
            {
                var permission = await originalRequests!.ReadReadbackPermissionAsync(spokenReview, CancellationToken.None);
                if (AreSpokenSendRepliesEnabled || permission is not null)
                {
                    if (sessionRoutingVoiceRequest is not null)
                    { throw new InvalidOperationException("Another original request still owns voice capture."); }
                    SetApproveAllReadback(permission is not null);
                    automaticReadback = permission is not null;
                    automaticVoiceSource = createVoiceRequest(spokenReview.Body);
                    sessionRequestNativeDecision = Task.CompletedTask;
                    sessionRoutingVoiceRequest = automaticVoiceSource;
                    PropertyChanged += RevalidateSessionRoutingVoice;
                    PrivacyClosureRequested += RoutingVoicePrivacyClosed;
                }
            }
            if (result.PendingClearReview is { } pendingReview) { SetPendingClearReview(pendingReview); }
            if (readbackPermission is not null && result.RequestReview is { } changedPermissionReview)
            {
                SetForegroundRequestReview(changedPermissionReview);
                Transcript = result.Message;
                forceVisualResponse = true;
                NotifyOutputPolicyChanged();
                return;
            }
            if (result.RequestSubmission is { } submitted)
            {
                if (foregroundConfirmation) { ForegroundRequestSubmitted?.Invoke(submitted); }
                if (submitted.VisibilityRequested) { Transcript = result.Message; return; }
                if (originalRequests!.TakeDetailsOffer(submitted) is { } detailsRequest) { PresentDetailsOffer(detailsRequest); }
                if (!await PinSpeechSummarySuggestionAsync(submitted, Eligible, sessionCommands))
                {
                    failureReason = "The exact successful submission receipt is no longer current. The speech-limit suggestion was not retained. "
                        + "Inspect the original request in its conversation before reviewing another suggestion.";
                    throw new InvalidOperationException(failureReason);
                }
            }
            if (result.RequestSubmission is not null && originalForegroundReview?.TaskResponseMode is not null)
            {
                Transcript = result.Message;
                return;
            }
            if (command.RequestTaskResponseMode is not null && result.RequestReview is { } taskReview)
            {
                SetForegroundRequestReview(taskReview);
                ShowInformation("Review this task's response output.", ForegroundRequestReviewText);
                forceVisualResponse = true;
                NotifyOutputPolicyChanged();
                return;
            }
            if (command.RequestForegroundTarget && result.RequestReview is { } foregroundReview)
            {
                SetForegroundRequestReview(foregroundReview);
                Transcript = "Review the complete original request in the foreground conversation. Confirm separately or cancel; nothing has been submitted.";
                sessionPresentationSources.Add(foregroundReview.Target.Authority.SessionId.Value);
            }
            else if (result.RequestReview is { } review && (command.RequestActiveTarget || command.RequestTargetName is not null
                || command.RequestSpokenNameRoute is not null))
            {
                if (automaticVoiceSource is not null) { SetForegroundRequestReview(review); }
                ShowInformation("Review conversation request.",
                    "Conversation: " + (review.Target.Metadata?.Name.Value ?? "Active conversation")
                    + "\nProvider: " + review.Provider + "\nOriginal channel: " + review.Origin
                    + "\nClaude observation scope: " + (review.ClaudeTools.IsEmpty ? "none (tool-free)" : string.Join(", ", review.ClaudeTools))
                    + "\n\nComplete original message:\n" + review.Body
                    + "\n\nConfirm separately with: session request confirm\nOr discard with: session request cancel"
                    + "\nThis request review expires after 60 seconds. Each hosted POST still needs separate private native disclosure consent.");
                sessionPresentationSources.Add(review.Target.Authority.SessionId.Value);
            }
            else if (foregroundConfirmation)
            {
                ShowInformation(result.RequestSubmission is null ? "Original request review discarded." : "Conversation request retained.",
                    "Conversation: " + (originalForegroundReview!.Target.Metadata?.Name.Value ?? SessionName.Default)
                    + (result.RequestSubmission is { } completed
                        ? "\nHOST outcome: " + completed.Message.Outcome + " / " + completed.Message.Reason
                            + "\nInspect this original request in the same conversation. No provider fallback or automatic retry."
                        : "\n" + result.Message));
            }
            else if (command.Operation == SessionCommandOperation.RetentionPreview)
            { ShowInformation("Session retention preview.", result.Message); }
            else if (command.Operation == SessionCommandOperation.Inspect && selectedResult is not null)
            { return; } // The selected route revalidates and presents the numbered page.
            else { ShowInformation("Session command " + result.Outcome + ".", SessionCommandText.Format(command, result)); }
            if (command.SessionId is { } id) { sessionPresentationSources.Add(id); }
            foreach (var row in result.Sessions) { sessionPresentationSources.Add(row.Id); }
            if (automaticVoiceSource is not null && result.RequestReview is { } voiceReview)
            { await AnswerSessionRequestByVoiceAsync(voiceReview, automaticVoiceSource, Eligible); }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or InvalidDataException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            if (selectedPermissionPolicy is not null)
            {
                using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()),
                    selectedPermissionPolicy.SessionId, new(Guid.NewGuid()), origin),
                    HostActivityLayer.Application, HostOperation.Policy);
                var audit = await StartAuditAsync(SecurityAuditCategory.ProtectedOperation,
                    "session.permission.selected", initiator, selectedPermissionPolicy.SessionId.Value.ToString("D"));
                await CompleteAuditAsync(audit, SecurityAuditOutcome.Failed, "readback-policy-not-confirmed");
                activity.Complete(HostOperationOutcome.Failed);
            }
            if (command.Operation == SessionCommandOperation.RetentionPreview)
            {
                if (!disposed && IsHostInputEligible)
                {
                    ShowFailure("Session retention preview unavailable.",
                        "The preview or its private access could not be confirmed. Open Settings > Sessions to inspect retention, or request a fresh preview when speech is allowed. Nothing was changed.");
                }
                return;
            }
            if (attachmentCommand)
            {
                RetainedAttachmentInspectionFailed(logger, exception.GetType().Name);
                if (!disposed && IsHostInputEligible)
                {
                    ShowFailure("Retained attachment unavailable.",
                        "The exact historical source or original private admission is unavailable. Finish any pending native review, then inspect native storage/copy recovery. No alternate source was opened.");
                }
                return;
            }
            ApplicationLog.Error(logger, exception, "Running a bounded session command");
            if (knowledgeSourceCommand)
            {
                if (!disposed && IsHostInputEligible)
                {
                    ShowFailure("Conversation source window not opened.",
                        $"Show Sessions and choose an Active conversation owned by this {AssistantName} instance. Finish any open source window first. If voice readback is unavailable, choose More session actions > What {AssistantName} uses to answer > Knowledge source....");
                }
                return;
            }
            if (disposed || !IsHostInputEligible) { return; }
            ShowFailure("Session command not confirmed.", failureReason ?? command.Operation switch
            {
                SessionCommandOperation.QueueClear => "Queue clear is no longer supported. Use queue list selected to review individual entries.",
                SessionCommandOperation.QueueStatus or SessionCommandOperation.QueueList or SessionCommandOperation.QueuePauseStatus =>
                    "I couldn't verify the queue. Check the conversation ID with session list, then use queue list <session-id>.",
                SessionCommandOperation.TaskStatus or SessionCommandOperation.TaskInspect =>
                    "I couldn't verify this task. Choose the conversation in Sessions and use session inspect selected to check the current task numbers.",
                SessionCommandOperation.History or SessionCommandOperation.HistoryGet or SessionCommandOperation.HistorySearch =>
                    "I couldn't verify this history page. Check the session ID with session list and start with a fresh page, for example session history <session-id> limit 5.",
                _ => "The cause is unknown. A change may already have been saved; no rollback is guaranteed. "
                    + "Check the original request and audit records, then use session list to check the current details before making another request.",
            });
        }
        finally
        {
            if (automaticVoiceSource is not null)
            {
#pragma warning disable VSTHRD003 // A native choice joins this same original capture before confirmation and retirement.
                await sessionRequestNativeDecision;
#pragma warning restore VSTHRD003
                if (automaticReadback && automaticVoiceSource.IsCurrent && foregroundRequestReview is not null)
                { joinedReadbackGeneration = voiceRecognition.Generation; }
                await JoinSessionRoutingVoice();
                SetApproveAllReadback(false);
                automaticVoiceSource.ReleaseOwner();
                automaticVoiceSource = null;
                sessionRoutingVoiceRequest = null;
                PropertyChanged -= RevalidateSessionRoutingVoice;
                PrivacyClosureRequested -= RoutingVoicePrivacyClosed;
            }
        }

    }

    private Func<bool> CapturePermissionReviewSource(ManualCallInput input)
    {
        var owner = settingsOwnershipRevision();
        return () => input.SkillQuestionEligible() && input.Revision == CallPolicyRevision
            && input.AssistantNameRevision == assistantNameConfiguration.Get().Revision
            && input.OwnershipBindingRevision == Interlocked.Read(ref settingsOwnershipBindingRevision)
            && owner == settingsOwnershipRevision();
    }
}