using System.Globalization;

using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SessionRequestCommandService? expiredOrdinaryCommands;
    private SessionRequestReview? expiredOrdinaryReview;
    private Func<bool>? expiredOrdinaryCurrent;
    private Action? expiredOrdinaryAccepted;
    internal Func<Func<bool>>? CaptureFreshOrdinaryInput { get; set; }

    public bool CanReviewExpiredOrdinary => CanReadConversation && access.CanControl && selected is { Authority.IsActive: true } target
        && CaptureFreshOrdinaryInput is not null && selectedAnswerRecord is
            { OrdinaryText: true, Version: 1, Revision: 2, Outcome: ModelTurnOutcome.Denied, Reason: ModelTurnReason.ContextExpired } source
        && source.Generation == target.Authority.Generation;
    public bool CanConfirmExpiredOrdinary => CanCompose && expiredOrdinaryReview is not null
        && expiredOrdinaryCurrent?.Invoke() == true;
    public string ExpiredOrdinaryReviewText => !closed && access.CanInspect && expiredOrdinaryReview is { ExpiredSource: { } source } review
        && expiredOrdinaryCurrent?.Invoke() == true
        ? "Send this text as a new message on this device?\nConversation: "
            + (review.Target.Metadata?.Name.Value ?? SessionName.Default)
            + "\nThe original " + (source.Message.Request.Origin == RequestOrigin.ActivatedVoice ? "spoken" : "typed")
            + " message expired before it ran. The original model and account weren't recorded."
            + "\nThis new request comes from Chat and uses the current on-device provider: " + review.CurrentLocalProvider?.Provider + "."
            + DescribeRequestProfile(review.RetryProviderProfile)
            + "\nReview expires: " + LocalTimeDisplay.Format(review.ExpiresAt)
            + "\nConfirm to save this message at the end of the queue. Its 15-second time limit starts when you confirm."
            + " No previous messages, instructions, memories, attachments, tools or approvals will be used. Nothing goes online."
            + " A session instruction or paused queue can block the request. Confirming won't resume sending."
            + "\nThe original result and any unsent message stay unchanged.\n\nOriginal message:\n" + review.Body
        : string.Empty;

    private static string DescribeRequestProfile(ProviderProfileTuple? profile) => profile is null
        ? "\nThis request stays on this device. No account or model profile is configured."
        : $"\nCurrent service: {profile.Service}. Account: {profile.Account.Value}. Model: {profile.Model.Value}."
            + $" Thinking level: {profile.Reasoning.Value}. Context size: {profile.Context.Value}.";

    public Task ReviewExpiredOrdinaryAsync(Func<bool>? presented = null) => RunConversationAsync(async (target, live) =>
    {
        ClearExpiredOrdinary();
        var source = selectedAnswerRecord ?? throw new InvalidOperationException("Select one expired ordinary USER record.");
        if (!ObservedConversationMessages.Any(item => ReferenceEquals(item, source)))
        { throw new InvalidOperationException("Select an actual currently observed original USER row; reconstructed sources are unavailable."); }
        var input = (CaptureFreshOrdinaryInput
            ?? throw new InvalidOperationException("Fresh original native input admission is unavailable."))();
        var selection = Interlocked.Read(ref answerSelectionRevision);
        var buffer = Interlocked.Read(ref composerBufferRevision);
        var dictation = dictationSourceRevision;
        var accepted = 0;
        // Receipt presentation retires the row, not the accepted request's unchanged input authority.
        bool SourceLive() => live() && input() && access.CanControl && presented?.Invoke() != false
            && (Volatile.Read(ref accepted) != 0
                || selection == Interlocked.Read(ref answerSelectionRevision) && ReferenceEquals(selectedAnswerRecord, source))
            && buffer == Interlocked.Read(ref composerBufferRevision) && dictation == dictationSourceRevision
            && Dictation?.IsActive != true;
        expiredOrdinaryCommands ??= conversation!.CreateRequestCommands();
        var result = await expiredOrdinaryCommands.ExecuteAsync(new(SessionCommandOperation.RequestReview,
            target.Authority.SessionId.Value, target.Authority.Generation.Value, target.Metadata?.Revision.Value ?? 0)
            { RequestExpiredMessage = source }, RequestOrigin.LocalUi, SourceLive, lifetime.Token);
        if (!SourceLive()) { throw new OperationCanceledException("The selected source, input, capture or private admission changed."); }
        expiredOrdinaryReview = result.RequestReview;
        expiredOrdinaryCurrent = SourceLive;
        expiredOrdinaryAccepted = () => Volatile.Write(ref accepted, 1);
        conversationStatus = "Check the expired message and what will happen if you send it again. Nothing has been sent.";
    });

    internal Func<Task> CaptureExpiredOrdinaryDecision(bool confirm)
    {
        var expected = expiredOrdinaryReview;
        return () => confirm ? ConfirmExpiredOrdinaryAsync(expected) : CancelExpiredOrdinaryAsync(expected);
    }

    public Task ConfirmExpiredOrdinaryAsync() => ConfirmExpiredOrdinaryAsync(expiredOrdinaryReview);

    private Task ConfirmExpiredOrdinaryAsync(SessionRequestReview? expected) => RunConversationAsync(async (_, _) =>
    {
        var review = expiredOrdinaryReview ?? throw new InvalidOperationException("Review one exact expired ordinary USER source first.");
        if (!ReferenceEquals(review, expected))
        { throw new InvalidOperationException("The fresh review changed. An older click cannot confirm newer content."); }
        var accepted = expiredOrdinaryAccepted;
        expiredOrdinaryReview = null;
        var result = await expiredOrdinaryCommands!.ExecuteAsync(new(SessionCommandOperation.RequestConfirm,
            review.Target.Authority.SessionId.Value) { RequestReviewId = review.Id },
            RequestOrigin.LocalUi, () => !closed && access.CanInspect && access.CanControl, lifetime.Token,
            expiredOrdinaryAccepted: accepted);
        conversationPage = null;
        completedConversationMessage = result.RequestSubmission!.Message;
        conversationStatus = string.Empty;
    }, submission: true);

    private Task CancelExpiredOrdinaryAsync(SessionRequestReview? expected)
    {
        if (ReferenceEquals(expected, expiredOrdinaryReview)) { CancelExpiredOrdinary(); }
        return Task.CompletedTask;
    }

    public void CancelExpiredOrdinary()
    {
        ClearExpiredOrdinary();
        conversationStatus = string.Empty;
        NotifyConversation();
    }

    private void ClearExpiredOrdinary()
    {
        expiredOrdinaryCommands?.Retire();
        expiredOrdinaryReview = null;
        expiredOrdinaryCurrent = null;
        expiredOrdinaryAccepted = null;
    }

    private void NotifyExpiredOrdinary()
    {
        OnPropertyChanged(nameof(CanReviewExpiredOrdinary));
        OnPropertyChanged(nameof(CanConfirmExpiredOrdinary));
        OnPropertyChanged(nameof(ExpiredOrdinaryReviewText));
    }
}
