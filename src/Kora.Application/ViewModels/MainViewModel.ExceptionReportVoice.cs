using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly HashSet<IExceptionReportVoiceTarget> exceptionReportVoiceTargets = [];
    private IExceptionReportVoiceTarget? exceptionReportVoiceTarget;
    private Func<bool> exceptionReportVoiceAdmission = static () => false;
    private long exceptionReportVoiceBinding;
    private bool exceptionReportVoicePending;

    public void BindExceptionReportVoice(IExceptionReportVoiceTarget target)
    {
        CancelExceptionReportVoiceReview();
        exceptionReportVoiceTargets.Add(target);
        exceptionReportVoiceBinding++;
    }

    public void UnbindExceptionReportVoice(IExceptionReportVoiceTarget target)
    {
        CancelExceptionReportVoiceReview();
        exceptionReportVoiceTargets.Remove(target);
        exceptionReportVoiceBinding++;
    }

    private void CancelExceptionReportVoiceReview()
    {
        exceptionReportVoiceTarget?.CancelVoiceReview();
        exceptionReportVoiceTarget = null;
        exceptionReportVoiceAdmission = static () => false;
    }

    private async Task ExecuteExceptionReportVoiceCommandAsync(
        ExceptionReportVoiceCommand command, string input, SecurityAuditInitiator initiator)
    {
        const string refused = "Exception report voice command refused. Use one current open problem report outside protected calls. Nothing was posted.";
        var admission = ObserveQuestionVoiceAdmission();
        var name = assistantNameConfiguration.Get().Revision;
        var binding = exceptionReportVoiceBinding;
        var owner = auditImpactOwnerRevision();
        bool Eligible() => admission is not null && ObserveQuestionVoiceAdmission() == admission
            && !disposed && CanRevealPrivatePresentation && IsCallMutationHostEligible
            && !IsProtectedCall && HasVoiceConsent && name == assistantNameConfiguration.Get().Revision
            && binding == exceptionReportVoiceBinding && owner == auditImpactOwnerRevision();
        if (exceptionReportVoicePending) { Transcript = refused; return; }
        if (command.Action is null || initiator != SecurityAuditInitiator.VoiceCommand
            || OriginalOrigin(initiator) != RequestOrigin.ActivatedVoice
            || !isAssistantNameAvailable || !HasCurrentNameActivation(input) || !Eligible())
        {
            CancelExceptionReportVoiceReview();
            Transcript = refused;
            return;
        }
        exceptionReportVoicePending = true;
        bool? reply = null;
        try
        {
            if (command.Action == ExceptionReportVoiceCommand.Operation.Cancel)
            {
                CancelExceptionReportVoiceReview();
                Transcript = "Exception report review cancelled. Nothing was posted.";
                return;
            }
            if (command.Action == ExceptionReportVoiceCommand.Operation.Confirm)
            {
                var target = exceptionReportVoiceTarget;
                var current = exceptionReportVoiceAdmission;
                if (target is null || !current()) { CancelExceptionReportVoiceReview(); Transcript = refused; return; }
                await target.ConfirmVoiceReviewAsync();
                Transcript = target.Status;
                CancelExceptionReportVoiceReview();
                return;
            }
            CancelExceptionReportVoiceReview();
            var targets = exceptionReportVoiceTargets.Where(target => target.IsCurrent).ToArray();
            if (targets.Length != 1) { Transcript = refused; return; }
            var selected = targets[0];
            exceptionReportVoiceTarget = selected;
            exceptionReportVoiceAdmission = () => Eligible() && selected.IsCurrent;
            var readback = selected.PrepareVoiceReview(command, exceptionReportVoiceAdmission);
            Transcript = readback;
            reply = await SpeakExactQuestionAsync(readback, exceptionReportVoiceAdmission,
                new("exception report confirm", "exception report cancel"), CancellationToken.None);
            if (!exceptionReportVoiceAdmission()) { CancelExceptionReportVoiceReview(); Transcript = refused; return; }
            selected.CompleteVoiceReadback();
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            CancelExceptionReportVoiceReview();
            ApplicationLog.Error(logger, exception, "Reviewing or confirming the exception report operation");
            Transcript = $"Exception report operation unconfirmed. Nothing was posted by {AssistantName}; inspect the browser before retrying.";
        }
        finally { exceptionReportVoicePending = false; }
        if (reply is { } confirmed)
        {
            await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, () => ExecuteExceptionReportVoiceCommandAsync(
                new(confirmed ? ExceptionReportVoiceCommand.Operation.Confirm : ExceptionReportVoiceCommand.Operation.Cancel),
                AssistantName + ", exception report " + (confirmed ? "confirm" : "cancel"), SecurityAuditInitiator.VoiceCommand));
        }
    }
}
