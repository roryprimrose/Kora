using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Platform;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private Func<Task<bool>>? conversationShutdown;
    private Func<bool>? conversationShutdownCurrent;
    private Func<Func<bool>>? retiredConversationShutdown;
    private Action? conversationShutdownReleased;
    private HostRequest? quarantinedExitRequest;
    private string? applicationExitStatus;
    private Func<ApplicationLifecycleOperation, RequestOrigin, Func<bool>, Task<ApplicationLifecycleShutdown?>>? submittedWorkShutdown;
    private bool voluntaryShutdownRunning;
    private ApplicationLifecycleShutdown? handoffSubmittedWork;

    public bool CanReviewApplicationExit => IsPrivacyPresentationHeld && !disposed && !auditEvidenceUnavailable
        && !lifecycleAdmissionClosed && !hostExitRequested
        && sessionController.IsCurrentSessionUnlocked()
        && privacyObservation.Current.SessionState == WindowsSessionState.Unlocked && callOwnershipEligible()
        && HostActivity.Current?.Request is { Origin: RequestOrigin.LocalUi, InvocationId: null } request
        && ReferenceEquals(request, quarantinedExitRequest);

    private void SetApplicationExitStatus(string? status)
    {
        applicationExitStatus = status;
        OnPropertyChanged(nameof(TrayInputStatus));
    }

    public void BindSubmittedWorkShutdown(
        Func<ApplicationLifecycleOperation, RequestOrigin, Func<bool>, Task<ApplicationLifecycleShutdown?>>? prepare) =>
        submittedWorkShutdown = prepare;

    private async Task<ApplicationLifecycleShutdown?> PrepareSubmittedWorkShutdown(ApplicationLifecycleOperation operation, Func<bool> current)
    {
        var prepare = submittedWorkShutdown;
        if (prepare is null) { return new(current, () => Task.CompletedTask, () => { }); }
        var origin = HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi;
        try
        {
            var attempt = await prepare(operation, origin, () => ReferenceEquals(submittedWorkShutdown, prepare) && current());
            if (attempt is null)
            { ShowInformation($"{AssistantName} didn't close.", "You chose to keep your requests running, so nothing was closed."); }
            return attempt;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ReportApplicationShutdownFailure(exception);
            return null;
        }
    }

    private async Task<bool> JoinSubmittedWorkShutdown(ApplicationLifecycleShutdown attempt)
    {
        try
        {
            await attempt.StopAndJoinAsync();
            if (!attempt.IsCurrent) { throw new InvalidOperationException("Original source authority changed during resource joins."); }
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ReportApplicationShutdownFailure(exception);
            return false;
        }
    }

    private void ReportApplicationShutdownFailure(Exception exception)
    {
        ApplicationLog.Error(logger, exception, "Joining reviewed submitted work before voluntary shutdown");
        ShowFailure($"{AssistantName} didn't close.",
            "It couldn't confirm that all requests have stopped, so the app stayed open. Check request outcomes in Sessions before closing again.");
    }

    public void BindConversationShutdown(Func<Task<bool>>? shutdown, Func<bool>? current = null,
        Func<Func<bool>>? retired = null, Action? released = null)
    {
        conversationShutdown = shutdown;
        conversationShutdownCurrent = current;
        retiredConversationShutdown = retired;
        conversationShutdownReleased = released;
    }

    // Lets the conversation owner resume work it held for shutdown once the application keeps running.
    private void EndVoluntaryShutdown()
    {
        voluntaryShutdownRunning = false;
        if (!hostExitRequested && !lifecycleAdmissionClosed) { conversationShutdownReleased?.Invoke(); }
    }

    private async Task<Func<bool>?> PrepareConversationShutdown()
    {
        try
        {
            await JoinNativeSettingsFeedbackOperationsAsync();
            await JoinKnowledgeSourcesAsync();
            if (!await claudeShutdown())
            {
                ShowFailure($"{AssistantName} didn't close.", "Claude hasn't finished its sign-in or request. Wait for its outcome before closing the app again.");
                return null;
            }
            var shutdown = conversationShutdown;
            if (shutdown is null) { return static () => true; }
            var validation = conversationShutdownCurrent;
            var retired = retiredConversationShutdown;
            var heldExit = CanReviewApplicationExit;
            var presentation = Interlocked.Read(ref privatePresentationRevision);
            var call = CallPolicyRevision;
            var privacy = privacyObservation.Current.TopologyRevision;
            var binding = Interlocked.Read(ref settingsOwnershipBindingRevision);
            var owner = settingsOwnershipRevision();
            bool Current() => !disposed && !auditEvidenceUnavailable && callOwnershipEligible()
                && (!IsPrivacyPresentationHeld || heldExit && presentation == Interlocked.Read(ref privatePresentationRevision))
                && sessionController.IsCurrentSessionUnlocked()
                && privacyObservation.Current.SessionState == WindowsSessionState.Unlocked
                && CallPolicyRevision == call && privacyObservation.Current.TopologyRevision == privacy
                && Interlocked.Read(ref settingsOwnershipBindingRevision) == binding && settingsOwnershipRevision() == owner
                && ReferenceEquals(conversationShutdown, shutdown) && ReferenceEquals(conversationShutdownCurrent, validation)
                && (heldExit ? ReferenceEquals(retiredConversationShutdown, retired) : validation?.Invoke() ?? true);
            if (heldExit)
            {
                if (retired is null)
                {
                    ShowInformation($"{AssistantName} didn't close.",
                        "It couldn't check unsent messages while your conversations are hidden. Show your conversations before closing again.");
                    return null;
                }
                var empty = retired();
                bool RetiredCurrent() => Current() && empty();
                return RequireConversationShutdownCurrent(RetiredCurrent) ? RetiredCurrent : null;
            }
            if (!IsCallMutationHostEligible || !await shutdown())
            {
                ShowInformation($"{AssistantName} didn't close.", "It stayed open so a message you haven't sent isn't lost.");
                return null;
            }
            return RequireConversationShutdownCurrent(Current) ? Current : null;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ApplicationLog.Error(logger, exception, "Reviewing unsent input before voluntary shutdown");
            ShowFailure($"{AssistantName} didn't close.", "It couldn't check your conversations for unsent messages. Check the conversations in Sessions before closing again.");
            return null;
        }
    }

    private bool RequireConversationShutdownCurrent(Func<bool> current)
    {
        try
        {
            if (current()) { return true; }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ApplicationLog.Error(logger, exception, "Revalidating unsent input before voluntary shutdown");
        }
        ShowFailure($"{AssistantName} didn't close.", "A conversation changed while the app was closing. Check it in Sessions before closing again.");
        return false;
    }

    private async Task CloseVoluntaryOperationsAsync()
    {
        await JoinNativeSettingsFeedbackOperationsAsync();
        await CloseResponseReadProposal();
        await ClosePromptPreparation();
        await CloseAgentRun();
        await CloseNamedSkillUse();
        await CloseSharedSkillUse();
        await CloseInstructionUse();
    }

    private async Task JoinVoluntaryPreparationAsync()
    {
        if (completionNotices is not null) { await completionNotices.RetireAndJoinAsync(); }
        speechPreparation?.Request(null);
        if (speechPreparation is not null) { await speechPreparation.WaitForQuiescenceAsync(); }
#pragma warning disable VSTHRD003 // Joins existing owned persistence and output preparation, never starting replacement work.
        await AppearanceUpdate;
        await PreferenceUpdate;
        await preferencePersistence;
        await ApprovalPreparation;
        await AuditPersistence;
        await consentPersistence;
        await outputCatalog.WaitForQuiescenceAsync();
#pragma warning restore VSTHRD003
    }

    private async Task JoinVolatileContextAsync()
    {
        await clipboardPreview.WaitForQuiescenceAsync();
        if (clipboardExplanation is not null) { await clipboardExplanation.WaitForQuiescenceAsync(); }
        if (filePreview is not null) { await filePreview.WaitForQuiescenceAsync(); }
        if (sessionFiles is not null) { await sessionFiles.WaitForQuiescence(); }
    }
}