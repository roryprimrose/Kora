using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Tools;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private ConversationRetryReview? nativeRetryReview;
    private ConversationMessage? editingMessage;
    private Func<bool>? editSourceCurrent;
    private string editedBody = string.Empty;
    private ConversationPathSnapshot? activeConversationPath;
    private object? visibleMessageSource;
    private ConversationPathSnapshot? visibleMessagePath;
    private IReadOnlyList<ConversationMessage> visibleMessages = [];
    private IReadOnlyList<ConversationMessage>? visibleUpdateSource;
    private ConversationPathSnapshot? visibleUpdatePath;
    private IReadOnlyList<ConversationMessage> visibleUpdates = [];

    public IReadOnlyList<ConversationMessage> DisplayedConversationMessages =>
        ConversationReadingAvailable && HasContentSearch && SelectedContentOccurrence is not null
            && conversationPage is { } page && ReferenceEquals(page, locatedContentPage)
                ? page.Messages : ConversationMessages;
    public bool HasDisplayedConversationContent => selected is not null
        && (DisplayedConversationMessages.Count != 0 || KoraEntries.Count != 0);

    private IReadOnlyList<ConversationMessage> ActiveMessages()
    {
        IReadOnlyList<ConversationMessage> raw = conversationPage is { Messages.Length: > 0 } page
            ? page.Messages : completionMessages;
        if (activeConversationPath is not { Links.Length: > 0 }) { return raw; }
        object source = conversationPage is { Messages.Length: > 0 } ? conversationPage : completionMessages;
        if (!ReferenceEquals(source, visibleMessageSource) || !ReferenceEquals(activeConversationPath, visibleMessagePath))
        {
            visibleMessageSource = source;
            visibleMessagePath = activeConversationPath;
            visibleMessages = raw.Where(IsActiveConversationMessage).ToArray();
        }
        return visibleMessages;
    }

    private IReadOnlyList<ConversationMessage> ActiveUpdates()
    {
        if (activeConversationPath is not { Links.Length: > 0 }) { return completionMessages; }
        if (!ReferenceEquals(completionMessages, visibleUpdateSource) || !ReferenceEquals(activeConversationPath, visibleUpdatePath))
        {
            visibleUpdateSource = completionMessages;
            visibleUpdatePath = activeConversationPath;
            visibleUpdates = completionMessages.Where(IsActiveConversationMessage).ToArray();
        }
        return visibleUpdates;
    }

    private bool CanReplaceMessage => CanCompose && !assistantReply && !DispatchBlocked && !mixedOpen && !historyContextOpen
        && conversation?.SupportsNativeRetry == true;
    public bool CanReviewNativeRetry => CanReplaceMessage && !HasMessageEdit;
    internal bool CanRetryFailedMessage(ConversationMessage message) =>
        message.RetryModel is not null && message.Generation == selected?.Authority.Generation
        && !DispatchBlocked && !HasWaitingMessages && CurrentPending is not { ManualHoldReason: ConversationDispatchHoldReason.OriginalUser }
        && message.Sequence >= (conversationPage?.Ceiling ?? 0)
        && !KoraEntries.Any(entry => entry.AfterMessageSequence >= message.Sequence)
        && !ObservedConversationMessages.Any(item => item.Sequence > message.Sequence);

    internal void RetireChatMessageReview()
    {
        ClearExpiredOrdinary();
        ClearAnswerRead();
        if (CanCancelRegisteredSettingSuggestion) { CancelRegisteredSettingSuggestion(reportCancellation: false); }
        NotifyExpiredOrdinary();
    }
    public bool HasMessageEdit => editingMessage is not null && editSourceCurrent?.Invoke() == true;
    public bool CanReviewMessageEdit => CanReplaceMessage && HasMessageEdit;
    public string EditedMessageBody
    {
        get => HasMessageEdit ? editedBody : string.Empty;
        set
        {
            if (!CanReviewMessageEdit || string.Equals(editedBody, value, StringComparison.Ordinal)) { return; }
            RetireNativeRetryReview();
            editedBody = value;
            NotifyNativeRetry();
        }
    }
    public bool HasNativeRetryReview => !closed && access.CanInspect && nativeRetryReview?.Current == true;
    public bool CanConfirmNativeRetry => CanReplaceMessage && HasNativeRetryReview;
    public string NativeRetryAction => HasMessageEdit ? "Send edited message" : "Retry message";
    public string NativeRetryReviewText => HasNativeRetryReview && nativeRetryReview is { } review
        ? "Send to " + review.Model + ".\n"
            + "Earlier context: " + review.Included + " included, " + review.Omitted
            + " omitted to fit, " + review.Ineligible + " unavailable.\n"
            + (review.PreservesLaterMessages
                ? "Once accepted, this sends the message again ahead of the later messages. It replaces only this message "
                    + "and its timed-out answer in the active chat and future context, even if the new answer fails.\n"
                    + (review.WaitingMessages == 0 ? string.Empty
                        : "Waiting messages: " + review.WaitingMessages + ". They stay held in order and may still expire. "
                            + "Choose Resume after a problem to send them.")
                    + (review.ExpiredMessages == 0 ? string.Empty
                        : (review.WaitingMessages == 0 ? string.Empty : " ")
                            + "Expired messages: " + review.ExpiredMessages + ". They stay in the chat as expired and won't be sent.")
                : "Once accepted, this replaces the message and removes its original answer and all later messages "
                    + "from the active chat and future context, even if the new answer fails.\n"
                    + "Later messages: " + review.LaterMessages + ". Command replies: " + review.LaterCommandReplies + ".")
            + " Private history and audit stay. Actions aren't undone or replayed. Repeating an action needs a new review.\n\n"
            + review.Body : string.Empty;

    internal void BeginMessageEdit(ConversationMessage message)
    {
        if (!CanReviewNativeRetry || !ObservedConversationMessages.Any(item => ReferenceEquals(item, message))) { return; }
        CancelNativeRetry();
        editingMessage = message;
        editSourceCurrent = CaptureDraftPresentationEligibility();
        editedBody = message.Body;
        NotifyNativeRetry();
    }

    internal Task ReviewMessageEditAsync(Func<bool> native) =>
        CanReviewMessageEdit && editingMessage is { } message
            ? ReviewReplacementAsync(message, native, editedBody) : Task.CompletedTask;

    public Task ReviewNativeRetryAsync(ConversationMessage message, Func<bool> native) =>
        ReviewReplacementAsync(message, native, null);

    internal Task RetryFailedMessageAsync(ConversationMessage message, Func<bool> native) =>
        RunConversationAsync(async (target, live) =>
        {
            if (!native() || !CanRetryFailedMessage(message) || HasMessageEdit || mixedOpen || historyContextOpen
                || IsReplacementCommand(message.Body) || !ObservedConversationMessages.Any(item => ReferenceEquals(item, message)))
            { throw new ConversationRecoveryException("Not sent. Check the latest message and any waiting requests in this chat."); }
            RetireNativeRetryReview();
            ConversationRetryReview prepared;
            try
            {
                prepared = await conversation!.ReviewNativeRetryAsync(target, message, () => live() && native(), lifetime.Token);
            }
            catch (InvalidOperationException exception)
            {
                throw new ConversationRecoveryException("Not sent. Check the original model in Settings > Models and any waiting requests. To use another model, choose it in the message box and send a new message.", exception);
            }
            await SendReplacementAsync(prepared, target, live);
        }, submission: true, requireOriginalInput: true);

    private Task ReviewReplacementAsync(ConversationMessage message, Func<bool> native, string? edit) =>
        RunConversationAsync(async (target, live) =>
        {
            RetireNativeRetryReview();
            if (DispatchBlocked || assistantReply || HasCurrentDisposition || !native()
                || edit is null && message is { Execution: not null, IsConfirmedFailure: true }
                || !ObservedConversationMessages.Any(item => ReferenceEquals(item, message)))
            { throw new ConversationRecoveryException("Nothing was sent. Finish any pending work and select the message again in this chat."); }
            var body = edit ?? message.Body;
            if (IsReplacementCommand(body))
            { throw new ConversationRecoveryException("Nothing was sent. To run a command, enter it as a new message instead."); }
            var editSource = editSourceCurrent;
            try
            {
                var prepared = await conversation!.ReviewNativeRetryAsync(target, message,
                    () => live() && native(), lifetime.Token, edit);
                if (!ReferenceEquals(editSourceCurrent, editSource) || !prepared.Current)
                {
                    prepared.Retire();
                    throw new ConversationRecoveryException("Nothing was sent. Review the current message again.");
                }
                nativeRetryReview = prepared;
                SetRoutineConversationStatus(string.Empty);
            }
            catch (ConversationCredentialException)
            {
                SetConversationFailure("Not sent. Remove possible passwords or keys from the message.");
            }
            catch (InvalidDataException) when (edit is not null && !ConversationText.Measure(edit).IsSubmissionShapeValid)
            {
                SetConversationFailure("Enter a non-empty message of up to 4,096 characters without unsupported control characters. Nothing was sent.");
            }
            catch (InvalidOperationException exception) when (exception.Message.StartsWith("MissingCompleteJoin:", StringComparison.Ordinal)
                || exception.Message.StartsWith("MissingOwningEffectReceipts:", StringComparison.Ordinal)
                || exception.Message.StartsWith("UnsupportedProducer:", StringComparison.Ordinal)
                || exception.Message.StartsWith("RetryInputLimit:", StringComparison.Ordinal))
            {
                Failure(logger, exception.GetType().Name);
                SetConversationFailure(exception.Message[(exception.Message.IndexOf(':') + 1)..].Trim());
            }
            catch (InvalidOperationException exception) when (exception is not ConversationRecoveryException)
            {
                throw new ConversationRecoveryException("Nothing was sent. Check the current model and finish any pending work before reviewing this message again.", exception);
            }
            NotifyNativeRetry();
        }, requireOriginalInput: true);

    private bool IsReplacementCommand(string body)
    {
        var trimmed = body.TrimStart();
        return trimmed.StartsWith('/') || trimmed.StartsWith(ProviderSettingsTools.RequestPrefix, StringComparison.OrdinalIgnoreCase)
            || MaintenanceTools.IsExplicitRequest(trimmed) || isChatCommand?.Invoke(body) == true;
    }

    internal Func<Task> CaptureNativeRetryDecision()
    {
        var expected = nativeRetryReview;
        return () => ReferenceEquals(expected, nativeRetryReview) && CanConfirmNativeRetry
            ? ConfirmNativeRetryAsync() : Task.CompletedTask;
    }

    public Task ConfirmNativeRetryAsync() => RunConversationAsync(async (target, live) =>
    {
        var review = nativeRetryReview ?? throw new ConversationRecoveryException("Nothing was sent. Review the message again.");
        nativeRetryReview = null;
        NotifyNativeRetry();
        await SendReplacementAsync(review, target, live);
    }, submission: true, requireOriginalInput: true);

    private async Task SendReplacementAsync(ConversationRetryReview review, Kora.Core.Storage.SessionWorkspaceEntry target, Func<bool> live)
    {
        ConversationQueuedSubmission submitted;
        try
        {
            if (DispatchBlocked || HasCurrentDisposition || mixedOpen || historyContextOpen || IsReplacementCommand(review.Body)
                || !ObservedConversationMessages.Any(item => ReferenceEquals(item, review.Source)))
            { throw new InvalidOperationException("The displayed message or submission admission changed."); }
            submitted = await conversation!.StartNativeRetryAsync(review, lifetime.Token);
        }
        catch (ConversationCapacityException exception)
        {
            review.Retire();
            throw new ConversationRecoveryException("Not sent. This conversation has reached its message limit. Start a new chat.", exception);
        }
        catch (InvalidOperationException exception) when (!review.Accepted)
        {
            review.Retire();
            throw new ConversationRecoveryException(review.SameModel
                ? "Not sent. Check the latest message, the original model and any waiting requests before choosing Retry."
                : "Not sent. The review is no longer current. Check the conversation and model, then review again.", exception);
        }
        catch (ConversationSubmissionUnconfirmedException failure) when (live())
        {
            CancelNativeRetry();
            HoldUnconfirmedConversation(failure);
            throw new ConversationRecoveryException(UnconfirmedSend, failure);
        }
        try { await PresentReplacementAsync(submitted, target, live); }
        finally
        {
            // Closing the presenter withdraws publication, not ownership of the accepted attempt's physical join.
            if (review.SameModel) { await submitted.Completion; }
        }
    }

    private async Task PresentReplacementAsync(ConversationQueuedSubmission submitted, Kora.Core.Storage.SessionWorkspaceEntry target,
        Func<bool> live)
    {
        CancelNativeRetry();
        ConversationPathSnapshot? path;
        try { path = await conversation!.ReadActivePathAsync(target, live, lifetime.Token); }
        catch (Exception exception) when (live() && exception is IOException or InvalidOperationException or InvalidDataException)
        {
            conversationPage = null;
            completedConversationMessage = null;
            conversationSourceHeld = true;
            throw new ConversationRecoveryException("The replacement was accepted, but this chat couldn't be refreshed. Reload messages before sending again.", exception);
        }
        if (!live()) { throw new OperationCanceledException("The selected conversation changed."); }
        activeConversationPath = path;
        if (HasContentSearch) { ClearContentSearch(); }
        SelectedAnswerRecord = null;
        PublishConversationCompletion(submitted.Receipt.Message);
        NotifyConversation();
        var completion = await submitted.Completion.WaitAsync(lifetime.Token);
        if (!live()) { throw new OperationCanceledException("The selected conversation changed."); }
        if (completion.Failure is ConversationSubmissionUnconfirmedException failureAfterAcceptance)
        {
            HoldUnconfirmedConversation(failureAfterAcceptance);
            throw new ConversationRecoveryException(UnconfirmedSend, failureAfterAcceptance);
        }
        var receipt = completion.RequireReceipt();
        PublishConversationCompletion(receipt.Message);
        PresentTerminalConversationStatus(receipt);
    }

    private void RetireNativeRetryReview()
    {
        nativeRetryReview?.Retire();
        nativeRetryReview = null;
    }

    public void CancelNativeRetry()
    {
        RetireNativeRetryReview();
        editingMessage = null;
        editSourceCurrent = null;
        editedBody = string.Empty;
        NotifyNativeRetry();
    }

    private bool IsActiveConversationMessage(ConversationMessage message) =>
        activeConversationPath is not { } path || path.Head.Session != selected?.Authority.SessionId
        || message.Sequence > path.Head.Ceiling
        || path.Active.Any(item => item.Request == message.Request && item.Generation == message.Generation && item.Sequence == message.Sequence);

    private void NotifyNativeRetry()
    {
        OnPropertyChanged(nameof(CanReviewNativeRetry));
        OnPropertyChanged(nameof(HasMessageEdit));
        OnPropertyChanged(nameof(CanReviewMessageEdit));
        OnPropertyChanged(nameof(EditedMessageBody));
        OnPropertyChanged(nameof(NativeRetryAction));
        OnPropertyChanged(nameof(HasNativeRetryReview));
        OnPropertyChanged(nameof(CanConfirmNativeRetry));
        OnPropertyChanged(nameof(NativeRetryReviewText));
    }

    private void ClearNativeProjection()
    {
        CancelNativeRetry();
        activeConversationPath = null;
        visibleMessageSource = null;
        visibleMessagePath = null;
        visibleMessages = [];
        visibleUpdateSource = null;
        visibleUpdatePath = null;
        visibleUpdates = [];
    }
}
