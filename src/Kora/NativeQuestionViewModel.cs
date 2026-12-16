using System.Diagnostics;
using System.Text.Json;

using Kora.Application.Infrastructure;
using Kora.Application.Interaction;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class NativeQuestionViewModel : ObservableObject
{
    private static readonly JsonSerializerOptions ReviewFormat = new() { WriteIndented = true };
    private readonly HostQuestionService questions;
    private readonly HostAuthorizationService authorization;
    private readonly HostQuestionReviewService reviews;
    private readonly Func<bool> canInteract;
    private Func<Func<bool>> captureSelectedQuestion = static () => static () => true;
    private bool CanUseSelectedQuestion() => captureSelectedQuestion().Invoke();
    private readonly TimeProvider time;
    private readonly ILogger<NativeQuestionViewModel> logger;
    private readonly ActivityLink[] links;
    private readonly Func<HostQuestionKey, Task<HostInteractionDecision>>? cancel;
    private Func<HostQuestionRecord, RequestOrigin, Func<bool>, Task<HostInteractionDecision>>? questionVoiceCancellation;
    private readonly bool dismissible;
    private readonly bool explainClipboardRead;
    // Terminal state and its receipt share one boundary. No I/O, gates or notifications run under it.
    private readonly Lock stateGate = new();
    private readonly TaskCompletionSource<HostInteractionDecision> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource? pendingOperation;
    private HostQuestionRecord question;
    private HostQuestionKey? reviewedKey;
    private HostQuestionKey? displayedReviewKey;
    private bool busy;
    private bool closed;
    private bool cleared;
    private bool withdrawn;
    private long presentationRevision;
    private string status = "Choose an answer. Editing is local; Save draft and Submit are explicit.";
    private string reviewText = string.Empty;
    private string mcpReviewText = string.Empty;
    private SpokenApprovalReadback? spokenApprovalReadback;
    private PendingOperationExplanation? policyExplanation;
    private QuestionAnswer answer;
    private HostQuestionVoiceReplyService? voiceReplies;
    private Func<bool> ownsVoiceTarget = static () => false;
    private Func<bool> visibleVoicePresenter = static () => false;
    private HostQuestionKey? voiceTarget;
    private int voicePresenterCount;
    private bool conversationalReplyAttempted;
    private long draftRevision;
    internal QuestionClipboardAnswer? ClipboardAnswer { get; private set; }
    internal void BindClipboardAnswer(QuestionClipboardAnswer clipboard) => ClipboardAnswer = clipboard;
    internal void ClipboardChanged() => Notify();
    internal bool IsClipboardTargetLive(HostQuestionRecord target)
    {
        var eligible = canInteract() && CanUseSelectedQuestion();
        lock (stateGate)
        {
            return eligible && !closed && !cleared && ReferenceEquals(question, target)
                && question.Status == QuestionStatus.Pending
                && HostInteractionLifetime.Remaining(question.ExpiresAt, time.GetUtcNow()) != TimeSpan.Zero;
        }
    }

    internal async Task<bool> ValidateClipboardTargetAsync(HostQuestionRecord target)
    {
        if (!IsClipboardTargetLive(target)) { return false; }
        using var activity = HostActivity.BeginRoot(target.Key.Request, HostActivityLayer.Desktop, HostOperation.Presentation, links);
        var decision = await reviews.ReviewAsync(target.Key, CancellationToken.None);
        var valid = IsClipboardTargetLive(target) && decision is { Outcome: HostInteractionOutcome.Presented, Question: { } exact }
            && exact.Key == target.Key && exact.SessionGeneration == target.SessionGeneration
            && exact.ExpiresAt == target.ExpiresAt && exact.Proposal is null
            && exact.Spec.Kind == target.Spec.Kind
            && string.Equals(exact.Spec.Purpose, target.Spec.Purpose, StringComparison.Ordinal)
            && string.Equals(exact.Spec.SourceId, target.Spec.SourceId, StringComparison.Ordinal)
            && string.Equals(exact.Spec.Text, target.Spec.Text, StringComparison.Ordinal)
            && exact.Spec.MaximumTextLength == target.Spec.MaximumTextLength;
        activity.Complete(valid ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
        return valid;
    }

    internal void SetClipboardDraft(QuestionAnswer value)
    {
        lock (stateGate) { answer = value; }
        Notify();
    }

    internal void RestoreClipboardDraft(QuestionAnswer expected, QuestionAnswer previous)
    {
        lock (stateGate)
        {
            if (!closed && !cleared && ReferenceEquals(answer, expected)) { answer = previous; }
        }
        Notify();
    }
    internal void BindMcpReview(Kora.Application.Mcp.McpReview review)
    {
        if (question.Proposal is null || !review.IsBoundTo(question.Proposal))
        { throw new InvalidOperationException("The native MCP review does not match the exact operation."); }
        mcpReviewText = review.NativeText;
        spokenApprovalReadback = SpokenApprovalReadback.ForMcpToolCall(question, review)
            ?? SpokenApprovalReadback.ForMcpProcess(question, review)
            ?? SpokenApprovalReadback.ForMcpCapability(question, review)
            ?? SpokenApprovalReadback.ForResultContinuation(question, review);
    }
    internal void BindWebPageReadback(Uri address) =>
        spokenApprovalReadback = SpokenApprovalReadback.ForWebPage(question, address);
    /// <summary>Shows a script or the resource it wants above the host record when the user reviews.</summary>
    internal void BindReviewText(string text) => mcpReviewText = text;
    internal void BindScreenToolReadback() =>
        spokenApprovalReadback = SpokenApprovalReadback.ForScreenTool(question);
    internal string VoiceReplyStatus => voiceReplies?.Status ?? "Question voice reply unavailable. Use native answer controls.";
    internal bool IsVoiceReplyActive => voiceReplies?.IsActive == true;
    internal bool IsForm => Question.Spec.Kind == QuestionKind.Form;
    internal bool CanEditFieldByVoice => voiceReplies is not null && IsEditable && !IsApproval
        && ClipboardAnswer?.IsActive != true
        && ownsVoiceTarget() && voicePresenterCount == 1 && visibleVoicePresenter() && !IsVoiceReplyActive;
    internal bool CanAnswerByVoice => !IsForm && CanEditFieldByVoice;

    internal Task AnswerFieldByVoiceAsync(string fieldId)
    {
        if (!IsForm || !CanEditFieldByVoice) { StopVoiceReply(); return Task.CompletedTask; }
        var exact = Question;
        var revision = draftRevision;
        voiceTarget = exact.Key;
        return voiceReplies!.OpenFieldAsync(exact, fieldId,
            () => ownsVoiceTarget() && voicePresenterCount == 1 && visibleVoicePresenter()
                && IsEditable && ReferenceEquals(Question, exact) && revision == draftRevision,
            value =>
            {
                if (ReferenceEquals(Question, exact) && revision == draftRevision) { EditField(value); }
            }, CancellationToken.None);
    }

    internal void EditField(QuestionFieldAnswer value)
    {
        var currentAnswer = Answer;
        Edit(new([], fields: currentAnswer.Fields.Where(field => !string.Equals(field.FieldId, value.FieldId, StringComparison.Ordinal)).Append(value)));
    }

    internal void BindVoiceReplies(HostQuestionVoiceReplyService? replies, Func<bool> ownsTarget)
    {
        voiceReplies = replies;
        ownsVoiceTarget = ownsTarget;
        if (replies is not null) { replies.Changed += OnVoiceReplyChanged; }
    }

    internal void BindVisibleVoicePresenter(Func<bool> visible)
    {
        StopVoiceReply();
        voicePresenterCount++;
        visibleVoicePresenter = visible;
        if (voicePresenterCount > 1 && string.Equals(question.Spec.Purpose,
            Kora.Application.Skills.OwnedSkillInputQuestions.Purpose, StringComparison.Ordinal))
        { Close("Competing skill input presenters retired this collection. Start a fresh exact source review."); }
    }

    internal Task AnswerByVoiceAsync(bool afterPlayback = false)
    {
        if (!CanAnswerByVoice) { StopVoiceReply(); return Task.CompletedTask; }
        voiceTarget = Key;
        var exact = Question;
        return voiceReplies!.OpenAsync(exact,
            () => ownsVoiceTarget() && voicePresenterCount == 1 && visibleVoicePresenter() && IsEditable && Key == exact.Key,
            AcceptVoiceDecision, afterPlayback, CancellationToken.None);
    }

    internal Task TryConversationalReplyAsync()
    {
        if (conversationalReplyAttempted) { return Task.CompletedTask; }
        if (IsApproval)
        {
            if (voiceReplies is null || !IsEditable || HasPolicyExplanation || !ownsVoiceTarget()
                || voicePresenterCount != 1 || !visibleVoicePresenter() || IsVoiceReplyActive
                || CaptureSpokenToolApproval(ownsVoiceTarget) is not { } approval)
            { return Task.CompletedTask; }
            conversationalReplyAttempted = true;
            voiceTarget = Key;
            var presentation = presentationRevision;
            var draft = draftRevision;
            return voiceReplies.OpenApprovalAsync(approval,
                () => ownsVoiceTarget() && voicePresenterCount == 1 && visibleVoicePresenter()
                    && !HasPolicyExplanation && IsClipboardTargetLive(approval.Question)
                    && presentation == presentationRevision && draft == draftRevision,
                CancellationToken.None);
        }
        if (!CanAnswerByVoice) { return Task.CompletedTask; }
        conversationalReplyAttempted = true;
        voiceTarget = Key;
        var exact = Question;
        return voiceReplies!.OpenConversationalAsync(exact,
            () => ownsVoiceTarget() && voicePresenterCount == 1 && visibleVoicePresenter() && IsEditable
                && ReferenceEquals(Question, exact),
            AcceptVoiceDecision, CancellationToken.None);
    }

    internal void StopVoiceReply()
    {
        if (voiceTarget is not null)
        {
            voiceTarget = null;
            voiceReplies?.Retire("Reply cancelled or presenter changed. Microphone closed; question remains answerable.");
        }
    }

    private void AcceptVoiceDecision(HostInteractionDecision decision)
    {
        lock (stateGate)
        {
            if (closed || cleared || decision.Outcome != HostInteractionOutcome.Answered
                || decision.Question is not { } accepted || accepted.Key != question.Key.Next()
                || accepted.SessionGeneration != question.SessionGeneration) { return; }
            question = accepted;
            closed = true;
            ClearAnswer();
            status = "Exact question answered by local voice. Microphone closed.";
            completion.TrySetResult(decision);
        }
        Notify();
    }

    private void OnVoiceReplyChanged(object? sender, EventArgs args)
    {
        void Update()
        {
            OnPropertyChanged(nameof(VoiceReplyStatus));
            OnPropertyChanged(nameof(IsVoiceReplyActive));
            OnPropertyChanged(nameof(CanAnswerByVoice));
        }
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) { Update(); }
        else { Avalonia.Threading.Dispatcher.UIThread.Post(Update); }
    }

    internal NativeQuestionViewModel(HostQuestionRecord question, HostQuestionService questions,
        HostAuthorizationService authorization, HostQuestionReviewService reviews, Func<bool> canInteract,
        TimeProvider time, ILogger<NativeQuestionViewModel> logger,
        Func<HostQuestionKey, Task<HostInteractionDecision>>? cancel = null, bool dismissible = false,
        bool explainClipboardRead = false)
    {
        this.question = question;
        this.questions = questions;
        this.authorization = authorization;
        this.reviews = reviews;
        this.canInteract = canInteract;
        this.time = time;
        this.logger = logger;
        this.cancel = cancel;
        this.dismissible = dismissible;
        this.explainClipboardRead = explainClipboardRead;
        links = Activity.Current is { } activity ? [new(activity.Context)] : [];
        answer = question.Draft ?? EmptyAnswer();
    }

    internal HostQuestionRecord Question { get { lock (stateGate) { return question; } } }
    internal HostQuestionKey Key { get { lock (stateGate) { return question.Key; } } }
    internal QuestionAnswer Answer { get { lock (stateGate) { return answer; } } }
    internal string Status { get { lock (stateGate) { return status; } } }
    internal string ReviewText { get { lock (stateGate) { return reviewText; } } }
    internal bool SupportsPolicyExplanation => explainClipboardRead;
    internal bool HasPolicyExplanation { get { lock (stateGate) { return policyExplanation is not null; } } }
    internal string PolicyExplanationText
    {
        get
        {
            lock (stateGate)
            {
                if (policyExplanation is not { } observed) { return string.Empty; }
                var grant = observed.ApplicableGrant is { } exact
                    ? $"Matching exact {exact.Scope} grant {exact.Id.Value:D} (revision {exact.Revision.Value}) was observed; "
                        + "it has not been reserved or consumed."
                    : "No applicable exact grant was observed. This read still needs native Once, This session or Always approval.";
                return "Explanation only: clipboard.read permits the current plain-text clipboard to be shown in a temporary native preview.\n"
                    + $"Session level when checked: {observed.SessionPolicy.DisplayName}.\n"
                    + grant + "\nExact clipboard-read permission is still required independently of the session level. "
                    + "This explanation does not permit model use, writing, speech or history, and gives no permission to execute. No clipboard content has been read.\n"
                    + "Returning to the same approval checks these facts again. Approval and execution still perform their usual fresh checks. "
                    + "No sensitive content is disclosed by this explanation.";
            }
        }
    }
    internal bool HasPresentation { get { lock (stateGate) { return !cleared; } } }
    internal bool HasPendingOperation { get { lock (stateGate) { return busy; } } }
    internal bool IsWithdrawn { get { lock (stateGate) { return withdrawn; } } }
    internal bool IsApproval { get { lock (stateGate) { return question.Proposal is not null; } } }
    internal bool IsEditable
    {
        get
        {
            var eligible = canInteract() && CanUseSelectedQuestion();
            var now = time.GetUtcNow();
            lock (stateGate) { return eligible && IsEditableAt(now); }
        }
    }
    internal void BindSelectedQuestion(Func<Func<bool>> capture) => captureSelectedQuestion = capture;

    internal Func<bool>? CaptureNavigationEligibility()
    {
        HostQuestionRecord expected;
        long presentation;
        lock (stateGate)
        {
            expected = question;
            presentation = presentationRevision;
        }
        bool Current()
        {
            var eligible = canInteract();
            var now = time.GetUtcNow();
            lock (stateGate)
            {
                return eligible && !closed && !cleared && !withdrawn
                    && question.Status == QuestionStatus.Pending && !completion.Task.IsCompleted
                    && question.Key == expected.Key && question.SessionGeneration == expected.SessionGeneration
                    && question.ExpiresAt == expected.ExpiresAt && presentation == presentationRevision
                    && HostInteractionLifetime.Remaining(expected.ExpiresAt, now) != TimeSpan.Zero;
            }
        }
        return Current() ? Current : null;
    }

    internal void RetireSelectedQuestionPresentation()
    {
        StopVoiceReply();
        ClipboardAnswer?.Clear();
        lock (stateGate)
        {
            reviewedKey = null;
            displayedReviewKey = null;
            reviewText = string.Empty;
            policyExplanation = null;
            presentationRevision++;
        }
        Notify();
    }
    internal bool CanSubmit
    {
        get
        {
            if (!IsEditable || ClipboardAnswer?.BlocksSubmission == true) { return false; }
            lock (stateGate)
            {
                return !closed && !cleared && !busy && policyExplanation is null && question.Spec.Accepts(answer, submitting: true)
                    && (question.Proposal is null || (reviewedKey == question.Key && displayedReviewKey == question.Key));
            }
        }
    }
    internal bool CanSaveDraft
    {
        get
        {
            if (!IsEditable || ClipboardAnswer?.IsActive == true) { return false; }
            lock (stateGate) { return !closed && !cleared && !busy && !IsForm && question.Spec.Accepts(answer, submitting: false); }
        }
    }
#pragma warning disable VSTHRD003 // Exposes the owned interaction receipt; asynchronous observers leave the dispatcher available for completion.
    internal Task<HostInteractionDecision> Completion => completion.Task;
#pragma warning restore VSTHRD003
    internal Task OperationQuiescence
    {
        get
        {
            Task operation;
            lock (stateGate) { operation = pendingOperation?.Task ?? Task.CompletedTask; }
            return Task.WhenAll(operation, ClipboardAnswer?.Quiescence ?? Task.CompletedTask);
        }
    }

    internal void Edit(QuestionAnswer value)
    {
        StopVoiceReply();
        if (!IsEditable)
        {
            ClipboardAnswer?.ManualEdit();
            RefreshEligibility();
            return;
        }
        string editStatus;
        lock (stateGate)
        {
            if (closed || cleared || busy) { return; }
            answer = value;
            draftRevision++;
            if (IsForm) { reviewText = string.Empty; reviewedKey = null; displayedReviewKey = null; }
            editStatus = question.Spec.Accepts(value, submitting: false)
                ? "Unsubmitted local edit. Save draft or Submit explicitly."
                : "Invalid answer: use the displayed choice and text bounds; nothing was shortened or saved.";
        }
        ClipboardAnswer?.ManualEdit();
        ReportOutcome(editStatus, value);
    }

    internal Task SaveDraftAsync()
    {
        if (ClipboardAnswer?.IsActive == true)
        {
            ReportOutcome("Clipboard answer drafts are kept only in memory. Separately choose Submit answer, or cancel the clipboard review to keep your manual draft.");
            return Task.CompletedTask;
        }
        HostQuestionKey target;
        QuestionAnswer value;
        lock (stateGate) { target = question.Key; value = answer; }
        return DecideAsync(target, () => questions.DraftAsync(target, value, RequestOrigin.LocalUi, CancellationToken.None));
    }

    internal async Task SubmitAsync()
    {
        var clipboard = ClipboardAnswer;
        var clipboardSubmission = clipboard?.HasAccepted == true;
        if (clipboardSubmission)
        {
            Task pending;
            lock (stateGate) { pending = pendingOperation?.Task ?? Task.CompletedTask; }
#pragma warning disable VSTHRD003 // Joins this question owner's existing exact-record review before validating the deliberate Submit.
            await pending;
#pragma warning restore VSTHRD003
        }
        if (clipboard is not null && !await clipboard.ValidateSubmitAsync()) { return; }
        HostQuestionKey target;
        QuestionAnswer value;
        bool approval;
        bool needsReview;
        lock (stateGate)
        {
            if (closed || cleared) { return; }
            target = question.Key;
            value = answer;
            approval = question.Proposal is not null;
            needsReview = approval && (policyExplanation is not null || reviewedKey != target || displayedReviewKey != target);
            if (needsReview) { status = "Review the exact current operation before approval. Reading does not approve or use it."; }
        }
        if (needsReview)
        {
            Notify();
            return;
        }
        await DecideAsync(target, () => approval
            ? authorization.ApproveAsync(target, value, RequestOrigin.LocalUi, CancellationToken.None)
            : clipboardSubmission
                ? questions.SubmitNativeReplyAsync(target, question.SessionGeneration, value,
                    () => clipboard!.CanCommit, CancellationToken.None)
                : questions.SubmitAsync(target, value, RequestOrigin.LocalUi, CancellationToken.None));
    }

    internal Task CancelAsync()
    {
        var target = Key;
        return DecideAsync(target, () => cancel is null
            ? questions.CancelAsync(target, CancellationToken.None) : new(cancel(target)));
    }

    internal void BindQuestionVoiceCancellation(
        Func<HostQuestionRecord, RequestOrigin, Func<bool>, Task<HostInteractionDecision>> cancelExact) =>
        questionVoiceCancellation = cancelExact;

    internal Kora.Application.ViewModels.MainViewModel.QuestionVoiceCommandTarget? CaptureQuestionVoiceCommand(Func<bool> ownsTarget)
    {
        var expected = Question;
        var value = Answer;
        var presentation = presentationRevision;
        var draft = draftRevision;
        bool Current(bool duringCommit = false) => canInteract() && CanUseSelectedQuestion() && ownsTarget()
            && voicePresenterCount == 1 && visibleVoicePresenter() && ClipboardAnswer?.IsActive != true
            && (duringCommit || !HasPendingOperation) && HasPresentation && !Completion.IsCompleted
            && ReferenceEquals(Question, expected) && expected.Proposal is null
            && presentation == presentationRevision && draft == draftRevision
            && expected.Status == QuestionStatus.Pending
            && HostInteractionLifetime.Remaining(expected.ExpiresAt, time.GetUtcNow()) != TimeSpan.Zero;
        if (!Current()) { return null; }
        return new(expected, () => Current(), async admitted =>
        {
            using var activity = HostActivity.BeginRoot(expected.Key.Request, HostActivityLayer.Desktop,
                HostOperation.Presentation, links);
            var result = await questions.ReviewReplyAsync(expected.Key, expected.SessionGeneration,
                () => Current() && admitted(), CancellationToken.None);
            activity.Complete(result.Outcome == HostInteractionOutcome.Presented
                ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            return result;
        }, async admitted =>
        {
            if (!Current() || !admitted() || !CanAnswerByVoice) { return false; }
            voiceTarget = expected.Key;
            await voiceReplies!.OpenAsync(expected, () => Current() && admitted() && ownsVoiceTarget(),
                AcceptVoiceDecision, afterPlayback: false, CancellationToken.None);
            return voiceReplies.IsActive;
        }, async (channel, admitted) =>
        {
            if (!Current() || !admitted() || cancel is not null && questionVoiceCancellation is null)
            { return new(HostInteractionOutcome.Denied, "exact-question-cancellation-unavailable"); }
            HostInteractionDecision? result = null;
            await DecideAsync(expected.Key, async () =>
            {
                bool Eligible() => Current(duringCommit: true) && admitted();
                result = questionVoiceCancellation is { } cancelExact
                    ? await cancelExact(expected, channel, Eligible)
                    : await questions.CancelAsync(expected, channel, Eligible, CancellationToken.None);
                return result;
            });
            return result ?? new(HostInteractionOutcome.Denied, "exact-question-cancellation-unavailable");
        }, value, async (channel, admitted) =>
        {
            bool Eligible() => Current(duringCommit: true) && admitted()
                && ReferenceEquals(Answer, value) && ClipboardAnswer?.BlocksSubmission != true;
            if (!Current() || !Eligible() || expected.Spec.Kind != QuestionKind.Form
                || !(string.Equals(expected.Spec.SourceId, Kora.Core.Dependencies.LocalModelQuestionPolicy.SourceId, StringComparison.Ordinal)
                    || expected.Spec.IsMcpArgumentsForm)
                || !expected.Spec.Accepts(value, submitting: true)
                || channel is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
            { return new(HostInteractionOutcome.Denied, "exact-form-submission-unavailable"); }
            HostInteractionDecision? result = null;
            await DecideAsync(expected.Key, async () =>
            {
                result = channel == RequestOrigin.ActivatedVoice
                    ? await questions.SubmitReplyAsync(expected.Key, expected.SessionGeneration, value, Eligible, CancellationToken.None)
                    : await questions.SubmitNativeReplyAsync(expected.Key, expected.SessionGeneration, value, Eligible, CancellationToken.None);
                return result;
            });
            return result ?? new(HostInteractionOutcome.Denied, "exact-form-submission-unavailable");
        });
    }

    internal Kora.Application.ViewModels.MainViewModel.SpokenToolApprovalTarget? CaptureSpokenToolApproval(Func<bool> ownsTarget,
        bool includePolicyExplanation = false)
    {
        var expected = Question;
        var presentation = presentationRevision;
        var draft = draftRevision;
        var explanation = policyExplanation;
        bool Current(bool duringCommit = false)
        {
            if (!canInteract() || !CanUseSelectedQuestion() || !ownsTarget()) { return false; }
            lock (stateGate)
            {
                return !closed && !cleared && (duringCommit || !busy) && ReferenceEquals(question, expected)
                    && presentation == presentationRevision && draft == draftRevision
                    && ReferenceEquals(policyExplanation, explanation)
                    && expected.Status == QuestionStatus.Pending
                    && HostInteractionLifetime.Remaining(expected.ExpiresAt, time.GetUtcNow()) != TimeSpan.Zero;
            }
        }
        if (!HostAuthorizationService.SupportsSpokenReply(expected) || !Current()
            || explanation is not null && !includePolicyExplanation
            || SpokenApprovalReadback.IsRequired(expected) && spokenApprovalReadback is null)
        { return null; }
        return new(expected, () => Current(), async (channel, admitted) =>
        {
            using var activity = HostActivity.BeginRoot(expected.Key.Request, HostActivityLayer.Desktop,
                HostOperation.Presentation, links);
            if (HasPolicyExplanation)
            {
                activity.Complete(HostOperationOutcome.Failed);
                return new(HostInteractionOutcome.Denied, "return-to-approval-before-review");
            }
            var result = await authorization.ReviewReplyAsync(expected, channel,
                () => Current() && admitted(), CancellationToken.None);
            activity.Complete(result.Outcome == HostInteractionOutcome.Presented
                ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            return result;
        }, async (reply, channel, admitted) =>
        {
            var operation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!Current() || !admitted() || HasPolicyExplanation
                || reply.Decision is not (Kora.Core.Commands.SpokenApprovalReply.Operation.Once
                    or Kora.Core.Commands.SpokenApprovalReply.Operation.Session
                    or Kora.Core.Commands.SpokenApprovalReply.Operation.Always
                    or Kora.Core.Commands.SpokenApprovalReply.Operation.Deny))
            { return new(HostInteractionOutcome.Denied, "exact-approval-reply-unavailable"); }
            using var activity = HostActivity.BeginRoot(expected.Key.Request, HostActivityLayer.Desktop,
                HostOperation.Presentation, links);
            lock (stateGate)
            {
                if (busy || closed || cleared || !ReferenceEquals(question, expected))
                {
                    activity.Complete(HostOperationOutcome.Failed);
                    return new(HostInteractionOutcome.Denied, "exact-approval-reply-unavailable");
                }
                busy = true;
                pendingOperation = operation;
            }
            try
            {
                Notify();
                bool Eligible() => Current(duringCommit: true) && admitted();
                var result = reply.Decision == Kora.Core.Commands.SpokenApprovalReply.Operation.Deny
                    ? await authorization.CancelReplyAsync(expected, channel, Eligible, CancellationToken.None)
                    : await authorization.ApproveAsync(expected,
                        new([reply.Decision switch
                        {
                            Kora.Core.Commands.SpokenApprovalReply.Operation.Once => "once",
                            Kora.Core.Commands.SpokenApprovalReply.Operation.Session => "session",
                            Kora.Core.Commands.SpokenApprovalReply.Operation.Always => "perpetual",
                            _ => throw new InvalidOperationException("The spoken approval decision is invalid."),
                        }]),
                        channel, Eligible, CancellationToken.None);
                var eligible = Eligible();
                lock (stateGate)
                {
                    if (!eligible)
                    { CloseState("Approval reply admission withdrawn. No late result is presented or dispatched."); }
                    else
                    {
                        status = result.Reason;
                        if (result.Outcome is HostInteractionOutcome.Approved or HostInteractionOutcome.Cancelled)
                        {
                            var accepted = result.Question;
                            if (accepted is null || accepted.Key != expected.Key.Next()
                                || accepted.Proposal != expected.Proposal)
                            { throw new InvalidDataException("The approval receipt changed the exact target."); }
                            question = accepted;
                            closed = true;
                            ClearAnswer();
                            completion.TrySetResult(result);
                        }
                    }
                }
                activity.Complete(result.Outcome is HostInteractionOutcome.Approved or HostInteractionOutcome.Cancelled
                    ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                return result;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                activity.Complete(HostOperationOutcome.Failed);
                Fail(exception);
                throw;
            }
            finally
            {
                lock (stateGate) { busy = false; }
                try { Notify(); }
                finally { operation.TrySetResult(); }
            }
        }, spokenApprovalReadback,
        explainClipboardRead && explanation is null
            ? (channel, admitted) => ObservePolicyAsync(false, channel, () => Current(duringCommit: true) && admitted()) : null,
        explainClipboardRead && explanation is not null
            ? (channel, admitted) => ObservePolicyAsync(true, channel, () => Current(duringCommit: true) && admitted()) : null,
        explanation);
    }

    internal void AcceptCommittedCancellation(HostTaskObservation observation)
    {
        if (!canInteract()) { return; }
        lock (stateGate)
        {
            if (closed || observation.Task.Request != question.Key.Request
                || observation.Task.State != HostTaskState.Cancelled || observation.Question is not { } cancelled
                || cancelled.Key != question.Key.Next() || cancelled.Status != QuestionStatus.Cancelled
                || observation.Generation != question.SessionGeneration || cancelled.SessionGeneration != question.SessionGeneration)
            {
                return;
            }
            question = cancelled;
            closed = true;
            ClearAnswer();
            status = "Exact task and question cancelled atomically before dispatch.";
            completion.TrySetResult(new(HostInteractionOutcome.Cancelled, "pre-dispatch-work-cancelled", cancelled));
        }
        Notify();
    }

    internal Task ReviewAsync()
    {
        var target = Key;
        return DecideAsync(target, () => reviews.ReviewAsync(target, CancellationToken.None), reviewing: true);
    }

    internal Task RefreshTargetAsync()
    {
        var target = Key;
        return DecideAsync(target, () => reviews.ReviewAsync(target, CancellationToken.None), checking: true);
    }

    internal Task ExplainPolicyAsync()
    {
        if (!explainClipboardRead) { return Task.CompletedTask; }
        return ObservePolicyAsync(false, RequestOrigin.LocalUi, static () => true);
    }

    internal Task ReturnToApprovalAsync()
    {
        if (!HasPolicyExplanation) { return Task.CompletedTask; }
        return ObservePolicyAsync(true, RequestOrigin.LocalUi, static () => true);
    }

    private async Task<HostInteractionDecision> ObservePolicyAsync(bool returning, RequestOrigin channel, Func<bool> admitted)
    {
        var expected = Question;
        PendingOperationExplanation? previous;
        lock (stateGate) { previous = policyExplanation; }
        if (!explainClipboardRead || !admitted() || returning != (previous is not null))
        { return new(HostInteractionOutcome.Denied, "exact-policy-explanation-unavailable"); }
        HostInteractionDecision? result = null;
        await DecideAsync(expected.Key, async () =>
        {
            result = await authorization.ExplainPendingClipboardReadAsync(expected, previous,
                CancellationToken.None, channel, admitted);
            return result;
        }, explaining: !returning, returning: returning);
        return result ?? new(HostInteractionOutcome.Denied, "exact-policy-explanation-unavailable");
    }

    internal void ReportOutcome(string message, QuestionAnswer? expectedAnswer = null)
    {
        expectedAnswer ??= Answer;
        RefreshEligibility();
        lock (stateGate)
        {
            // Synchronous presentation observers may admit a newer edit while eligibility is published.
            if (cleared || !ReferenceEquals(answer, expectedAnswer)) { return; }
            status = message;
        }
        Notify();
    }

    private async Task DecideAsync(HostQuestionKey target, Func<ValueTask<HostInteractionDecision>> decide,
        bool reviewing = false, bool checking = false, bool explaining = false, bool returning = false)
    {
        StopVoiceReply();
        if (!IsEditable)
        {
            if (!CanUseSelectedQuestion()) { ReportOutcome("Open this conversation before answering or reviewing its question."); }
            else { RefreshEligibility(); }
            return;
        }
        var input = captureSelectedQuestion();
        var operation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (stateGate)
        {
            if (closed || cleared || busy || question.Key != target) { return; }
            busy = true;
            pendingOperation = operation;
        }
        Notify();
        using var activity = HostActivity.BeginRoot(target.Request, HostActivityLayer.Desktop, HostOperation.Presentation, links);
        try
        {
            var decision = await decide();
            if (decision.Outcome == HostInteractionOutcome.Answered) { ClipboardAnswer?.Submitted(); }
            if (decision.Question is { } next && (next.Key.Request != target.Request
                || next.Key.QuestionId != target.QuestionId))
            {
                throw new InvalidDataException("The host returned a foreign question; no presentation was retargeted.");
            }
            var eligible = canInteract();
            var review = reviewing && decision.Outcome == HostInteractionOutcome.Presented
                ? IsForm ? JsonSerializer.Serialize(new { Question = decision.Question, UnsubmittedDraft = Answer }, ReviewFormat)
                    : JsonSerializer.Serialize(decision.Question, ReviewFormat) : string.Empty;
            bool interrupted;
            lock (stateGate)
            {
                interrupted = !eligible || closed;
                if (interrupted)
                {
                    CloseState("Interaction closed during the commit. No late result is presented or dispatched.");
                }
                else if (!input() && decision.Outcome is HostInteractionOutcome.Denied or HostInteractionOutcome.Conflict)
                {
                    reviewedKey = null;
                    displayedReviewKey = null;
                    reviewText = string.Empty;
                    status = "The selected conversation changed. Open this conversation and review its question again.";
                }
                else
                {
                    status = decision.Reason;
                    if ((explaining || returning) && decision.Outcome == HostInteractionOutcome.Presented)
                    {
                        var observed = decision.Explanation
                            ?? throw new InvalidDataException("The policy observation is unavailable.");
                        if (observed.Question != target || observed.Proposal != question.Proposal)
                        { throw new InvalidDataException("The policy observation changed the original operation."); }
                        policyExplanation = returning ? null : observed;
                        presentationRevision++;
                        status = returning ? "Same pending approval revalidated. No approval or grant use occurred."
                            : "Policy snapshot read. Return to this same approval or explicitly cancel; nothing has run.";
                    }
                    else if ((reviewing || checking) && decision.Outcome == HostInteractionOutcome.Presented)
                    {
                        var exact = decision.Question ?? throw new InvalidDataException("The exact review has no question.");
                        if (exact.Key != target || exact.Proposal != question.Proposal)
                        {
                            throw new InvalidDataException("The review no longer matches the immutable displayed target.");
                        }
                        if (reviewing)
                        {
                            reviewText = cleared ? string.Empty : mcpReviewText.Length == 0
                                ? review : mcpReviewText + "\n\nHost record:\n" + review;
                            reviewedKey = cleared ? null : target;
                            displayedReviewKey = null;
                            status = IsForm ? "Whole unsubmitted form reviewed. Editing invalidates this review; Submit validates every required field."
                                : "Exact host record reviewed. Operation source bytes are not supplied by this contract. Review is not approval, use or execution.";
                        }
                    }
                    else if (decision.Outcome == HostInteractionOutcome.Drafted)
                    {
                        question = decision.Question!;
                        ClearAnswer();
                        answer = cleared ? EmptyAnswer() : question.Draft!;
                    }
                    else
                    {
                        policyExplanation = null;
                        closed = true;
                        if (IsForm) { ClearAnswer(); }
                        completion.TrySetResult(decision);
                    }
                }
            }
            if (interrupted)
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                return;
            }
            activity.Complete(decision.Outcome is HostInteractionOutcome.Denied or HostInteractionOutcome.Conflict or HostInteractionOutcome.Expired
                ? HostOperationOutcome.Failed : HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException
            && !input() && canInteract())
        {
            RetireSelectedQuestionPresentation();
            ReportOutcome("The selected conversation changed before the question was saved. Open this conversation and review its question again.");
            activity.Complete(HostOperationOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Fail(exception);
            activity.Complete(HostOperationOutcome.Failed);
        }
        finally
        {
            lock (stateGate) { busy = false; }
            try { Notify(); }
            finally { operation.TrySetResult(); }
        }
    }

    internal void RefreshEligibility()
    {
        var eligible = canInteract();
        var now = time.GetUtcNow();
        lock (stateGate)
        {
            if (!eligible || (!closed && HostInteractionLifetime.Remaining(question.ExpiresAt, now) == TimeSpan.Zero))
            {
                CloseState("Expired or privacy/ownership unavailable. Start a fresh host interaction; this target cannot be answered.");
            }
        }
        Notify();
    }

    internal void CompleteReviewPresentation(string exactDisplayedText)
    {
        lock (stateGate)
        {
            if (reviewedKey != question.Key || reviewText.Length == 0 || closed) { return; }
            if (!string.Equals(exactDisplayedText, reviewText, StringComparison.Ordinal))
            {
                displayedReviewKey = null;
                status = "The complete review could not be shown. Approval remains disabled; missing content is not approved. No safe approval is available from this incomplete review.";
            }
            else if (displayedReviewKey != question.Key) { displayedReviewKey = question.Key; }
            else { return; }
        }
        Notify();
    }

    internal void RetireReviewPresentation()
    {
        lock (stateGate) { displayedReviewKey = null; presentationRevision++; }
        Notify();
    }

    internal void Close(string reason)
    {
        StopVoiceReply();
        ClipboardAnswer?.Dispose();
        if (voiceReplies is not null) { voiceReplies.Changed -= OnVoiceReplyChanged; }
        lock (stateGate) { CloseState(reason); }
        Notify();
    }

    private void CloseState(string reason)
    {
        // Withdrawal must still clear private presentation after an earlier terminal receipt.
        withdrawn = true;
        closed = true;
        cleared = true;
        presentationRevision++;
        ClearAnswer();
        status = reason;
        completion.TrySetResult(new(HostInteractionOutcome.Denied, "native-presentation-closed"));
    }

    internal void Dismiss()
    {
        StopVoiceReply();
        ClipboardAnswer?.Dispose();
        voicePresenterCount = Math.Max(0, voicePresenterCount - 1);
        visibleVoicePresenter = static () => false;
        lock (stateGate)
        {
            if (!dismissible || closed)
            {
                CloseState("Native presentation closed. No answer, approval or execution is implied by window closure.");
            }
            else
            {
                cleared = true;
                presentationRevision++;
                ClearAnswer();
                status = "Presentation dismissed. Return to the current question before its original expiry, or explicitly cancel it.";
            }
        }
        Notify();
    }

    internal async Task RestorePresentationAsync()
    {
        RefreshEligibility();
        HostQuestionRecord target;
        long revision;
        var operation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (stateGate)
        {
            if (!dismissible || closed || busy || !cleared) { return; }
            target = question;
            revision = presentationRevision;
            busy = true;
            pendingOperation = operation;
        }
        using var activity = HostActivity.BeginRoot(target.Key.Request, HostActivityLayer.Desktop, HostOperation.Presentation, links);
        try
        {
            var decision = await reviews.ReviewAsync(target.Key, CancellationToken.None);
            var eligible = canInteract();
            var now = time.GetUtcNow();
            bool restored;
            lock (stateGate)
            {
                restored = false;
                if (decision.Outcome != HostInteractionOutcome.Presented || decision.Question is not { } current
                    || current.Key != target.Key || current.SessionGeneration != target.SessionGeneration
                    || current.ExpiresAt != target.ExpiresAt || current.Proposal is not null
                    || closed || !eligible || HostInteractionLifetime.Remaining(current.ExpiresAt, now) == TimeSpan.Zero)
                {
                    CloseState("Current question unavailable. Inspect retained status and start a fresh request; nothing was replayed.");
                }
                else if (revision == presentationRevision)
                {
                    question = current;
                    answer = current.Draft ?? EmptyAnswer();
                    cleared = false;
                    status = "Original current-run question restored. Only a committed draft is restored; Submit and Cancel remain explicit.";
                    restored = true;
                }
            }
            activity.Complete(restored ? HostOperationOutcome.Completed : HostOperationOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Fail(exception);
            activity.Complete(HostOperationOutcome.Failed);
        }
        finally
        {
            lock (stateGate) { busy = false; }
            try { Notify(); }
            finally { operation.TrySetResult(); }
        }
    }

    internal void Fail(Exception exception)
    {
        HostQuestionKey target;
        lock (stateGate)
        {
            target = question.Key;
            completion.TrySetException(exception);
            CloseState("The question's storage or required audit failed, so its result could not be confirmed. Inspect its retained status before a fresh request. No answer, approval or use is confirmed; uncertain work will not be repeated automatically.");
        }
        Notify();
        try { QuestionFailure(logger, target.QuestionId.Value, target.Revision.Value, exception.GetType().FullName); }
        catch (Exception evidenceFailure) when (evidenceFailure is IOException or InvalidOperationException)
        {
            lock (stateGate) { status += " Diagnostic evidence is also unavailable."; }
            Notify();
        }
    }

    private bool IsEditableAt(DateTimeOffset now) => !closed && !cleared && !busy
        && question.Status == QuestionStatus.Pending
        && HostInteractionLifetime.Remaining(question.ExpiresAt, now) != TimeSpan.Zero;

    private void ClearAnswer()
    {
        answer = EmptyAnswer();
        reviewText = string.Empty;
        mcpReviewText = string.Empty;
        policyExplanation = null;
        reviewedKey = null;
        displayedReviewKey = null;
    }

    private QuestionAnswer EmptyAnswer() => new([], question.Spec.Kind == QuestionKind.Text ? string.Empty : null);

    private void Notify()
    {
        OnPropertyChanged(nameof(Question));
        OnPropertyChanged(nameof(Answer));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(ReviewText));
        OnPropertyChanged(nameof(PolicyExplanationText));
        OnPropertyChanged(nameof(HasPolicyExplanation));
        OnPropertyChanged(nameof(HasPresentation));
        OnPropertyChanged(nameof(IsEditable));
        OnPropertyChanged(nameof(CanSubmit));
        OnPropertyChanged(nameof(CanSaveDraft));
        OnPropertyChanged(nameof(CanAnswerByVoice));
        OnPropertyChanged(nameof(CanEditFieldByVoice));
        OnPropertyChanged(nameof(IsVoiceReplyActive));
        OnPropertyChanged(nameof(VoiceReplyStatus));
    }
}
