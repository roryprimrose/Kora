using Avalonia.Threading;

using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed class WorkspaceSurfaceCommandController(
    MainViewModel main, ISessionWorkspaceAccess access, SessionsWindowController sessions) : IDisposable
{
    private bool disposed;
    private SettingsWindowController? settings;
    private CustomizationWindowController? customizations;
    private EvidenceWindowController? evidence;
    internal Task NavigationOperation { get; private set; } = Task.CompletedTask;

    internal void BindManagement(SettingsWindowController settingsController, CustomizationWindowController? customizationController = null,
        EvidenceWindowController? evidenceController = null)
    {
        settings = settingsController;
        customizations = customizationController;
        evidence = evidenceController;
    }

    internal void Bind()
    {
        main.WorkspaceSurfaceRequested += OpenTracked;
    }

    private Task OpenTracked(WorkspaceSurfaceNavigation navigation) => NavigationOperation = Open(navigation);

    private async Task Open(WorkspaceSurfaceNavigation navigation)
    {
        var revision = access.ControlRevision;
        var source = sessions.CaptureCompactNavigationEligibility();
        var conversation = navigation.Target is WorkspaceSurfaceTarget.RecentDiagnostics or WorkspaceSurfaceTarget.SessionLogs
            or WorkspaceSurfaceTarget.SessionAudit
            || navigation.Target == WorkspaceSurfaceTarget.LogsHistory && navigation.Origin == RequestOrigin.ActivatedVoice
            ? sessions.CaptureEvidenceConversation() : null;
        var observationSource = navigation.Target switch
        {
            WorkspaceSurfaceTarget.ObservedResult => sessions.CaptureObservedResultEligibility(),
            WorkspaceSurfaceTarget.AnswerContext => sessions.CaptureAnswerContextEligibility(),
            _ => static () => true,
        };
        bool Admitted() => !disposed && navigation.IsAdmitted() && main.CanRevealPrivatePresentation
            && access.CanInspect && revision == access.ControlRevision;
        bool SourceAdmitted() => observationSource()
            && (navigation.Target != WorkspaceSurfaceTarget.CompactConversation || source());
        var selection = navigation.Target == WorkspaceSurfaceTarget.SelectSession
            ? sessions.CaptureSessionSelection(navigation.SessionPosition, Admitted) : null;
        var pendingRequest = navigation.Target == WorkspaceSurfaceTarget.NextPendingRequest
            ? sessions.CapturePendingRequestNavigation(navigation.Origin, Admitted) : null;
        if (!Admitted() || !SourceAdmitted())
        {
            navigation.Outcome = disposed ? WorkspaceSurfaceNavigationOutcome.Unavailable : WorkspaceSurfaceNavigationOutcome.Cancelled;
            main.ReportHostInteractionFailure(navigation.Target == WorkspaceSurfaceTarget.AnswerContext
                ? $"Choose a conversation in Sessions and read a page with an answer from {AssistantNameDisplay.Current.Name}, then ask to show answer context."
                : $"{AssistantNameDisplay.Current.Name} can't open that right now because something changed. Try again.");
            return;
        }
        var continuation = HostActivity.CaptureContinuation(HostActivityLayer.Desktop, HostOperation.Presentation);
        await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            using var activity = continuation();
            if (!Admitted() || !SourceAdmitted() || navigation.CancellationToken.IsCancellationRequested)
            {
                navigation.Outcome = WorkspaceSurfaceNavigationOutcome.Cancelled;
                main.ReportHostInteractionFailure("Opening that was cancelled because something changed. Try again.");
                activity.Complete(HostOperationOutcome.Cancelled);
                return;
            }
            switch (navigation.Target)
            {
                case WorkspaceSurfaceTarget.AllWork:
                    sessions.OpenWork(Admitted);
                    navigation.Outcome = Admitted() ? WorkspaceSurfaceNavigationOutcome.Completed : WorkspaceSurfaceNavigationOutcome.Cancelled;
                    activity.Complete(navigation.Outcome == WorkspaceSurfaceNavigationOutcome.Completed
                        ? HostOperationOutcome.Completed : HostOperationOutcome.Cancelled);
                    return;
                case WorkspaceSurfaceTarget.WaitingQuestions:
                    await sessions.ShowInteractionAsync(true, Admitted);
                    main.ReportHostInteractionFailure("Waiting requests appear beside your conversation in Sessions. Choose Open next conversation, or ask to open next request. This does not check every saved session.");
                    navigation.Outcome = WorkspaceSurfaceNavigationOutcome.Unavailable;
                    activity.Complete(HostOperationOutcome.Failed);
                    return;
                case WorkspaceSurfaceTarget.NextPendingRequest:
                    var opened = await pendingRequest!();
                    navigation.Outcome = opened ? WorkspaceSurfaceNavigationOutcome.Completed : WorkspaceSurfaceNavigationOutcome.Unavailable;
                    activity.Complete(opened ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                    return;
                case WorkspaceSurfaceTarget.CompactConversation: sessions.OpenCompact(Admitted); break;
                case WorkspaceSurfaceTarget.Sessions: await sessions.ShowInteractionAsync(true, Admitted); break;
                case WorkspaceSurfaceTarget.ConversationHistory:
                    await sessions.ReadSelectedConversationAsync(navigation.Origin, Admitted);
                    break;
                case WorkspaceSurfaceTarget.ActivityHistory:
                case WorkspaceSurfaceTarget.AuditHistory:
                case WorkspaceSurfaceTarget.TodaysDeniedActions:
                case WorkspaceSurfaceTarget.RecentDiagnostics:
                case WorkspaceSurfaceTarget.LogsHistory:
                case WorkspaceSurfaceTarget.SessionLogs:
                case WorkspaceSurfaceTarget.SessionAudit:
                    if ((navigation.Target is WorkspaceSurfaceTarget.RecentDiagnostics or WorkspaceSurfaceTarget.SessionLogs
                        or WorkspaceSurfaceTarget.SessionAudit
                        || navigation.Target == WorkspaceSurfaceTarget.LogsHistory && navigation.Origin == RequestOrigin.ActivatedVoice)
                        && conversation?.IsCurrent() != true)
                    {
                        navigation.Outcome = WorkspaceSurfaceNavigationOutcome.Unavailable;
                        main.ReportHostInteractionFailure("This request needs a selected conversation. Choose one in Sessions, then ask again. For logs across conversations, open Logs in the workbench.");
                        activity.Complete(HostOperationOutcome.Failed);
                        return;
                    }
                    bool Current() => Admitted() && !navigation.CancellationToken.IsCancellationRequested
                        && (conversation?.IsCurrent() ?? true);
                    Task<bool> Show() => (evidence ?? throw new InvalidOperationException("Activity history navigation is not composed."))
                        .ShowActivityAsync(navigation.Target, navigation.Origin, Current, conversation);
                    bool completed;
                    try
                    {
                        completed = conversation is not null && navigation.Origin == RequestOrigin.ActivatedVoice
                            && navigation.Target != WorkspaceSurfaceTarget.SessionAudit
                            ? await main.ShowSessionLogsByVoiceAsync(conversation.Target, Current, Show, navigation.CancellationToken)
                            : await Show();
                    }
                    catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException
                        or IOException or UnauthorizedAccessException)
                    {
                        main.LogSettingsFeedbackFailure(exception);
                        main.ReportHostInteractionFailure("Activity history couldn't finish that request. Open Activity history and choose Search to inspect records on screen.");
                        completed = false;
                    }
                    navigation.Outcome = completed ? WorkspaceSurfaceNavigationOutcome.Completed : WorkspaceSurfaceNavigationOutcome.Unavailable;
                    activity.Complete(completed ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                    return;
                case WorkspaceSurfaceTarget.PresenceSettings:
                    (settings ?? throw new InvalidOperationException("Presence settings navigation is not composed.")).ShowPresence(Admitted);
                    break;
                case WorkspaceSurfaceTarget.McpServers:
                case WorkspaceSurfaceTarget.WorkIqMcp:
                    var metadataCompleted = await (customizations ?? throw new InvalidOperationException("Registered MCP navigation is not composed."))
                        .ShowRegisteredMcpAsync(navigation.Target == WorkspaceSurfaceTarget.WorkIqMcp, Admitted);
                    navigation.Outcome = metadataCompleted ? WorkspaceSurfaceNavigationOutcome.Completed : WorkspaceSurfaceNavigationOutcome.Unavailable;
                    activity.Complete(metadataCompleted ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                    return;
                case WorkspaceSurfaceTarget.SelectSession: await selection!(); break;
                case WorkspaceSurfaceTarget.OpenNamedConversation:
                    await sessions.OpenNamedConversationAsync(navigation.ConversationName
                        ?? throw new InvalidOperationException("An exact readable conversation name is required."),
                        navigation.Origin, Admitted, navigation.VoiceChoice);
                    break;
                case WorkspaceSurfaceTarget.NamedConversationChoice:
                    await sessions.ChooseNamedConversationAsync(navigation.ChoiceNumber, navigation.Origin, Admitted);
                    break;
                case WorkspaceSurfaceTarget.Details:
                case WorkspaceSurfaceTarget.HideDetails:
                    await sessions.ShowDetailsAsync(navigation.Target, Admitted);
                    break;
                case WorkspaceSurfaceTarget.AnswerContext:
                    var contextOpened = await sessions.ShowLatestAnswerContextAsync(navigation.Origin, Admitted);
                    navigation.Outcome = contextOpened ? WorkspaceSurfaceNavigationOutcome.Completed : WorkspaceSurfaceNavigationOutcome.Unavailable;
                    activity.Complete(contextOpened ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                    return;
                case WorkspaceSurfaceTarget.ObservedResult:
                    await sessions.OpenObservedResultAsync(navigation.ObservationName
                        ?? throw new InvalidOperationException("An exact presented observation name is required."),
                        () => Admitted() && SourceAdmitted());
                    break;
                case WorkspaceSurfaceTarget.ReviewContents:
                    if (!ReviewContentsPresentation.TryShowLatest())
                    {
                        navigation.Outcome = WorkspaceSurfaceNavigationOutcome.Unavailable;
                        main.ReportHostInteractionFailure("There's nothing to show yet. Open a skill, agent, package, instruction or prompt review first.");
                        activity.Complete(HostOperationOutcome.Failed);
                        return;
                    }
                    break;
                default: throw new InvalidOperationException("The native navigation target is unavailable.");
            }
            activity.Complete(HostOperationOutcome.Completed);
        });
    }

    public void Dispose()
    {
        disposed = true;
        main.WorkspaceSurfaceRequested -= OpenTracked;
    }
}
