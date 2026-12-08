using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Hosting;

using SessionReviewDecision = Kora.Application.Hosting.ISessionDispositionReviewPresenter.SessionReviewDecision;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private ISessionDispositionReviewPresenter? dispositionReviewPresenter;
    private long dispositionReviewEpoch;

    public void BindSessionDispositionReview(ISessionDispositionReviewPresenter? presenter)
    {
        Interlocked.Increment(ref dispositionReviewEpoch);
        dispositionReviewPresenter = presenter;
    }

    internal async Task ExecuteSessionDispositionReviewAsync(SessionDispositionReviewCommand command,
        SecurityAuditInitiator initiator, bool activationPrefixed)
    {
        if (disposed) { return; }
        var operation = command.ApplyRetention ? "Retention apply-now" : "Session disposition";
        var (origin, eligible) = CaptureSessionReviewInput(initiator, activationPrefixed, out var retainedAdmission);
        if (command.Error is not null)
        {
            ShowInformation(operation + " review not accepted.", command.Error);
            return;
        }
        var presenter = dispositionReviewPresenter;
        if (!eligible())
        {
            ShowInformation(operation + " review denied.", "Use original typed input or the current activated assistant name with unchanged private host admission. Nothing was removed.");
            return;
        }
        if (presenter is null)
        {
            ShowInformation(operation + " review unavailable.", "The private native Sessions review is not bound. No alternate window, session or confirmation is used.");
            return;
        }
        try
        {
            var displayed = false;
            var useSelectedTarget = command.UseSelectedTarget;
            var inputCurrent = eligible;
            await uiDispatcher.InvokeAsync(async () =>
            {
                if (!eligible()) { throw new OperationCanceledException("Disposition review admission changed."); }
                if (useSelectedTarget)
                {
                    var selection = CaptureSessionSelectedTarget(retainedAdmission);
                    var inputAdmission = eligible;
                    eligible = () => inputAdmission() && selection.IsCurrent();
                    retainedAdmission = selection.IsCurrent;
                    var target = selection.Target;
                    command = command with
                    {
                        SessionId = target.Authority.SessionId.Value,
                        Generation = target.Authority.Generation.Value,
                        MetadataRevision = target.Metadata?.Revision.Value ?? 0,
                        UseSelectedTarget = false,
                    };
                    if (origin == RequestOrigin.ActivatedVoice)
                    {
                        await SpeakExactQuestionAsync(selection.Readback, eligible, CancellationToken.None);
                    }
                    if (!eligible()) { throw new OperationCanceledException("The selected conversation changed during readback."); }
                }
                displayed = command.Confirm
                    ? await ExecuteSessionReviewDecisionAsync(command.ApplyRetention
                        ? presenter.CaptureRetentionApplyConfirmation(command)
                        : presenter.CaptureDispositionConfirmation(command), origin, eligible)
                    : command.ApplyRetention
                        ? await presenter.ReviewRetentionApplyAsync(command, origin, retainedAdmission, CancellationToken.None)
                        : await presenter.ReviewDispositionAsync(command, origin,
                            command.StopRunningWork ? retainedAdmission : eligible, CancellationToken.None);
            });
            if (!eligible() && !(command.Confirm && displayed && inputCurrent())) { return; }
            if (command.Confirm)
            {
                ShowInformation(operation + (displayed ? " confirmed." : " unconfirmed."),
                    "Inspect the exact Sessions result. No automatic retry, physical erasure of independent copies or rollback is inferred.");
            }
            else
            {
                ShowInformation(operation + (displayed ? " preview opened." : " preview not opened."),
                    SessionDispositionReviewCommand.Boundary + " If unavailable, cancelled or stale, inspect the exact ID and revisions and request a fresh review.");
                if (displayed && origin == RequestOrigin.ActivatedVoice && AreConversationalRepliesEnabled)
                {
                    var decision = command.ApplyRetention
                        ? presenter.CaptureRetentionApplyConfirmation(command with { Confirm = true })
                        : presenter.CaptureDispositionConfirmation(command with { Confirm = true });
                    if (decision is null || !decision.IsCurrent()) { return; }
                    var target = (command.ApplyRetention ? "session retention-apply "
                        : command.StopRunningWork ? "session stop-and-delete " : "session disposition ")
                        + (useSelectedTarget ? "selected" : command.SessionId.ToString("D") + " "
                        + command.Generation.ToString(System.Globalization.CultureInfo.InvariantCulture) + " "
                        + command.MetadataRevision.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    var reply = await SpeakExactQuestionAsync(decision.Readback,
                        () => eligible() && decision.IsCurrent(),
                        new("confirm " + target, "cancel " + target), CancellationToken.None);
                    if (eligible() && decision.IsCurrent()) { decision.ReadbackCompleted?.Invoke(); }
                    if (reply == true && eligible() && decision.IsCurrent())
                    {
                        await Kora.Application.Hosting.HostRequestRunner.RunAsync(origin, async () =>
                        {
                            await ExecuteSessionReviewDecisionAsync(decision, origin, eligible, readbackCompleted: true);
                        });
                    }
                }
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.SessionDispositionReviewFailed(logger, exception.GetType().Name);
            if (!eligible()) { return; }
            ShowFailure(operation + " review unavailable.", command.ApplyRetention
                ? $"{AssistantName} couldn't confirm apply-now. Refresh the conversation's retention metadata and check the Sessions result before requesting a fresh review."
                : "Removal is unconfirmed. Restore private native ownership, inspect exact receipts and revisions, and request a fresh review; do not retry automatically.",
                actions: command.ApplyRetention
                    ? [new(ResponseActionKind.OpenSettings, "Open conversation retention", "settings.sessions.retention")]
                    : null);
        }
    }

    private (RequestOrigin Origin, Func<bool> Eligible) CaptureSessionReviewInput(
        SecurityAuditInitiator initiator, bool activationPrefixed) =>
        CaptureSessionReviewInput(initiator, activationPrefixed, out _);

    private (RequestOrigin Origin, Func<bool> Eligible) CaptureSessionReviewInput(
        SecurityAuditInitiator initiator, bool activationPrefixed, out Func<bool> retainedAdmission)
    {
        var epoch = Interlocked.Increment(ref dispositionReviewEpoch);
        var origin = initiator switch
        {
            SecurityAuditInitiator.VoiceCommand => RequestOrigin.ActivatedVoice,
            SecurityAuditInitiator.LocalUser or SecurityAuditInitiator.TypedCommand => RequestOrigin.LocalUi,
            _ => RequestOrigin.HostSystem,
        };
        var presenter = dispositionReviewPresenter;
        var callRevision = CallPolicyRevision;
        var recoveryRevision = Volatile.Read(ref voiceRecoveryRevision);
        var originalName = AssistantName;
        bool RetainedAdmission() => !disposed
            && ReferenceEquals(presenter, dispositionReviewPresenter) && IsHostInputEligible && CanRevealPrivatePresentation
            && !IsResponseInteractionPending && !IsProtectedCall
            && composerDictation?.IsActive != true && promptInputVoice?.IsActive != true
            && questionVoiceReplies?.IsActive != true && activeCustomizationVoice is null
            && CallPolicyRevision == callRevision
            && (origin == RequestOrigin.LocalUi || origin == RequestOrigin.ActivatedVoice
                && activationPrefixed && IsVoiceEnabled && HasVoiceConsent && CallObservation.AllowActivation
                && voiceOwnershipEligible()
                && recoveryRevision == Volatile.Read(ref voiceRecoveryRevision)
                && string.Equals(originalName, AssistantName, StringComparison.Ordinal));
        bool Eligible() => epoch == Interlocked.Read(ref dispositionReviewEpoch) && RetainedAdmission();
        retainedAdmission = RetainedAdmission;
        return (origin, Eligible);
    }

    private async Task<bool> ExecuteSessionReviewDecisionAsync(SessionReviewDecision? decision,
        RequestOrigin origin, Func<bool> eligible, bool readbackCompleted = false)
    {
        if (decision is null || !eligible() || !decision.IsCurrent())
        { throw new InvalidOperationException("No matching current Sessions review is open."); }
        if (origin == RequestOrigin.ActivatedVoice && !readbackCompleted)
        {
            await SpeakExactQuestionAsync(decision.Readback, () => eligible() && decision.IsCurrent(), CancellationToken.None);
        }
        if (!eligible() || !decision.IsCurrent())
        { throw new OperationCanceledException("Exact Sessions choice changed during readback."); }
        if (origin == RequestOrigin.ActivatedVoice && !readbackCompleted) { decision.ReadbackCompleted?.Invoke(); }
        return await decision.Execute(origin, eligible, CancellationToken.None);
    }
}
