using Avalonia.Controls;
using static Kora.Application.Presentation.IPickerOpenerTarget;
using Avalonia.Threading;

using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Application.ViewModels;
using Kora.Core.Storage;
using Kora.Core.Presentation;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Diagnostics;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class SessionsWindowController(
    MainViewModel main, SessionWorkspaceService service, DurableEvidenceQuery evidence,
    ISessionWorkspaceAccess access, ILogger<SessionsViewModel> logger, LocalEventBroker? localEvents = null,
    DetailWindowController? details = null, Kora.Application.Memory.MemoryManagementService? memories = null,
    SessionAttachmentWindowController? attachments = null,
    Kora.Application.Configuration.SessionProviderProfileConfigurationService? providers = null,
    SessionConversationService? conversation = null, ScopedInstructionUseBroker? instructionUse = null,
    SessionInstructionScopeCommandService? scopeCommands = null, SessionInstructionScopeBroker? scopeBroker = null,
    Kora.Application.Dependencies.VerifiedLocalHandoffOperation? localHandoff = null,
    SessionRetentionApplyService? retentionApply = null,
    ExactAnswerExportWindowController? answerExports = null,
    Kora.Application.Configuration.DetailPresentationConfigurationService? detailPresentation = null,
    Kora.Application.Presentation.DetailsOfferService? detailsOffers = null,
    RemainingWorkManagement? workManagement = null,
    Kora.KnowledgeSources.SessionKnowledgeSourceController? knowledgeSources = null,
    SessionScreenshotReader? screenshots = null) : IDisposable, ISessionDispositionReviewPresenter,
    ISessionQueueCancellationReviewPresenter, IAsyncDisposable
{
    private SessionsWindow? window;
    private SessionsManagementView? managementView;
    private Avalonia.Controls.Window? managementOwner;
    internal SessionsManagementView? ManagementView => managementView;
    private Avalonia.Controls.Window? ReviewOwner => interaction ?? (Avalonia.Controls.Window?)window;
    private CompactSessionWindow? compact;
    private ResponseWindow? interaction;
    private bool interactionListInitialized;
    private SessionsViewModel? model;
    private SessionsPresentationOwner? presentation;
    internal SessionRoutingPresentationLease? RetainRoutingPresentation() => presentation?.RetainRoutingPresentation();
    private bool disposed;
    private long evidenceSelectionEpoch;
    private Task retiredStopAll = Task.CompletedTask;

    internal MainViewModel.EvidenceConversationCapture? CaptureEvidenceConversation()
    {
        var state = model;
        var selected = state?.SelectedSessionRecord;
        var selection = state?.CaptureNavigationEligibility();
        var epoch = Interlocked.Read(ref evidenceSelectionEpoch);
        bool Current() => !disposed && state is not null && selected is not null
            && access.CanInspect && main.CanRevealPrivatePresentation
            && ReferenceEquals(model, state) && state.SelectedSessionRecord == selected && selection!()
            && epoch == Interlocked.Read(ref evidenceSelectionEpoch);
        return Current() ? new(selected!, Current) : null;
    }
    private long dispositionOwnerEpoch;
    private int dispositionOwnerOpen;
    private int compactAnswerReadOpen;
    private SessionInstructionScopeController? instructionScopes;
    internal Func<SessionsViewModel, SessionsPresentationOwner, ResponseWindow>? CreateInteraction { get; set; }
    internal Task InteractionOperation { get; private set; } = Task.CompletedTask;
    internal Action<Kora.Application.Mcp.McpCapabilityInventory>? McpCapabilityObserved { get; set; }
    internal Kora.Application.Mcp.ConversationMcpSourceSelection? CaptureConversationMcpSource(HostId<SessionIdentity> session) =>
        disposed ? null : model?.CaptureConversationMcpSource(session);

    internal async Task ShowInteractionAsync(bool expanded, Func<bool> admitted)
    {
        if (disposed || !access.CanInspect || !main.CanRevealPrivatePresentation || !admitted())
        {
            main.ReportPrivateWindowUnavailable("Sessions", true);
            return;
        }
        if (CreateInteraction is null)
        {
            if (expanded) { Open(); }
            else { OpenCompact(admitted); }
            return;
        }
        EnsurePresentation();
        var state = model!;
        var owner = presentation!;
        var control = access.ControlRevision;
        var surface = DetailOwner() as ResponseWindow
            ?? throw new InvalidOperationException("The conversation workbench is unavailable.");
        bool Live() => !disposed && admitted() && access.CanInspect && access.ControlRevision == control
            && main.CanRevealPrivatePresentation && ReferenceEquals(model, state)
            && ReferenceEquals(presentation, owner) && ReferenceEquals(interaction, surface);
        if (expanded && !interactionListInitialized && state.CanRead)
        {
            interactionListInitialized = true;
        }
        surface.ShowSessions(expanded);
        // Join the automatic chat selection the shown workbench started, so later commands act on its result.
#pragma warning disable VSTHRD003 // Joins only the selection this show started on its owned workbench.
        await surface.SessionView.AutomaticSelection;
#pragma warning restore VSTHRD003
        if (!Live())
        {
            owner.Revoke();
            main.ReportPrivateWindowUnavailable("Sessions", true);
            return;
        }
        if (expanded && !state.HasSessionListPage && state.CanRead)
        {
            interactionListInitialized = true;
            await state.RefreshAsync();
            if (!Live()) { owner.Revoke(); }
        }
    }

    internal void ShowStartupWorkspace(bool expanded, Func<bool> admitted)
    {
        if (disposed || !access.CanInspect || !main.CanRevealPrivatePresentation || !admitted())
        { throw new InvalidOperationException("The startup workspace is held by current private desktop ownership."); }
        if (presentation is not null)
        { throw new InvalidOperationException("An existing workspace/source presentation cannot be replaced by startup intent."); }
        EnsurePresentation();
        var owner = presentation!;
        if (DetailOwner() is not ResponseWindow surface)
        { throw new InvalidOperationException("The existing Main workspace is not composed."); }
        if (!admitted() || !access.CanInspect || !main.CanRevealPrivatePresentation)
        {
            owner.Revoke();
            throw new InvalidOperationException("Startup workspace admission changed before native publication.");
        }
        surface.ShowStartupSessions(expanded);
        if (!admitted() || !access.CanInspect || !surface.IsVisible)
        {
            owner.Revoke();
            throw new InvalidOperationException("Startup workspace admission changed during native publication.");
        }
    }

    internal Func<Task> CaptureSessionSelection(int? position, Func<bool> admitted)
    {
        var source = model;
        var surface = interaction;
        var rows = source?.Sessions.ToArray() ?? [];
        var index = position == WorkspaceSurfaceCommand.LastSessionPosition ? rows.Length - 1 : position.GetValueOrDefault() - 1;
        if (source is null || !source.CanRead || surface?.IsSessionListPresented != true || position is null
            || index < 0 || index >= rows.Length)
        {
            return () =>
            {
                main.ReportHostInteractionFailure($"{AssistantNameDisplay.Current.Name} couldn't find that session in the list. Show your sessions first, then choose one by its number.");
                return Task.CompletedTask;
            };
        }
        var row = rows[index];
        var rowLive = source.CapturePresentedRow(row);
        var surfaceLive = surface.CaptureSessionListPresentation();
        bool Live() => !disposed && admitted() && ReferenceEquals(model, source)
            && ReferenceEquals(interaction, surface) && surfaceLive() && rowLive();
        return async () =>
        {
            if (!Live() || !source.CanRead)
            {
                main.ReportHostInteractionFailure($"The session list changed before {AssistantNameDisplay.Current.Name} could open your choice. Show your sessions and choose again.");
                return;
            }
            await source.SelectAsync(row, Live);
            if (Live() && source.SelectedSessionRecord == row)
            { source.ReportNavigationStatus(string.Empty); }
        };
    }

    internal async Task ShowDetailsAsync(WorkspaceSurfaceTarget target, Func<bool> admitted)
    {
        var state = model;
        var selected = state?.SelectedSessionRecord;
        var live = state?.CaptureNavigationEligibility();
        bool Current() => !disposed && admitted() && state is not null && ReferenceEquals(model, state)
            && live!() && state.SelectedSessionRecord == selected;
        if (!Current() || selected is null)
        {
            main.ReportHostInteractionFailure("Choose a session and open its conversation or activity first, then ask for details.");
            return;
        }

        var request = HostActivity.Current?.Request;
        if (target is WorkspaceSurfaceTarget.SessionLogs or WorkspaceSurfaceTarget.SessionAudit
            && (request is null || !EvidenceReadAdmission.IsAllowed(request, target == WorkspaceSurfaceTarget.SessionAudit
                ? EvidenceSource.AuthorityAudit : EvidenceSource.Log)))
        {
            main.ReportHostInteractionFailure($"{AssistantNameDisplay.Current.Name} can only open session logs or audit when you ask in the {AssistantNameDisplay.Current.Name} window or by voice.");
            return;
        }
        if (target == WorkspaceSurfaceTarget.SessionLogs && request!.Origin == RequestOrigin.ActivatedVoice)
        {
            try
            {
                if (!await main.ShowSessionLogsByVoiceAsync(selected, Current, async () =>
                {
                    await ShowInteractionAsync(true, Current);
                    return Current() && interaction is not null
                        && await state!.ReadEvidenceDetailsAsync(EvidenceSource.Log, request.Origin, Current);
                }, CancellationToken.None))
                { main.ReportHostInteractionFailure($"{AssistantNameDisplay.Current.Name} didn't open the session logs because the selected session changed. Select it and try again."); }
            }
            catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException
                or IOException or UnauthorizedAccessException)
            { main.ReportHostInteractionFailure($"{AssistantNameDisplay.Current.Name} couldn't open the session logs. Try again."); }
            return;
        }
        await ShowInteractionAsync(true, Current);
        if (!Current() || interaction is null) { return; }
        if (target == WorkspaceSurfaceTarget.HideDetails) { interaction.SessionView.HideDetailsAndRestoreFocus(); }
        else if (target is WorkspaceSurfaceTarget.SessionLogs or WorkspaceSurfaceTarget.SessionAudit)
        {
            await state!.ReadEvidenceDetailsAsync(target == WorkspaceSurfaceTarget.SessionLogs
                ? Kora.Core.Diagnostics.EvidenceSource.Log : Kora.Core.Diagnostics.EvidenceSource.AuthorityAudit,
                request!.Origin, Current);
        }
        else if (state!.CanShowDetails) { await interaction.SessionView.ShowAvailableDetailsAsync(state, acceptOffer: true); }
        else { main.ReportHostInteractionFailure(state.DetailsAvailability); }
    }

    internal async Task ReadSelectedConversationAsync(RequestOrigin origin, Func<bool> admitted)
    {
        var source = model;
        var target = source?.SelectedSessionRecord;
        var sourceAdmission = source?.CaptureNavigationEligibility();
        bool Current() => !disposed && admitted() && source is not null && target is not null
            && ReferenceEquals(model, source) && sourceAdmission!() && source.SelectedSessionRecord == target;
        if (!Current())
        {
            main.ReportHostInteractionFailure("Choose a session first to see its conversation.");
            return;
        }
        await ShowInteractionAsync(true, Current);
        if (!Current() || interaction is null) { return; }
        await source!.ReadConversationAsync(origin: origin, admitted: Current);
    }

    internal async Task OpenObservedResultAsync(string name, Func<bool> admitted)
    {
        var state = model;
        var selected = state?.SelectedSessionRecord;
        var live = state?.CaptureNavigationEligibility();
        var foreground = CaptureObservedResultEligibility();
        bool Current() => !disposed && admitted() && state is not null && ReferenceEquals(model, state)
            && selected is not null && state.SelectedSessionRecord == selected && live!()
            && foreground();
        if (!Current() || interaction?.IsVisible != true)
        {
            main.ReportHostInteractionFailure("Open the conversation and bring its window to the front, then try again.");
            return;
        }
        if (!await state!.OpenNamedObservationAsync(name, Current) && Current())
        { await interaction.SessionView.ShowAvailableDetailsAsync(state, choose: true); }
    }

    internal Func<bool> CaptureObservedResultEligibility()
    {
        var state = model;
        var selected = state?.SelectedSessionRecord;
        var source = state?.CaptureNavigationEligibility();
        var foreground = presentation?.CaptureForegroundSourceEligibility();
        var owner = interaction;
        var pane = owner?.SessionView;
        var paneRevision = pane?.ConversationPresentationRevision;
        bool Current() => !disposed && state is not null && selected is not null && owner is not null
            && ReferenceEquals(model, state) && ReferenceEquals(interaction, owner)
            && state.SelectedSessionRecord == selected && source!()
            && foreground?.Invoke() == true && pane!.ConversationPresentationRevision == paneRevision;
        var initiallyPresented = Current() && owner!.IsVisible && owner.IsActive && owner.IsSessionListPresented
            && pane!.IsConversationPresented && presentation?.HasUniqueForegroundWindow == true;
        return () => initiallyPresented && Current();
    }

    internal Func<bool> CaptureCompactNavigationEligibility()
    {
        var originalModel = model;
        var originalPresentation = presentation;
        var source = model?.CaptureNavigationEligibility() ?? (static () => true);
        return () => !disposed && ReferenceEquals(model, originalModel)
            && ReferenceEquals(presentation, originalPresentation) && source();
    }
    internal Func<Task>? JoinPickerOpenersAsync { get; set; }
    internal Func<bool>? PickerOpenersQuiescent { get; set; }
    internal Action? RetirePickerOpeners { get; set; }

    internal PickerOpenerTarget? CapturePicker(Kora.Core.Context.PickerOpenerCommand.Operation operation)
    {
        var state = model;
        var selected = state?.SelectedSessionRecord;
        var source = state?.CaptureNavigationEligibility();
        var control = access.ControlRevision;
        bool Current() => !disposed && main.CanRevealPrivatePresentation && access.CanInspect && access.CanControl
            && access.ControlRevision == control && state is not null && selected is not null
            && ReferenceEquals(model, state) && state.SelectedSessionRecord == selected && source!();
        if (!Current()) { return null; }
        if (operation == Kora.Core.Context.PickerOpenerCommand.Operation.AttachFile)
        {
            bool AttachCurrent() => Current() && state!.CanAttachFile && selected!.Authority.IsActive;
            return AttachCurrent() ? new("Open the file picker to attach one file to "
                + (selected!.Metadata?.Name.Value ?? "the unnamed selected Active conversation")
                + ". Choose the file using native controls, then review metadata and separate durable-copy consent. No path will be spoken.",
                AttachCurrent, async (admitted, presented, selectionAdmitted, token) =>
                {
                    if (!AttachCurrent() || !admitted()) { throw new InvalidOperationException("The exact attachment target is stale."); }
                    OpenReview();
                    await attachments!.OpenPickerAsync(selected!, () => AttachCurrent() && admitted(), presented, selectionAdmitted, token);
                }) : null;
        }
        var pane = interaction?.SessionView;
        var answer = pane?.CaptureDisplayedAnswer();
        var owner = interaction;
        bool AnswerCurrent() => Current() && answer is { } captured && captured.IsCurrent()
            && ReferenceEquals(pane, interaction?.SessionView) && state!.CanExportExactAnswer
            && answerExports is not null && owner is not null;
        return AnswerCurrent() ? new("Open the save dialog for the exact retained ASSISTANT answer displayed in Details for "
            + (selected!.Metadata?.Name.Value ?? "the unnamed selected conversation")
            + ". Choose a new file using native controls, then review its separate export disclosure. The answer and destination will not be spoken.",
            AnswerCurrent, async (admitted, presented, selectionAdmitted, token) =>
            {
                if (!AnswerCurrent() || !admitted()) { throw new InvalidOperationException("The exact displayed answer is stale."); }
                owner!.Activate();
                var selecting = answerExports!.SelectAsync(owner, token);
                presented();
                var path = await selecting;
                token.ThrowIfCancellationRequested();
                if (path is null) { return; }
                if (!await selectionAdmitted()) { throw new InvalidOperationException("The answer picker opener did not complete."); }
                if (!AnswerCurrent() || !admitted()) { throw new InvalidOperationException("The exact displayed answer changed during selection."); }
                bool Live() => Current() && admitted();
                using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), selected!.Authority.SessionId,
                    new(Guid.NewGuid()), RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
                Task<AdmittedDetailContent> Resolve(CancellationToken cancellation) =>
                    state!.ResolvePickerAnswerAsync(answer!.Value.RequestId, answer.Value.Reference, Live, cancellation);
                var completed = false;
                try
                {
                    var content = await Resolve(token);
                    var result = await answerExports.ShowAsync(owner, content, Live, Resolve, token, path);
                    if (Live()) { state!.ReportNavigationStatus(result); }
                    completed = true;
                }
                finally { activity.Complete(completed ? HostOperationOutcome.Completed : HostOperationOutcome.Failed); }
            }) : null;
    }
    internal Action? OpenNewRequest { get; set; }
    internal Action? OpenRetainedAttachments { get; set; }
    internal Action<HostId<SessionIdentity>, Func<bool>>? OpenPermissionGrants { get; set; }
    internal Action? SynchronizePermissionGrants { get; set; }
    internal QuestionWindowController? ConversationQuestions { get; set; }
    internal async Task<bool> PrepareShutdown()
    {
        if (JoinPickerOpenersAsync is { } join) { await join(); }
        if (model is { } state) { await state.HoldPassiveObservationAsync(); }
        await JoinMetadataAsync();
        RetireNamedConversation();
#pragma warning disable VSTHRD003 // Join the exact owned passive navigation, not merely the choice window.
        if (!NamedConversationOperation.IsCompleted)
        {
            try { await NamedConversationOperation; }
            catch (OperationCanceledException) { }
        }
#pragma warning restore VSTHRD003
        if (instructionScopes is { } scopes) { await scopes.QuiesceAsync(); }
        return presentation is { } current ? await current.PrepareShutdown() : true;
    }
    internal void ReleaseShutdown() => model?.ReleasePassiveObservation();
    internal Func<bool> CaptureShutdownEligibility(bool exitWithoutDisclosure = false)
    {
        var state = model;
        var owner = presentation;
        var workspaceView = window;
        var compactView = compact;
        var interactionView = interaction;
        var revision = access.ControlRevision;
        var admitted = !disposed && (access.CanInspect && access.CanControl
            || exitWithoutDisclosure && access.CanReviewApplicationExit);
        var buffer = state?.CaptureUnsentShutdownEligibility(exitWithoutDisclosure) ?? (static () => true);
        return () => admitted && !disposed && access.ControlRevision == revision
            && PickerOpenersQuiescent?.Invoke() != false
            && ReferenceEquals(model, state) && ReferenceEquals(presentation, owner)
            && ReferenceEquals(window, workspaceView) && ReferenceEquals(compact, compactView)
            && ReferenceEquals(interaction, interactionView) && buffer();
    }
    internal Func<SessionWorkspaceEntry, Kora.Core.Conversation.ConversationMessage, Avalonia.Controls.Window?,
        Func<bool>, CancellationToken, Task<string>>? ReviewOriginalMessageReuse
    { get; set; }

    internal void Bind()
    {
        main.BindEvidenceVoiceSelection(CaptureEvidenceConversation);
        main.RequestAuditVoiceRequested += OnRequestAuditVoiceAsync;
        main.BindAssistantReplyVoiceSelection(CaptureEvidenceConversation);
        main.AssistantReplyVoiceRequested += OnAssistantReplyVoiceAsync;
        main.MemoryContextVoiceRequested += OnMemoryContextVoiceAsync;
        main.BindMixedContextVoiceSelection(CaptureMixedContextConversation);
        main.MixedContextVoiceRequested += OnMixedContextVoiceAsync;
        BindMetadataAnswer();
        if (scopeCommands is not null && scopeBroker is not null)
        {
            instructionScopes = new(main.CaptureSessionInstructionScopeEligibility, () => main.CanRevealPrivatePresentation,
                main.ReportHostInteractionFailure, scopeCommands, scopeBroker,
                () => model, () => ReviewOwner ?? compact);
            main.BindSessionInstructionScopes(instructionScopes.ExecuteAsync, instructionScopes.RevokeAll);
        }
        main.SessionsRequested += OnOpen;
        main.BindSelectedAnswerRead(eligible => !disposed
            && (Volatile.Read(ref dispositionOwnerOpen) != 0 || Volatile.Read(ref compactAnswerReadOpen) != 0)
            ? model?.CaptureSelectedAnswerRead(() => eligible() && !disposed
                && (Volatile.Read(ref dispositionOwnerOpen) != 0 || Volatile.Read(ref compactAnswerReadOpen) != 0)) : null);
        main.BindSessionDispositionReview(this);
        main.BindNoticeVoiceCommands(operation =>
        {
            var active = model;
            bool Current() => !disposed && ReferenceEquals(model, active)
                && main.CanRevealPrivatePresentation && Volatile.Read(ref dispositionOwnerOpen) != 0;
            return Current() ? active?.CaptureNoticeVoiceCommand(operation, Current,
                () =>
                {
                    if (!Current()) { return false; }
                    if (interaction is { } primary) { return primary.SessionView.FocusNoticeResult(); }
                    var button = window?.FindControl<Button>("ReadExactNoticeResult");
                    if (button is not { IsVisible: true } || ReviewOwner is not { } owner) { return false; }
                    owner.Activate();
                    button.BringIntoView();
                    return Current() && button.Focus();
                }) : null;
        }, localEvents?.CompletionSpeechClock ?? TimeProvider.System);
        main.BindMcpCommands(async (command, origin, token) =>
        {
            var active = model;
            var target = active?.SelectedSessionRecord;
            var revision = access.ControlRevision;
            bool Live() => !disposed && access.CanControl && access.ControlRevision == revision
                && ReferenceEquals(model, active) && target is not null && active?.SelectedSessionRecord == target
                && (presentation?.HasUniqueForegroundWindow == true
                    || active?.IsMcpActive == true && (ConversationQuestions?.IsOwnerInUse == true
                        || active.IsMcpCapabilityManagerOpen));
            if (!Live()) { throw new InvalidOperationException("MCP commands require the exact foreground selected session and explicit native server/account choices."); }
            token.ThrowIfCancellationRequested();
            if (command.Stop) { await active!.CancelMcpConversationAsync(); return $"Stopping the tool. {AssistantNameDisplay.Current.Name} is waiting for it to finish stopping."; }
            if (command.Manage || command.ContentKind is not null)
            {
                if (command.Manage) { await active!.ManageMcpCapabilitiesAsync(origin, Live); }
                else { await active!.UseMcpContentAsync(command.ContentKind!.Value, !command.Explicit, command.Body, origin, Live); }
                if (!Live()) { throw new OperationCanceledException("The original MCP capability presentation changed."); }
                return active.ConversationStatus;
            }
            if (command.Explicit)
            {
                await active!.InvokeSelectedMcpAsync(origin, Live);
                if (!Live()) { throw new OperationCanceledException("The original MCP presentation changed."); }
                return active.ConversationStatus;
            }
            var message = await active!.SubmitMcpConversationAsync(command.Body, origin, Live);
            if (!Live()) { throw new OperationCanceledException("The original MCP presentation changed; no result is disclosed to another target."); }
            return message?.AssistantResponse?.Body ?? active.ConversationStatus;
        });
        main.BindQueueCancellationReview(this);
        main.PrivacyClosureRequested += OnPrivacyClosure;
        service.SessionLifecycleChanged += RevokeSession;
        service.SessionRetired += RevokeSession;
        service.SessionMetadataChanging += OnAnswerSourceChanging;
        service.SessionMetadataChanging += OnDictationSourceChanging;
    }

    internal void Open(Func<bool> admitted)
    {
        if (!admitted())
        {
            main.ReportPrivateWindowUnavailable("Sessions", true);
            return;
        }
        Open();
        if (!admitted()) { presentation?.Revoke(); }
    }

    internal void Open()
    {
        if (disposed || !access.CanInspect)
        {
            main.ReportPrivateWindowUnavailable("Sessions", true);
            return;
        }

        if (CreateInteraction is not null)
        {
            EnsurePresentation();
            if (DetailOwner() is not ResponseWindow primary)
            { throw new InvalidOperationException("The owning workbench is unavailable for session management."); }
            if (managementView is null)
            {
                var opened = new SessionsManagementView(model!, presentation!, primary);
                opened.BindListSearchVoice(main);
                managementView = opened;
                managementOwner = primary;
                opened.NewRequestRequested += (_, _) => OpenNewRequest?.Invoke();
                opened.CompactConversationRequested += (_, _) => OpenCompact();
                opened.CloseRequested += (_, _) => main.ShowSessions();
                opened.FindControl<Button>("RetainedAttachments")!.IsVisible = OpenRetainedAttachments is not null;
                opened.RetainedAttachmentsRequested += (_, _) => HostRequestRunner.Run(RequestOrigin.LocalUi, () =>
                {
                    if (!ReferenceEquals(managementView, opened) || !opened.CapturePresentation()()
                        || !access.CanInspect || !main.CanRevealPrivatePresentation || OpenRetainedAttachments is null)
                    { main.ReportPrivateWindowUnavailable("Session attachments", true); return; }
                    OpenRetainedAttachments();
                });
                opened.PresentationChanged += OnManagementPresentationChanged;
                primary.BindSessionManagement(opened);
                primary.Closed += OnManagementOwnerClosed;
            }
            primary.ShowHostedView(WorkbenchActivity.SessionManagement, managementView);
            return;
        }

        if (window is null)
        {
            EnsurePresentation();
            var opened = new SessionsWindow(model!, presentation);
            ((SessionsManagementView)opened.Content!).BindListSearchVoice(main);
            opened.NewRequestRequested += (_, _) => OpenNewRequest?.Invoke();
            opened.CompactConversationRequested += (_, _) => OpenCompact();
            opened.FindControl<Button>("RetainedAttachments")!.IsVisible = OpenRetainedAttachments is not null;
            opened.RetainedAttachmentsRequested += (_, _) =>
                HostRequestRunner.Run(RequestOrigin.LocalUi, () =>
                {
                    if (disposed || !ReferenceEquals(window, opened) || !opened.IsVisible
                        || !access.CanInspect || !main.CanRevealPrivatePresentation || OpenRetainedAttachments is null)
                    {
                        main.ReportPrivateWindowUnavailable("Session attachments", true);
                        return;
                    }
                    OpenRetainedAttachments();
                });
            opened.PropertyChanged += (_, args) =>
            {
                if (args.Property != Avalonia.Controls.Window.IsVisibleProperty || !ReferenceEquals(window, opened)) { return; }
                Volatile.Write(ref dispositionOwnerOpen, opened.IsVisible ? 1 : 0);
                if (!opened.IsVisible)
                {
                    Interlocked.Increment(ref dispositionOwnerEpoch);
                    model?.RevokeDispositionReview();
                    model?.CancelAnswerRead();
                }
            };
            opened.Closed += (_, _) =>
            {
                Interlocked.Increment(ref evidenceSelectionEpoch);
                if (ReferenceEquals(window, opened))
                {
                    Volatile.Write(ref dispositionOwnerOpen, 0);
                    Interlocked.Increment(ref dispositionOwnerEpoch);
                    model?.RevokeDispositionReview();
                    window = null;
                }
                ReleaseUnusedPresentation();
            };
            window = opened;
            opened.Show();
        }
        window.Activate();
    }

    private void OnManagementPresentationChanged(object? sender, EventArgs args)
    {
        Volatile.Write(ref dispositionOwnerOpen, interaction?.SessionView.HasReviewSurface == true ? 1 : 0);
        Interlocked.Increment(ref dispositionOwnerEpoch);
    }

    private void OpenReview(bool activity = false)
    {
        if (CreateInteraction is null) { Open(); return; }
        EnsurePresentation();
        if (DetailOwner() is not ResponseWindow primary)
        { throw new InvalidOperationException("The private conversation workbench is unavailable."); }
        primary.ShowSessionReview(activity);
        if (!primary.IsExpanded || !primary.IsSessionWorkspacePresented || !primary.SessionView.HasReviewSurface)
        { throw new InvalidOperationException("Open the expanded conversation before reviewing this request."); }
    }

    private void OnManagementOwnerClosed(object? sender, EventArgs args) => CloseManagementView();

    private void CloseManagementView()
    {
        Interlocked.Increment(ref evidenceSelectionEpoch);
        if (managementView is not { } retired) { return; }
        managementView = null;
        retired.PresentationChanged -= OnManagementPresentationChanged;
        if (managementOwner is { } owner) { owner.Closed -= OnManagementOwnerClosed; }
        if (managementOwner is ResponseWindow primary)
        {
            primary.BindSessionManagement(null);
            primary.RemoveHostedView(retired);
        }
        managementOwner = null;
        retired.Dispose();
        Volatile.Write(ref dispositionOwnerOpen, 0);
        Interlocked.Increment(ref dispositionOwnerEpoch);
    }

    internal void OpenCompact() => OpenCompact(static () => true);
    internal void OpenCompact(Func<bool> admitted)
    {
        if (CreateInteraction is not null)
        {
            InteractionOperation = ShowInteractionAsync(false, admitted);
            return;
        }
        if (disposed || !access.CanInspect || !admitted())
        {
            main.ReportPrivateWindowUnavailable("The conversation window", true);
            return;
        }
        var source = model?.CaptureNavigationEligibility() ?? (static () => true);
        if (compact is null)
        {
            EnsurePresentation();
            source = model!.CaptureNavigationEligibility();
            var opened = new CompactSessionWindow(model!, presentation!);
            opened.SessionsRequested += (_, _) => Open();
            opened.NewRequestRequested += (_, _) => OpenNewRequest?.Invoke();
            opened.PropertyChanged += (_, args) =>
            {
                if (args.Property != Avalonia.Controls.Window.IsVisibleProperty || !ReferenceEquals(compact, opened)) { return; }
                Volatile.Write(ref compactAnswerReadOpen, opened.IsVisible ? 1 : 0);
                if (!opened.IsVisible) { model?.CancelAnswerRead(); }
            };
            opened.Closed += (_, _) =>
            {
                Interlocked.Increment(ref evidenceSelectionEpoch);
                if (ReferenceEquals(compact, opened)) { Volatile.Write(ref compactAnswerReadOpen, 0); compact = null; }
                ReleaseUnusedPresentation();
            };
            compact = opened;
            opened.Show();
        }
        if (disposed || !access.CanInspect || !admitted() || !source())
        {
            if (!access.CanInspect || !main.CanRevealPrivatePresentation) { presentation?.Revoke(); }
            main.ReportPrivateWindowUnavailable("The conversation window", true);
            return;
        }
        compact?.Activate();
    }

    private Avalonia.Controls.Window? DetailOwner()
    {
        if (CreateInteraction is null) { return window ?? (Avalonia.Controls.Window?)compact; }
        if (interaction is null)
        {
            var opened = CreateInteraction(model!, presentation!);
            interaction = opened;
            opened.SessionView.ReviewSurfaceChanged += OnManagementPresentationChanged;
            OnManagementPresentationChanged(opened.SessionView, EventArgs.Empty);
            opened.Closed += (_, _) =>
            {
                opened.SessionView.ReviewSurfaceChanged -= OnManagementPresentationChanged;
                Interlocked.Increment(ref evidenceSelectionEpoch);
                if (ReferenceEquals(interaction, opened))
                {
                    interaction = null;
                    OnManagementPresentationChanged(null, EventArgs.Empty);
                }
                ReleaseUnusedPresentation();
            };
        }
        return interaction;
    }

    internal void PrepareDetailsHost()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        EnsurePresentation();
        _ = DetailOwner();
    }

    private void EnsurePresentation()
    {
        if (presentation is not null) { return; }
        interactionListInitialized = false;
        model = new(service, evidence, access, logger, localEvents,
            content => details?.OpenHistoryDetail(content, DetailOwner())
                ?? $"{AssistantNameDisplay.Current.Name} can't show activity details right now.",
            session => details?.RevokeSession(session), memories, attachments, providers, conversation,
            (content, admitted, resolve, token) => details?.OpenConversationDetailAsync(content,
                DetailOwner(), admitted, resolve, token)
                ?? Task.FromResult($"{AssistantNameDisplay.Current.Name} can't show conversation details right now."),
            session => details?.RevokeConversationSession(session),
            (source, original, admitted, token) => ReviewOriginalMessageReuse?.Invoke(source, original,
                window ?? (Avalonia.Controls.Window?)compact ?? interaction, admitted, token)
                ?? Task.FromResult($"{AssistantNameDisplay.Current.Name} can't copy your message into a new request right now."),
            reviewAppearanceSuggestion: main.ReviewAppearanceSuggestionAsync,
            confirmAppearanceSuggestion: main.ConfirmAppearanceSuggestionAsync,
            instructionUse: instructionUse,
            reviewSpeechSummarySuggestion: main.ReviewSpeechSummarySuggestionAsync,
            confirmSpeechSummarySuggestion: (review, token) => main.ConfirmSpeechSummarySuggestionAsync(review, token),
            answerReads: new SessionAnswerReadWorkflow(service, main),
            reviewPlaybackVolumeSuggestion: main.ReviewPlaybackVolumeSuggestionAsync,
            confirmPlaybackVolumeSuggestion: (review, token) => main.ConfirmPlaybackVolumeSuggestionAsync(review, token),
            localHandoff: localHandoff, retentionApply: retentionApply, workManagement: workManagement,
            knowledgeSources: knowledgeSources, screenshots: screenshots);
        if (detailPresentation is not null) { model.BindDetailPresentation(detailPresentation); }
        if (main.PinnedModels is { } pinned) { model.BindPinnedModels(pinned); }
        model.BindDictation(main.ComposerDictation);
        model.BindStopAll(main.StopAllWorkAsync);
        model.BindPromptSubmissionDefaults(() => main.PromptSubmissionDefaults);
        model.BindChatCommands(main.IsChatCommand, main.RunChatCommandAsync, main.FindChatCommandOptions, main,
            main.CaptureComposerCommand);
        model.BindDetailsFeedback(() => details?.OpenFailureFeedback);
        main.BindChatReplyRecorder(model);
        model.McpCapabilityObserved = inventory => McpCapabilityObserved?.Invoke(inventory);
        model.ExportExactAnswer = async (source, admitted, resolve, token) =>
        {
            var control = access.ControlRevision;
            bool Live() => !disposed && admitted() && access.CanInspect && access.CanControl
                && access.ControlRevision == control && main.CanRevealPrivatePresentation;
            if (!Live() || DetailOwner() is not { } owner || answerExports is null)
            { throw new InvalidOperationException("The original private native exact-export surface is unavailable."); }
            return await answerExports.ShowAsync(owner, source, Live, resolve, token);
        };
        model.BindCompletionNotices(main);
        model.MetadataAnswerRequested = (caller, admitted) => OpenMetadataAsync(caller, admitted);
        model.PropertyChanged += OnPermissionSourceChanged;
        AssistantNameDisplay.Current.PropertyChanged += OnAssistantNameFeedbackChanged;
        model.InspectPermissionGrants = (target, admitted) =>
        {
            if (disposed || !main.CanRevealPrivatePresentation || OpenPermissionGrants is null || !admitted())
            { throw new InvalidOperationException("The selected session permission surface is unavailable."); }
            var source = model;
            OpenPermissionGrants(target, () => !disposed && ReferenceEquals(model, source) && admitted());
        };
        model.PresentEvidenceDetails = (page, admitted, validate) =>
        {
            if (!admitted() || DetailOwner() is not ResponseWindow primary)
            { return (false, $"{AssistantNameDisplay.Current.Name} can't show session logs right now."); }
            primary.ShowSessions(expanded: true);
            var presented = primary.SessionView.ShowEvidence(page, admitted, validate);
            return (presented, presented
                ? string.Empty
                : $"{AssistantNameDisplay.Current.Name} couldn't show those session logs because the session or window changed. Open them again.");
        };
        model.PresentScreenshotDetails = (thumbnail, image, admitted) =>
        {
            if (DetailOwner() is not ResponseWindow primary)
            {
                image.Dispose();
                return $"{AssistantNameDisplay.Current.Name} can't show screenshots right now.";
            }
            primary.ShowSessions(expanded: true);
            return primary.SessionView.ShowScreenshot(thumbnail, image, admitted)
                ? string.Empty
                : $"{AssistantNameDisplay.Current.Name} couldn't show that screenshot because the session or window changed. Open it again.";
        };
        if (ConversationQuestions is { } questions)
        {
            model.ConversationNoticeQuestion = questions.CaptureConversationNoticeQuestion;
            model.QuestionPresenter = (request, generation, spec, expiry, admitted, token) =>
                questions.AskConversationAsync(window ?? (Avalonia.Controls.Window?)compact ?? interaction
                    ?? throw new InvalidOperationException("The exact conversation window is unavailable."),
                    request, generation, spec, expiry, admitted, token);
            model.WebPagePresenter = async (proposal, generation, address, admitted, token) =>
            {
                var placeholder = new Kora.Core.Interaction.QuestionSpec("Exact page approval",
                    Kora.Core.Interaction.QuestionKind.SingleChoice, [new("once", "Approve once")]);
                var receipt = await questions.AskConversationAsync(window ?? (Avalonia.Controls.Window?)compact ?? interaction
                    ?? throw new InvalidOperationException("The exact conversation window is unavailable."),
                    proposal.Request, generation, placeholder, proposal.ExpiresAt, admitted, token, proposal, address);
                return new(receipt.Presented, receipt.Completed);
            };
            var mcp = new McpNativeReview(questions, () => window ?? (Avalonia.Controls.Window?)compact ?? interaction
                ?? throw new InvalidOperationException("The exact conversation window is unavailable."));
            model.McpPresenter = mcp.PresentAsync;
            model.McpSelector = mcp.SelectAsync;
            model.McpInput = mcp.InputAsync;
            model.McpCapabilitySelector = mcp.SelectCapabilityAsync;
            model.McpContentInput = mcp.ContentInputAsync;
            model.McpCapabilityManager = (inventory, admitted, token) => McpCapabilityManagerWindow.ShowAsync(
                window ?? (Avalonia.Controls.Window?)compact ?? interaction
                    ?? throw new InvalidOperationException("The exact MCP manager owner is unavailable."),
                model, inventory, admitted, token);
        }
        BindAdditionalRegisteredSettingSuggestions(model, main);
        BindSettingSuggestionCollection(model, main);
        model.RemainingWorkAnswer = main.AnswerRemainingWorkAsync;
        model.RemainingWorkAdmission = () => main.CanAnswerRemainingWork;
        presentation = new(model, main);
        if (detailsOffers is not null && detailPresentation is not null)
        { presentation.BindDetailsOffers(detailsOffers, detailPresentation); }
        model.OpenSessionInstructionScopes = () =>
        {
            try
            {
                (instructionScopes ?? throw new InvalidOperationException("Session instruction scope is unavailable.")).Open();
            }
            catch (Exception exception) when (exception is InvalidOperationException)
            { main.ReportHostInteractionFailure("Session instructions can't open right now. Choose an active session in Sessions first, then try again."); }
        };
    }

    private void ReleaseUnusedPresentation()
    {
        if (window is not null || compact is not null || interaction is not null) { return; }
        if (model is not null) { retiredStopAll = Task.WhenAll(retiredStopAll, model.StopAllOperation); }
        if (model is not null) { model.PropertyChanged -= OnPermissionSourceChanged; }
        AssistantNameDisplay.Current.PropertyChanged -= OnAssistantNameFeedbackChanged;
        main.BindChatReplyRecorder(null);
        model = null;
        presentation = null;
        SynchronizePermissionGrants?.Invoke();
    }

    private void OnPermissionSourceChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) =>
        SynchronizePermissionGrants?.Invoke();
    private void OnAssistantNameFeedbackChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) =>
        model?.NotifyAssistantNameFeedback();

    private void OnAnswerSourceChanging(HostId<SessionIdentity> session)
    {
        if (model?.ReferencesSession(session) == true) { model.CancelAnswerRead(); }
    }

    internal async Task NavigateAsync(Kora.Core.Hosting.HostId<Kora.Core.Hosting.SessionIdentity> session,
        Func<bool> admitted, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (disposed || !access.CanInspect || !admitted())
        {
            throw new OperationCanceledException("Exact overview navigation is no longer admitted.");
        }
        if (CreateInteraction is not null) { await ShowInteractionAsync(true, admitted); }
        else { Open(); }
        if (model is not { } target)
        {
            throw new InvalidOperationException("The Sessions window is unavailable.");
        }
        if (!target.CanRead) { throw new InvalidOperationException("Sessions is busy; retry passive navigation when idle."); }
        await target.SelectExactAsync(session, admitted, token);
    }

    internal Func<Task<bool>> CapturePendingRequestNavigation(RequestOrigin origin, Func<bool> admitted)
    {
        var state = model;
        var surface = interaction;
        bool Current() => !disposed && admitted() && access.CanInspect && access.CanControl
            && main.CanRevealPrivatePresentation && ReferenceEquals(model, state)
            && ReferenceEquals(interaction, surface);
        var navigate = state?.CapturePendingRequestNavigation(Current, origin);
        return async () =>
        {
            if (navigate is null || !Current())
            {
                main.ReportHostInteractionFailure("Open Sessions to check its current questions and permission requests.");
                return false;
            }
            var opened = await navigate();
            if (opened && Current()) { surface?.ShowSessions(surface.IsExpanded); }
            return opened;
        };
    }

    internal async Task OpenRetentionReviewAsync(SessionRetentionReview review, Func<bool> admitted, CancellationToken token)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            await Dispatcher.UIThread.InvokeAsync(() => OpenRetentionReviewAsync(review, admitted, token));
            return;
        }
        token.ThrowIfCancellationRequested();
        if (disposed || !access.CanInspect || !access.CanControl || !main.CanRevealPrivatePresentation || !admitted())
        { throw new OperationCanceledException("Exact retention navigation is no longer admitted."); }
        OpenReview();
        if (model is not { } target)
        { throw new InvalidOperationException("The native Sessions window is unavailable."); }
        var epoch = Volatile.Read(ref dispositionOwnerEpoch);
        bool Current() => admitted() && !disposed && ReferenceEquals(model, target)
            && Volatile.Read(ref dispositionOwnerOpen) == 1 && epoch == Volatile.Read(ref dispositionOwnerEpoch);
        await target.OpenRetentionReviewAsync(review, Current, token);
        if (Current()) { interaction?.SessionView.RevealRetention(); }
    }

    public async Task<bool> ReviewDispositionAsync(SessionDispositionReviewCommand command, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (disposed || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || command.Error is not null || !access.CanControl || !main.CanRevealPrivatePresentation || !admitted())
        { throw new OperationCanceledException("Private native disposition review is unavailable."); }
        OpenReview();
        var owner = ReviewOwner ?? throw new InvalidOperationException("The native Sessions presentation is unavailable.");
        var state = model ?? throw new InvalidOperationException("The native Sessions presentation is unavailable.");
        var ownerEpoch = Volatile.Read(ref dispositionOwnerEpoch);
        // Storage callbacks consume native-event observations, never Avalonia properties off-thread.
        bool NativeAdmission() => !disposed && ReferenceEquals(ReviewOwner, owner)
            && Volatile.Read(ref dispositionOwnerOpen) == 1 && ownerEpoch == Volatile.Read(ref dispositionOwnerEpoch)
            && ReferenceEquals(model, state) && access.CanInspect && access.CanControl && main.CanRevealPrivatePresentation;
        return command.StopRunningWork
            ? await state.ReviewStopAndDeleteCommandAsync(command, origin, admitted, NativeAdmission, token)
            : await state.ReviewDispositionAsync(command, origin, admitted, NativeAdmission, token, inChat: interaction is not null);
    }

    public ISessionDispositionReviewPresenter.SessionReviewDecision? CaptureDispositionConfirmation(SessionDispositionReviewCommand command) =>
        CaptureSessionDecision(() => model!.CaptureDispositionConfirmation(command));

    public ISessionDispositionReviewPresenter.SessionReviewDecision? CaptureAnswerReview(AnswerReviewVoiceCommand command) =>
        CaptureSessionDecision(() => model!.CaptureAnswerReview(command));

    private ISessionDispositionReviewPresenter.SessionReviewDecision? CaptureSessionDecision(
        Func<ISessionDispositionReviewPresenter.SessionReviewDecision?> capture)
    {
        if (!CanCaptureSessionDecision()) { return null; }
        var state = model;
        var owner = ReviewOwner;
        var epoch = Volatile.Read(ref dispositionOwnerEpoch);
        bool Current() => CanCaptureSessionDecision() && ReferenceEquals(model, state)
            && ReferenceEquals(ReviewOwner, owner) && epoch == Volatile.Read(ref dispositionOwnerEpoch);
        var decision = capture();
        return decision is null ? null : decision with
        {
            IsCurrent = () => Current() && decision.IsCurrent(),
            Execute = (origin, admitted, token) => decision.Execute(origin, () => Current() && admitted(), token),
        };
    }

    private bool CanCaptureSessionDecision() => !disposed && model is not null && ReviewOwner is not null
        && Volatile.Read(ref dispositionOwnerOpen) == 1 && access.CanInspect && access.CanControl
        && main.CanRevealPrivatePresentation;

    internal void RevokeSession(Kora.Core.Hosting.HostId<Kora.Core.Hosting.SessionIdentity> session)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            // Lifecycle notifications run after storage I/O; revoke native content before the caller observes completion.
            Dispatcher.UIThread.Invoke(() => RevokeSession(session));
            return;
        }

        if (disposed) { return; }
        details?.RevokeSession(session);
        if (model is { } state)
        {
            state.RevokeSessionPresentation(session);
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Native navigation event boundary; failures are explicitly reported through the host.")]
    private async void OnOpen(object? sender, EventArgs args)
    {
        try { await (InteractionOperation = ShowInteractionAsync(true, static () => true)); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { main.ReportUnavailable("Sessions can't open right now.", "Try again in a moment."); }
    }
    private void OnPrivacyClosure(object? sender, EventArgs args)
    { RetireMixedContextVoice(); RetireAssistantReplyVoice(); RetireMetadataAnswer(); RetireNamedConversation(); instructionScopes?.RevokeAll(); presentation?.Revoke(); }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        AssistantNameDisplay.Current.PropertyChanged -= OnAssistantNameFeedbackChanged;
        main.BindEvidenceVoiceSelection(null);
        main.RequestAuditVoiceRequested -= OnRequestAuditVoiceAsync;
        main.BindAssistantReplyVoiceSelection(null);
        main.AssistantReplyVoiceRequested -= OnAssistantReplyVoiceAsync;
        main.MemoryContextVoiceRequested -= OnMemoryContextVoiceAsync;
        RetireAssistantReplyVoice();
        main.BindMixedContextVoiceSelection(null);
        main.MixedContextVoiceRequested -= OnMixedContextVoiceAsync;
        RetireMixedContextVoice();
        RetirePickerOpeners?.Invoke();
        knowledgeSources?.Close();
        UnbindMetadataAnswer();
        RetireNamedConversation();
        instructionScopes?.Retire();
        main.BindSessionInstructionScopes(null, null);
        Volatile.Write(ref dispositionOwnerOpen, 0);
        Interlocked.Increment(ref dispositionOwnerEpoch);
        OpenNewRequest = null;
        CreateInteraction = null;
        ReviewOriginalMessageReuse = null;
        main.BindSessionDispositionReview(null);
        main.BindMcpCommands(null);
        main.BindNoticeVoiceCommands(null, TimeProvider.System);
        main.BindQueueCancellationReview(null);
        main.SessionsRequested -= OnOpen;
        main.PrivacyClosureRequested -= OnPrivacyClosure;
        main.BindSelectedAnswerRead(static _ => null);
        service.SessionLifecycleChanged -= RevokeSession;
        service.SessionRetired -= RevokeSession;
        service.SessionMetadataChanging -= OnAnswerSourceChanging;
        service.SessionMetadataChanging -= OnDictationSourceChanging;
        presentation?.Revoke();
        if (model is not null) { model.PropertyChanged -= OnPermissionSourceChanged; }
        main.BindChatReplyRecorder(null);
        SynchronizePermissionGrants?.Invoke();
        SynchronizePermissionGrants = null;
        OpenPermissionGrants = null;
        CloseManagementView();
        if (model is not null) { retiredStopAll = Task.WhenAll(retiredStopAll, model.StopAllOperation); }
        window = null;
        compact = null;
        interaction = null;
        model = null;
        presentation = null;
    }

    public async ValueTask DisposeAsync()
    {
        Dispose();
#pragma warning disable VSTHRD003 // Joins only the exact Stop All operations retained by this owner.
        await retiredStopAll;
#pragma warning restore VSTHRD003
    }
}