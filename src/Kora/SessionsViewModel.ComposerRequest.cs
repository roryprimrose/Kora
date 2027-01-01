using Kora.Application.Hosting;
using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SessionRequestCommandService? composerRequests;
    private SessionRequestReview? composerRequestReview;
    private Func<bool>? composerRequestCurrent;
    private Action? composerRequestAccepted;
    private long composerRequestEpoch;
    private bool preparingComposerRequest;
    private string? composerRequestModelDescription;

    public bool CanReviewComposerRequest => CanSubmitConversation && !assistantReply && !preparingComposerRequest;
    public bool CanConfirmComposerRequest => CanCompose && composerRequestReview is not null
        && composerRequestCurrent?.Invoke() == true;
    public bool CanCancelComposerRequest => !closed && access.CanInspect && access.CanControl
        && (preparingComposerRequest || composerRequestReview is not null);
    public string ComposerRequestReviewText => !closed && access.CanInspect && composerRequestCurrent?.Invoke() == true
        && composerRequestReview is { } review
        ? "Review unsent message once - nothing submitted or saved.\nConversation: "
            + (review.Target.Metadata?.Name.Value ?? SessionName.Default)
            + (review.LocalRequestProfile is not null
                ? "\n" + composerRequestModelDescription
                : "\nDefault local-only request; no earlier messages or memory added.")
            + "\nAny separately applied session instruction scope still applies."
            + "\nOriginal channel: " + review.Origin + "\nExpires: " + LocalTimeDisplay.Format(review.ExpiresAt)
            + "\n\nComplete unchanged message:\n" + review.Body
            + "\n\nConfirm separately once, or Cancel and keep the unsent input. Direct Send remains separate."
        : string.Empty;

    internal Func<Task> CaptureComposerRequestReview(Func<bool>? admitted = null)
    {
        var target = selected;
        var buffer = composerBufferRevision;
        var selection = selectionEpoch;
        var control = access.ControlRevision;
        var body = composerBody;
        return () => ReviewComposerRequestAsync(target, body, buffer, selection, control, admitted: admitted);
    }

    public Task ReviewComposerRequestAsync() => CaptureComposerRequestReview()();

    private Task ReviewComposerRequestAsync(SessionWorkspaceEntry? expected, string body, long buffer, long selection, long control,
        ModelChangeCommand? modelCommand = null, RequestOrigin origin = RequestOrigin.LocalUi,
        Func<bool>? admitted = null, Func<string, Func<bool>, CancellationToken, Task>? readback = null,
        CancellationToken token = default) =>
        RunConversationAsync(async (target, live) =>
        {
            if (target != expected || composerBufferRevision != buffer || selectionEpoch != selection
                || access.ControlRevision != control || !access.CanControl || !target.Authority.IsActive
                || conversationHeld || conversationSourceHeld || string.IsNullOrWhiteSpace(body) || assistantReply
                || !string.Equals(body, composerBody, StringComparison.Ordinal))
            { throw new ConversationRecoveryException("Enter an unsent message in the current Active conversation, then request a fresh review. Nothing was sent."); }
            RetireComposerRequest();
            var attempt = composerRequestEpoch;
            var accepted = 0;
            bool Current() => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control
                && !token.IsCancellationRequested && (admitted?.Invoke() ?? true)
                && (Volatile.Read(ref accepted) != 0 || live() && composerRequestEpoch == attempt
                    && composerBufferRevision == buffer && string.Equals(body, composerBody, StringComparison.Ordinal));
            composerRequestCurrent = Current;
            composerRequestAccepted = () => Interlocked.Exchange(ref accepted, 1);
            preparingComposerRequest = true;
            NotifyComposerRequest();
            try
            {
                Kora.Core.Providers.ProviderProfileTuple? profile = null;
                string? modelReadback = null;
                if (modelCommand is not null)
                {
                    if (providers is null) { throw new ConversationRecoveryException("Model settings aren't available in this conversation. Nothing was sent."); }
                    var draft = await providers.Inspect(target.Authority.SessionId, origin, Current, lifetime.Token);
                    try
                    {
                        try { profile = RequestOnlyModelSelection.Resolve(draft, modelCommand); }
                        catch (InvalidOperationException exception) { throw new ConversationRecoveryException(exception.Message); }
                        var model = draft.Observation.For(profile.Service).Models.Single(item => item.Id == profile.Model);
                        modelReadback = "Use " + SettingsText.Service(profile.Service) + " " + model.Label + " with "
                            + model.Reasoning.Single(item => item.Id == profile.Reasoning).Label + " effort and "
                            + model.Context.Single(item => item.Id == profile.Context).Label + " context for this request only in "
                            + (target.Metadata?.Name.Value ?? SessionName.Default) + ". Your unsent message has "
                            + body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + " characters. Review the complete message on screen. App and session model settings stay unchanged."
                            + " Say 'confirm request model' to send once, or 'cancel request model' to keep editing.";
                    }
                    finally { providers.Discard(draft); }
                }
                composerRequests ??= conversation!.CreateRequestCommands();
                var result = await composerRequests.ExecuteAsync(new(SessionCommandOperation.RequestReview,
                    target.Authority.SessionId.Value, target.Authority.Generation.Value, target.Metadata?.Revision.Value ?? 0)
                { RequestBody = body, RequestLocalProfile = profile }, origin, Current, lifetime.Token);
                if (origin == RequestOrigin.ActivatedVoice)
                {
                    if (readback is null) { throw new ConversationRecoveryException("Spoken model review isn't available. Type 'Use <model> for this request only' to review your message. Nothing was sent."); }
                    try { await readback(modelReadback!, Current, lifetime.Token); }
                    catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException
                        or IOException or TimeoutException or UnauthorizedAccessException)
                    {
                        throw new ConversationRecoveryException("The spoken model review could not finish. Type 'Use <model> for this request only' to review your message. Nothing was sent.", exception);
                    }
                }
                if (!Current()) { throw new OperationCanceledException("The original composer review was retired. Nothing submitted."); }
                composerRequestReview = result.RequestReview
                    ?? throw new InvalidDataException("The exact composer request review was not returned.");
                composerRequestModelDescription = modelReadback;
                conversationStatus = "Check your message below, then confirm to send it or cancel to keep editing.";
            }
            catch
            {
                RetireComposerRequest();
                throw;
            }
            finally { preparingComposerRequest = false; NotifyComposerRequest(); }
        }, origin: origin, requireOriginalInput: modelCommand is not null);

    internal Task ExecuteRequestOnlyModelAsync(ModelChangeCommand command, RequestOrigin origin, Func<bool> admitted,
        Func<string, Func<bool>, CancellationToken, Task>? readback, CancellationToken token)
    {
        if (command.Kind is ModelChangeKind.RequestConfirm or ModelChangeKind.RequestCancel
            && composerRequestReview?.LocalRequestProfile is null)
        {
            conversationStatus = "No request-only model review is waiting. Enter your message, then say 'Use <model> for this request only'. Nothing was sent.";
            NotifyConversation();
            return Task.CompletedTask;
        }
        if (command.Kind == ModelChangeKind.RequestCancel)
        { return CancelComposerRequest(composerRequestReview, composerRequestEpoch); }
        if (command.Kind == ModelChangeKind.RequestConfirm)
        {
            return ConfirmComposerRequestAsync(composerRequestReview, composerRequestEpoch, admitted);
        }
        return ReviewComposerRequestAsync(selected, composerBody, composerBufferRevision, selectionEpoch,
            access.ControlRevision, command, origin, admitted, readback, token);
    }

    internal Func<Task> CaptureComposerRequestDecision(bool confirm)
    {
        var review = composerRequestReview;
        var attempt = composerRequestEpoch;
        return () => confirm ? ConfirmComposerRequestAsync(review, attempt) : CancelComposerRequest(review, attempt);
    }

    private Task ConfirmComposerRequestAsync(SessionRequestReview? expected, long attempt, Func<bool>? admitted = null) =>
        RunConversationAsync(async (target, live) =>
        {
            var review = composerRequestReview;
            if (review is null || !ReferenceEquals(review, expected) || composerRequestEpoch != attempt
                || target != review.Target || composerRequestCurrent?.Invoke() != true || admitted?.Invoke() == false)
            { throw new InvalidOperationException("The exact composer request review changed or was cancelled. No newer review was confirmed."); }
            var buffer = composerBufferRevision;
            var source = composerRequestCurrent
                ?? throw new InvalidOperationException("The original composer source owner is unavailable.");
            var accepted = composerRequestAccepted
                ?? throw new InvalidOperationException("The original composer acceptance owner is unavailable.");
            composerRequestReview = null;
            var result = await composerRequests!.ExecuteAsync(new(SessionCommandOperation.RequestConfirm,
                review.Target.Authority.SessionId.Value) { RequestReviewId = review.Id },
                RequestOrigin.LocalUi, () => source() && (admitted?.Invoke() ?? true), lifetime.Token);
            var receipt = result.RequestSubmission
                ?? throw new InvalidDataException("The original composer submission receipt was not returned.");
            accepted();
            composerRequestCurrent = null;
            composerRequestAccepted = null;
            composerRequestModelDescription = null;
            if (!live()) { throw new OperationCanceledException("The original composer submission presentation changed. Inspect its exact receipts."); }
            if (composerBufferRevision == buffer && string.Equals(composerBody, review.Body, StringComparison.Ordinal))
            {
                composerBody = string.Empty;
                Interlocked.Increment(ref composerBufferRevision);
            }
            RememberUnsent();
            PublishConversationCompletion(receipt.Message);
            if (receipt.Message.Outcome is null) { conversationStatus = result.Message; }
            else { PresentTerminalConversationStatus(receipt); }
        }, submission: true);

    private Task CancelComposerRequest(SessionRequestReview? expected, long attempt)
    {
        if (composerRequestEpoch != attempt || !ReferenceEquals(composerRequestReview, expected))
        {
            Failure(logger, nameof(InvalidOperationException));
            conversationStatus = string.Empty;
        }
        else
        {
            RetireComposerRequest();
            conversationStatus = string.Empty;
        }
        NotifyConversation();
        return Task.CompletedTask;
    }

    private void RetireComposerRequest()
    {
        composerRequestEpoch++;
        composerRequests?.Retire();
        composerRequestReview = null;
        composerRequestCurrent = null;
        composerRequestAccepted = null;
        preparingComposerRequest = false;
    }

    private void NotifyComposerRequest()
    {
        if (composerRequestCurrent?.Invoke() == false) { RetireComposerRequest(); }
        OnPropertyChanged(nameof(CanReviewComposerRequest));
        OnPropertyChanged(nameof(CanConfirmComposerRequest));
        OnPropertyChanged(nameof(CanCancelComposerRequest));
        OnPropertyChanged(nameof(ComposerRequestReviewText));
    }
}
