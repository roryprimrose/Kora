using Kora.Application.Diagnostics;
using Kora.Application.Presentation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public event Func<DiagnosticNavigationRequest, Task<bool>>? DiagnosticsRequested;

    private async Task ExecuteDiagnosticsFeedbackAsync(ResponseAction action, Func<bool> sourceCurrent,
        Action? navigating, CancellationToken token)
    {
        var input = CaptureManualCallInput(RequestOrigin.LocalUi, CallPolicyRevision);
        var source = CaptureSettingsFeedbackSource();
        var revision = Interlocked.Read(ref workspaceSurfaceInputRevision);
        var handler = DiagnosticsRequested;
        var initiallyAdmitted = sourceCurrent() && CanUseSettingsFeedback;
        bool Current() => initiallyAdmitted && sourceCurrent() && source()
            && CanUseSettingsFeedback && input.Eligible() && input.Revision == CallPolicyRevision
            && revision == Interlocked.Read(ref workspaceSurfaceInputRevision)
            && ReferenceEquals(handler, DiagnosticsRequested) && !token.IsCancellationRequested
            && (action.DiagnosticIssue?.IsCurrent ?? true);
        if (!action.IsDiagnosticNavigation || handler is null || !Current())
        {
            Transcript = "Diagnostics did not open because this message or app access changed. Use a current diagnostic link in the unlocked app.";
            return;
        }
        var continuation = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Presentation);
        try
        {
            await uiDispatcher.InvokeAsync(async () =>
            {
                using var activity = continuation();
                if (!Current()) { activity.Complete(HostOperationOutcome.Cancelled); return; }
                navigating?.Invoke();
                var opened = await handler(new(action.DiagnosticIssue, Current, action.OfferDiagnosticRecovery, token));
                activity.Complete(opened ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            });
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Opening current diagnostic records");
            if (Current())
            {
                ReportHostInteractionFailure("Diagnostics",
                    "Diagnostics could not finish opening. No related records were confirmed. You can keep typing.");
            }
        }
    }

    private Task ViewWakeWordDiagnosticsAsync()
    {
        var issue = wakeWordDiagnosticIssue;
        var native = speechInputNativeLifetime;
        var setup = speechComponentNativeLifetime;
        if (issue?.IsCurrent != true || !native() || !setup()) { return Task.CompletedTask; }
        var dispatched = false;
        bool Current() => ReferenceEquals(issue, wakeWordDiagnosticIssue) && issue.IsCurrent
            && (dispatched || ReferenceEquals(native, speechInputNativeLifetime) && native()
                && ReferenceEquals(setup, speechComponentNativeLifetime) && setup());
        return RunNativeSettingsFeedbackOperationAsync(() =>
            ExecuteDiagnosticsFeedbackAsync(ResponseAction.Diagnostics(issue, offerRecovery: true),
                Current, () => dispatched = true, CancellationToken.None));
    }
}
