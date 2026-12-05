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
        var (origin, eligible) = CaptureSessionReviewInput(initiator, activationPrefixed);
        if (command.Error is not null)
        {
            ShowInformation("Session disposition review not accepted.", command.Error);
            return;
        }
        var presenter = dispositionReviewPresenter;
        if (!eligible())
        {
            ShowInformation("Session disposition review denied.", "Use original typed input or the current activated assistant name with unchanged private host admission. Nothing was removed.");
            return;
        }
        if (presenter is null)
        {
            ShowInformation("Session disposition review unavailable.", "The private native Sessions review is not bound. No alternate window, session or confirmation is used.");
            return;
        }
        try
        {
            var displayed = false;
            await uiDispatcher.InvokeAsync(async () =>
            {
                if (!eligible()) { throw new OperationCanceledException("Disposition review admission changed."); }
                displayed = command.Confirm
                    ? await ExecuteSessionReviewDecisionAsync(presenter.CaptureDispositionConfirmation(command), origin, eligible)
                    : await presenter.ReviewDispositionAsync(command, origin, eligible, CancellationToken.None);
            });
            if (!eligible()) { return; }
            if (command.Confirm)
            {
                ShowInformation(displayed ? "Session disposition confirmed." : "Session disposition unconfirmed.",
                    "Inspect the exact Sessions result. No automatic retry, physical erasure of independent copies or rollback is inferred.");
            }
            else
            {
                ShowInformation(displayed ? "Session disposition preview opened." : "Session disposition preview not opened.",
                    SessionDispositionReviewCommand.Boundary + " If unavailable, cancelled or stale, inspect the exact ID and revisions and request a fresh review.");
                if (displayed && origin == RequestOrigin.ActivatedVoice && AreConversationalRepliesEnabled)
                {
                    var decision = presenter.CaptureDispositionConfirmation(command with { Confirm = true });
                    if (decision is null || !decision.IsCurrent()) { return; }
                    var target = (command.StopRunningWork ? "session stop-and-delete " : "session disposition ")
                        + command.SessionId.ToString("D") + " "
                        + command.Generation.ToString(System.Globalization.CultureInfo.InvariantCulture) + " "
                        + command.MetadataRevision.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    var reply = await SpeakExactQuestionAsync(decision.Readback,
                        () => eligible() && decision.IsCurrent(),
                        new("confirm " + target, "cancel " + target), CancellationToken.None);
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
            ShowFailure("Session disposition review unavailable.", "Removal is unconfirmed. Restore private native ownership, inspect exact receipts and revisions, and request a fresh review; do not retry automatically.");
        }
    }

    private (RequestOrigin Origin, Func<bool> Eligible) CaptureSessionReviewInput(
        SecurityAuditInitiator initiator, bool activationPrefixed)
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
        bool Eligible() => !disposed && epoch == Interlocked.Read(ref dispositionReviewEpoch)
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
        return await decision.Execute(origin, eligible, CancellationToken.None);
    }
}
