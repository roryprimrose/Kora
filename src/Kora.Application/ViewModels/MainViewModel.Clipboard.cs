using Kora.Tools.Clipboard;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Application.Context;
using Kora.Application.Diagnostics;
using Kora.Core.Auditing;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly ClipboardSnapshotBroker clipboardPreview;
    private readonly ClipboardRead clipboardRead;
    private readonly ClipboardReuse clipboardReuse;
    private readonly ClipboardRevoke clipboardRevoke;
    private readonly ClipboardExplain clipboardExplain;
    private readonly Kora.Application.Context.ClipboardExplanationWorkflow? clipboardExplanation;
    private Func<bool> clipboardOwnershipEligible = static () => false;
    private long clipboardOwnershipBindingRevision;
    public ClipboardSnapshot? ClipboardPreview => clipboardPreview.Current;
    public string? ClipboardExplanation => clipboardExplanation?.CurrentExplanation;
    public event EventHandler? ClipboardPreviewChanged;
    public sealed record ClipboardQuestionVoiceTarget(
        ClipboardSnapshot Source, Func<bool> IsCurrent, Action<ClipboardQuestionReview> Present,
        Func<ClipboardQuestionReview?> CaptureReview,
        Func<ClipboardQuestionReview, CancellationToken, Task<ClipboardExplanationResult>> Answer,
        Func<Task> Cancel);

    private Func<ClipboardQuestionVoiceTarget?>? clipboardQuestionVoiceTarget;
    private long clipboardQuestionVoiceBinding;
    private ClipboardQuestionReview? clipboardVoiceReview;
    private Func<bool>? clipboardVoiceEligible;
    private bool clipboardVoiceReadback;
    private bool clipboardVoiceConfirming;
    private bool clipboardVoicePending;

    public void BindClipboardQuestionVoiceTarget(Func<ClipboardQuestionVoiceTarget?>? capture)
    {
        clipboardQuestionVoiceTarget = capture;
        Interlocked.Increment(ref clipboardQuestionVoiceBinding);
        RetireClipboardVoiceReview();
    }

    private void RetireClipboardVoiceReview()
    {
        clipboardVoiceReview?.Retire();
        ReleaseClipboardVoiceReview();
    }

    private void ReleaseClipboardVoiceReview()
    {
        clipboardVoiceReview = null;
        clipboardVoiceEligible = null;
        clipboardVoiceReadback = false;
    }
    public void BindClipboardOwnershipGate(Func<bool> gate)
    {
        clipboardOwnershipEligible = gate;
        Interlocked.Increment(ref clipboardOwnershipBindingRevision);
    }

    public ClipboardQuestionReview ReviewClipboardQuestion(Guid snapshotId, string question)
    {
        RequireClipboardQuestionInput();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        var call = CallPolicyRevision;
        var input = CaptureManualCallInput(RequestOrigin.LocalUi, call);
        var privacy = privacyObservation.Current.TopologyRevision;
        var binding = Interlocked.Read(ref clipboardOwnershipBindingRevision);
        bool Current() => IsClipboardEligible(RequestOrigin.LocalUi, call) && input.Eligible()
            && CanRevealPrivatePresentation && privacyObservation.Current.TopologyRevision == privacy
            && Interlocked.Read(ref workspaceSurfaceInputRevision) == input.InputRevision
            && assistantNameConfiguration.Get().Revision == input.AssistantNameRevision
            && Interlocked.Read(ref clipboardOwnershipBindingRevision) == binding;
        var review = (clipboardExplanation ?? throw new InvalidOperationException("Clipboard explanation is unavailable."))
            .ReviewQuestion(snapshotId, question, Current);
        root.Complete(HostOperationOutcome.Completed);
        return review;
    }

    public async Task<ClipboardExplanationResult> AnswerClipboardQuestionAsync(ClipboardQuestionReview review, CancellationToken token)
    {
        if (review.Request.Origin == RequestOrigin.ActivatedVoice)
        {
            if (!clipboardVoiceConfirming || !clipboardVoiceReadback || !ReferenceEquals(review, clipboardVoiceReview)
                || clipboardVoiceEligible?.Invoke() != true || !review.IsCurrent()
                || HostActivity.RequireCurrent() is not { Request.Origin: RequestOrigin.ActivatedVoice,
                    Request.InvocationId: null, Outcome: HostOperationOutcome.Unknown })
            { throw new InvalidOperationException("The exact clipboard question requires a completed spoken review and separate current voice confirmation."); }
        }
        else { RequireClipboardQuestionInput(); }
        using var root = HostActivity.BeginRoot(review.Request, HostActivityLayer.Application, HostOperation.Request);
        var workflow = clipboardExplanation ?? throw new InvalidOperationException("Clipboard explanation is unavailable.");
        try
        {
            var result = await workflow.AnswerAsync(review, token);
            ShowClipboardExplanationOutcome(result);
            root.Complete(result.Outcome == ClipboardExplanationOutcome.Succeeded ? HostOperationOutcome.Completed
                : result.Outcome == ClipboardExplanationOutcome.Cancelled ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            return result;
        }
        finally { await workflow.WaitForQuiescenceAsync(); }
    }

    private async Task ExecuteClipboardQuestionVoiceAsync(ClipboardQuestionVoiceCommand command, string input, SecurityAuditInitiator initiator)
    {
        const string refused = "Clipboard question refused. Use the open exact snapshot preview; enter a question, review it, then separately confirm. No source was recaptured or sent.";
        var eligible = CaptureExactVoiceControlEligibility(input, initiator);
        var binding = Interlocked.Read(ref clipboardQuestionVoiceBinding);
        if (clipboardVoicePending || command.Action is null || !eligible())
        { RetireClipboardVoiceReview(); Transcript = refused; return; }
        clipboardVoicePending = true;
        bool? reply = null;
        try
        {
            var target = clipboardQuestionVoiceTarget?.Invoke();
            if (target is null || !target.IsCurrent() || !ReferenceEquals(clipboardPreview.Current, target.Source))
            { RetireClipboardVoiceReview(); Transcript = refused; return; }
            if (command.Action == ClipboardQuestionVoiceCommand.Operation.Cancel)
            {
                RetireClipboardVoiceReview();
                await target.Cancel();
                Transcript = "Clipboard question cancelled; owned work joined. No recapture or retry.";
                return;
            }
            if (command.Action == ClipboardQuestionVoiceCommand.Operation.Question)
            {
                RetireClipboardVoiceReview();
                var ownership = Interlocked.Read(ref clipboardOwnershipBindingRevision);
                var call = CallPolicyRevision;
                bool Current() => eligible() && binding == Interlocked.Read(ref clipboardQuestionVoiceBinding)
                    && ownership == Interlocked.Read(ref clipboardOwnershipBindingRevision)
                    && IsClipboardEligible(RequestOrigin.ActivatedVoice, call)
                    && target.IsCurrent() && ReferenceEquals(clipboardPreview.Current, target.Source);
                var original = HostActivity.RequireCurrent();
                using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                    HostActivityLayer.Application, HostOperation.Request,
                    [new System.Diagnostics.ActivityLink(original.Activity!.Context)]);
                var review = (clipboardExplanation ?? throw new InvalidOperationException("Clipboard explanation is unavailable."))
                    .ReviewVoiceQuestion(target.Source.SnapshotId, command.Question!, Current);
                target.Present(review);
                if (!Current() || !ReferenceEquals(target.CaptureReview(), review) || !review.IsCurrent())
                { review.Retire(); Transcript = refused; return; }
                clipboardVoiceReview = review;
                clipboardVoiceEligible = Current;
                root.Complete(HostOperationOutcome.Completed);
                Transcript = "Exact question is in the native full snapshot review. Its text is not spoken or logged. Say clipboard question review, then separately clipboard question confirm.";
                return;
            }
            var exact = clipboardVoiceReview;
            var reviewed = clipboardVoiceEligible;
            if (exact is null || reviewed is null || !reviewed() || !exact.IsCurrent()
                || !ReferenceEquals(target.CaptureReview(), exact))
            { RetireClipboardVoiceReview(); Transcript = refused; return; }
            if (command.Action == ClipboardQuestionVoiceCommand.Operation.Review)
            {
                clipboardVoiceReadback = false;
                var readback = "Exact clipboard snapshot " + exact.Source.SnapshotId.ToString("D")
                    + ", source " + exact.Source.SourceId.ToString("D") + ", captured " + exact.Source.CapturedAt.ToString("O")
                    + ". Review the full unchanged question and source in the native preview. Neither is spoken."
                    + " Destination LocalOnly; no tools, history, saved or spoken answer. One use only; the original fifteen-minute capture lifetime is unchanged."
                    + " Clipboard explain-local permission remains separate. Say clipboard question confirm or clipboard question cancel.";
                reply = await SpeakExactQuestionAsync(readback, () => eligible() && reviewed() && exact.IsCurrent(),
                    new("clipboard question confirm", "clipboard question cancel"), CancellationToken.None);
                if (!eligible() || !reviewed() || !exact.IsCurrent())
                { RetireClipboardVoiceReview(); Transcript = refused; return; }
                clipboardVoiceReadback = true;
                Transcript = "Clipboard question review readback completed. Separately confirm this exact native question/source once.";
            }
            else
            {
                if (!clipboardVoiceReadback) { Transcript = refused; return; }
                clipboardVoiceConfirming = true;
                try
                {
                    var result = await target.Answer(exact, CancellationToken.None);
                    ShowClipboardExplanationOutcome(result);
                }
                finally { clipboardVoiceConfirming = false; ReleaseClipboardVoiceReview(); }
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            RetireClipboardVoiceReview();
            ApplicationLog.Error(logger, exception, "Controlling the exact clipboard question by voice");
            Transcript = refused;
        }
        finally { clipboardVoicePending = false; }
        if (reply is { } confirm)
        {
            await Kora.Application.Hosting.HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice,
                () => ExecuteClipboardQuestionVoiceAsync(
                    new(confirm ? ClipboardQuestionVoiceCommand.Operation.Confirm : ClipboardQuestionVoiceCommand.Operation.Cancel),
                    AssistantName + ", clipboard question " + (confirm ? "confirm" : "cancel"), SecurityAuditInitiator.VoiceCommand));
        }
    }

    private static void RequireClipboardQuestionInput()
    {
        if (HostActivity.HasScope && (HostActivity.Current is not { Outcome: HostOperationOutcome.Unknown } input
            || input.Request.Origin != RequestOrigin.LocalUi || input.Request.InvocationId is not null))
        { throw new InvalidOperationException("Only original local user input can review or confirm a clipboard question."); }
    }

    private bool IsClipboardEligible(RequestOrigin origin, long callRevision) =>
        !disposed && IsHostInputEligible && clipboardOwnershipEligible()
        && callRevision == CallPolicyRevision && ClipboardCommand.IsDeliberateOrigin(origin)
        && (origin != RequestOrigin.ActivatedVoice || CallObservation.AllowActivation);

    private void OnClipboardPreviewChanged(object? sender, EventArgs args) =>
        uiDispatcher.Post(() =>
        {
            OnPropertyChanged(nameof(IsCancelTaskVisible));
            ClipboardPreviewChanged?.Invoke(this, EventArgs.Empty);
        });

    public Task PreviewClipboardAsync() => RunClipboardUiAsync("preview clipboard");

    public Task ReuseClipboardAsync(Guid snapshotId) => RunClipboardUiAsync("reuse clipboard snapshot " + snapshotId.ToString("D"));
    public Task RevokeClipboardAsync() => RunClipboardUiAsync("revoke clipboard snapshot");

    public Task ExplainClipboardAsync(Guid snapshotId) => Kora.Application.Hosting.HostRequestRunner.RunAsync(
        HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi, async () =>
        {
            var origin = HostActivity.RequireCurrent().Request.Origin;
            var revision = CallPolicyRevision;
            var result = await clipboardExplain.ExecuteAsync(snapshotId,
                () => IsClipboardEligible(origin, revision), CancellationToken.None);
            ShowClipboardExplanationOutcome(result);
        });

    private Task RunClipboardUiAsync(string command) => Kora.Application.Hosting.HostRequestRunner.RunAsync(
        HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi,
        () => RouteTranscriptAsync(command, 1, Kora.Core.Auditing.SecurityAuditInitiator.LocalUser,
            Interlocked.Read(ref manualCallSpeechRevision)));

    public void ClearClipboardPreview()
    {
        RetireClipboardVoiceReview();
        clipboardExplanation?.Clear();
        clipboardPreview.Clear();
    }

    private async Task ExecuteClipboardCommandAsync(ClipboardCommand command)
    {
        var origin = HostActivity.RequireCurrent().Request.Origin;
        var revision = CallPolicyRevision;
        bool Eligible() => IsClipboardEligible(origin, revision);
        ClipboardOutcome outcome;
        switch (command.Operation)
        {
            case ClipboardOperation.Explain:
                ShowClipboardExplanationOutcome(await clipboardExplain.ExecuteAsync(null, Eligible, CancellationToken.None));
                return;
            case ClipboardOperation.Capture:
                if (!disposed && IsHostInputEligible)
                {
                    ShowInformation("Local clipboard capture requested.",
                        "A clipboard read permission grant is required before reading one bounded plain-text source. "
                        + "Cancel question denies the read; native resource release must finish before handoff/exit.");
                }
                outcome = await clipboardRead.ExecuteAsync(Eligible, CancellationToken.None);
                break;
            case ClipboardOperation.Reuse:
                outcome = clipboardReuse.Execute(command.SnapshotId, Eligible);
                break;
            case ClipboardOperation.Revoke:
                outcome = clipboardRevoke.Execute(Eligible);
                break;
            default:
                ShowInformation("Clipboard snapshot ID required.",
                    "Use reuse clipboard snapshot followed by the exact host snapshot ID shown in the native preview.");
                return;
        }
        // Source and answer are native-only; generic response/transcript/speech never receive either body.
        if (!disposed && IsHostInputEligible)
        {
            ShowInformation("Local clipboard preview: " + outcome,
                DescribeClipboardOutcome(outcome) + " Explicit plain-text snapshot only (256 KiB UTF-8 maximum); no truncation, clipboard write or history. "
                + "Reuse requires the same snapshot ID; clear/revoke discards it. Clipboard changes never replace an existing snapshot. "
                + "Explanation requires explicit native review, a clipboard tool permission grant and a qualified local runtime; capture is not explanation success. "
                + "Preview is not egress approval. Text may contain secrets; no safety/redaction claim is made.");
        }

    }

    private void ShowClipboardExplanationOutcome(ClipboardExplanationResult result)
    {
        if (disposed || !IsHostInputEligible) { return; }
        ShowInformation("Local clipboard explanation: " + result.Outcome,
            result.Outcome switch
            {
                ClipboardExplanationOutcome.ReviewRequired =>
                    "Review this exact snapshot in the native preview, then confirm one use with Review and explain locally. "
                    + "This does not approve egress. A qualified local runtime is required; there is no hosted or bootstrap fallback. "
                    + "A clipboard tool permission grant is required (deny, Once, This session or Always). "
                    + "You are responsible for sensitive clipboard text; no clipboard-specific content analysis is performed.",
                ClipboardExplanationOutcome.Succeeded =>
                    "The admitted local response is available only in the exact native snapshot preview. It is not saved or spoken.",
                ClipboardExplanationOutcome.EnvelopeRejected =>
                    "The complete local context envelope was refused. Select a smaller source yourself; nothing was truncated or sent.",
                ClipboardExplanationOutcome.Expired =>
                    "This snapshot's explanation review expired. Revoke it and request a fresh snapshot explicitly; nothing was recaptured.",
                ClipboardExplanationOutcome.Stale =>
                    "The exact reviewed snapshot is no longer current. Nothing was recaptured or sent.",
                ClipboardExplanationOutcome.Cancelled =>
                    "Explanation was cancelled or source/host eligibility changed. No late answer is presented; provider release must finish.",
                ClipboardExplanationOutcome.Busy =>
                    "Local inference is still running or releasing resources. No retry or fallback is queued.",
                ClipboardExplanationOutcome.Denied =>
                    "Original user input, ownership, privacy or call policy does not admit this local explanation.",
                ClipboardExplanationOutcome.SourceUsePolicyUnavailable =>
                    "Clipboard tool permission admission is unavailable. No model context was constructed or sent.",
                ClipboardExplanationOutcome.SourceUseDenied =>
                    "Clipboard tool permission was denied, revoked or no longer applicable. No model context was constructed or sent.",
                _ => "Explanation is unavailable. No qualified local response was produced; no hosted or bootstrap fallback was used. "
                    + (result.CaptureOutcome is { } capture ? DescribeClipboardOutcome(capture) : "Model admission reason: " + result.ModelReason),
            });
    }
    internal static string DescribeClipboardOutcome(ClipboardOutcome outcome) => outcome switch
    {
        ClipboardOutcome.Captured => "A fresh immutable snapshot is available in the native preview.",
        ClipboardOutcome.Reused => "The same identified snapshot was selected again; the clipboard was not reread.",
        ClipboardOutcome.Revoked => "The local preview and selected snapshot were cleared; the Windows clipboard was not changed.",
        ClipboardOutcome.Empty => "Unicode plain text is empty. Copy text yourself, then make a new explicit request.",
        ClipboardOutcome.UnsupportedFormat => "Unicode plain text is unavailable. HTML, images, files and URL fetching are unsupported.",
        ClipboardOutcome.Oversize => "The text exceeds 256 KiB UTF-8. Select a smaller source yourself and request a new snapshot; nothing was truncated.",
        ClipboardOutcome.InvalidText => "Clipboard text is malformed or has invalid Unicode. Replace the source yourself before requesting again.",
        ClipboardOutcome.Busy => "A read or another application's clipboard operation is busy. Wait, then make a new explicit request; no retry is queued.",
        ClipboardOutcome.AccessDenied => "Windows denied clipboard access. Resolve the access issue, then make a new explicit request.",
        ClipboardOutcome.Changed => "The source version changed during capture. Make a new explicit request; no mixed-version snapshot was admitted.",
        ClipboardOutcome.Unavailable => "The clipboard source or native read/release could not be verified. Resolve the failure; unverified native release requires restart and blocks clean handoff.",
        ClipboardOutcome.Denied => "A clipboard read grant or current host ownership, privacy, call policy or original input origin does not permit capture/reuse.",
        ClipboardOutcome.Stale => "That snapshot ID is no longer selected or was revoked. Request a fresh preview; no automatic recapture occurred.",
        ClipboardOutcome.Cancelled => "Capture was cancelled or its generation/eligibility changed. No late result was presented.",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
    };
}