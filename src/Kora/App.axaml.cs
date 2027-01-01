using System.ComponentModel;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;

using Kora.Application.Documentation;
using Kora.Application.ViewModels;
using Kora.Application;
using Kora.Application.Maintenance;
using Kora.Core.Configuration;
using Kora.Core.Hosting;
using Kora.Core.Platform;
using Kora.Core.Diagnostics;
using Kora.Application.Hosting;
using Kora.Application.Configuration;
using Kora.Controls;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kora;

public sealed partial class App : Avalonia.Application
{
    private SystemTrayController? systemTray;
    private DesktopLifetimeController? desktopLifetime;
    private SettingsWindowController? settingsWindow;
    private DocumentationWindowController? documentationWindow;
    private DetailWindowController? detailWindow;
    private ResponseWindowController? responseWindow;
    private SpeechCaptionWindowController? speechCaptionWindow;
    private QuestionWindowController? questionWindow;
    private EvidenceWindowController? evidenceWindow;
    private SharedSkillSourcesWindowController? sharedSkillSources;
    private CustomizationWindowController? customizations;
    private Kora.KnowledgeSources.KnowledgeSourcesController? knowledgeSources;
    private PromptParameterController? promptParameters;
    private SessionsWindowController? sessionsWindow;
    private WorkspaceSurfaceCommandController? workspaceSurfaceCommands;
    private ClipboardPreviewWindowController? clipboardWindow;
    private CopilotAccountWindowController? copilotAccountWindow;
    private LocalFilePreviewWindowController? fileWindow;
    private SessionAttachmentWindowController? attachmentWindow;
    private AttachmentCatalogueWindowController? attachmentCatalogue;
    private MaintenanceWindowController? maintenanceWindow;
    private MainViewModel? viewModel;
    private readonly DesktopTypography typography = new();
    private IDisposable? typographyBinding;
    // The Readiness observation of PowerShell 7, kept here so conversation turns can read it off the UI thread.
    private volatile bool powerShellReady;
    private GlobalPushToTalkBinding? globalPushToTalk;
    private ILogger<App>? logger;
    private PresenceWindowController? presenceWindows;
    private readonly DispatcherTimer presenceRendererTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private Func<HostActivity>? rendererSwitchContext;

    private AssistantWindowTitles? assistantWindowTitles;
    internal static ServiceProvider Services { get; set; } = null!;
    internal static Task DetailPreferenceQuiescence { get; private set; } = Task.CompletedTask;
    internal static Task GlobalPttQuiescence { get; private set; } = Task.CompletedTask;
    internal static Task? WakeWordStartupCheck => viewModelForShutdown?.WakeWordStartupCheck;
    private static MainViewModel? viewModelForShutdown;
    internal static bool AppliesStartupPresentation { get; set; }
    // Created before the UI starts and started once the startup windows have rendered.
    internal static Kora.Application.Hosting.DeferredStartupRetention? StartupRetention { get; set; }
    // Marked on the UI thread until queued startup UI work goes idle, then written once.
    internal static StartupPhaseTimings? StartupTimings { get; set; }
    private ManualStartupPresentationController? manualStartupPresentation;
    internal DetailWindowController? Details => detailWindow;

    // Ownership gates run from background timers until shutdown completes, after the service container is disposed,
    // so they keep the bridge instance instead of resolving it on every call.
    private DesktopInstanceOwnershipBridge? ownershipBridge;
    private AutomationScheduler? automations;
    private IWindowsPrivacyObservationService? automationPrivacy;
    private DesktopInstanceOwnershipBridge OwnershipBridge =>
        ownershipBridge ??= Services.GetRequiredService<DesktopInstanceOwnershipBridge>();

    public override void Initialize()
    {
        StartupTimings?.Mark(StartupPhase.AvaloniaPlatformSetup);
        AvaloniaXamlLoader.Load(this);
        Resources.MergedDictionaries.Add(typography.Resources);
        StartupTimings?.Mark(StartupPhase.ApplicationXamlLoad);
    }

    public override void OnFrameworkInitializationCompleted()
        => HostRequestRunner.Run(RequestOrigin.HostSystem, InitializeFramework,
            HostActivityLayer.Desktop, HostOperation.Startup);

    private void InitializeFramework()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            StartupTimings?.Mark(StartupPhase.AvaloniaFrameworkStartup);
            ownershipBridge = Services.GetRequiredService<DesktopInstanceOwnershipBridge>();
            viewModel = Services.GetRequiredService<MainViewModel>();
            StartupTimings?.Mark(StartupPhase.MainViewModelConstruction);
            globalPushToTalk = new(viewModel, Services.GetRequiredService<GlobalPttConfigurationService>(),
                new Kora.Windows.Input.GlobalPushToTalkHotkey());
            GlobalPttQuiescence = globalPushToTalk.InitializeAsync();
            viewModel.StartWakeWordStartupCheck();
            viewModelForShutdown = viewModel;
            Services.GetRequiredService<DesktopSessionWorkspaceAccess>().Bind(viewModel);
            viewModel.BindWebSummaryWorkflow(Services.GetRequiredService<Kora.Application.Network.WebSummaryWorkflow>());
            viewModel.BindExternalBrowserWorkflow(Services.GetRequiredService<Kora.Application.Network.ExternalBrowser.ExternalBrowserWorkflow>());
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
            viewModel.PrivacyClosureRequested += OnPrivacyClosureRequested;
            AssistantNameDisplay.Current.Update(viewModel.AssistantName);
            assistantWindowTitles ??= AssistantWindowTitles.Install(() => desktop.Windows, AssistantNameDisplay.Current);
            ApplyThemeMode(viewModel.ThemeMode);
            typographyBinding = typography.Bind(viewModel);
            logger = Services.GetRequiredService<ILogger<App>>();
            BindHandoffPresentation(viewModel);
            DesktopLog.Information(logger, "Initializing the Kora desktop application");
            var hostViewModel = viewModel;
            presenceWindows = new PresenceWindowController((native, startup) =>
            {
                var replacement = new MainWindow(hostViewModel,
                    Services.GetRequiredService<ILogger<MainWindow>>(), native, startup,
                    Services.GetRequiredService<ILogger<Kora.Application.Visuals.PresenceRenderWorker>>(),
                    Services.GetRequiredService<Func<Kora.Core.Presentation.IMotionPreferenceSource>>()(),
                    Services.GetRequiredService<Func<Window, Kora.Windows.Presentation.IWindowsPresenceWindowInput>>(),
                    Services.GetRequiredService<Func<nint, AvaloniaPresencePresenter.IBitmapTarget>>());
                replacement.ApplyStartupPresentation = ApplyStartupPresentationAsync;
                desktop.MainWindow = replacement;
                return replacement;
            }, () => fileWindow?.IsOwnerInUse != true && questionWindow?.IsOwnerInUse != true);
            presenceWindows.Start(viewModel.IsNativePresenceRenderer);
            presenceRendererTimer.Tick += OnPresenceRendererTick;
            viewModel.ReportPresenceRendererStatus(viewModel.IsNativePresenceRenderer
                ? "Experimental animation mode selected; starting animation." : "Standard animation mode selected; starting animation.");
            var captionView = new SpeechCaptionWindow(viewModel);
            speechCaptionWindow = new SpeechCaptionWindowController(viewModel, captionView,
                new AvaloniaCaptionDisplaySource(captionView.Screens));
            settingsWindow = new SettingsWindowController(
                viewModel,
                Services.GetRequiredService<ILogger<SettingsWindowController>>(),
                speechCaptionWindow);
            MarkdownDocumentRenderer.Renderer = new NativeDetailRenderer(
                Services.GetRequiredService<ILogger<NativeDetailRenderer>>());
            detailWindow = new DetailWindowController(
                Services.GetRequiredService<IUserDocumentationProvider>(), viewModel,
                Services.GetRequiredService<ILogger<DetailWindowController>>(),
                Services.GetRequiredService<ILogger<NativeDetailRenderer>>(),
                Services.GetRequiredService<ILogger<StaticHtmlDetailRenderer>>(),
                Services.GetRequiredService<MarkdownDisplayConfigurationService>());
            detailWindow.BindHistoryAccess(() => Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>().CanInspect);
            documentationWindow = new DocumentationWindowController(
                Services.GetRequiredService<IUserDocumentationProvider>(),
                viewModel,
                Services.GetRequiredService<ILogger<DocumentationWindowController>>(),
                settingsWindow);
            responseWindow = new ResponseWindowController(
                viewModel,
                Services.GetRequiredService<ILogger<ResponseWindowController>>(), detailWindow,
                Services.GetRequiredService<Kora.Core.Configuration.IWorkbenchPlacementPreferences>());
            responseWindow.OpenAutomations = () =>
            {
                var access = Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>();
                if (!access.CanInspect || sessionsWindow is not { } sessions)
                { hostViewModel.ReportPrivateWindowUnavailable("Automations", OwnershipBridge.IsReady); return; }
                var owner = responseWindow.PrepareWorkbenchOwner();
                var modes = Services.GetRequiredService<ProviderModeConfigurationService>();
                owner.ShowHostedView(WorkbenchActivity.Automations, new AutomationsView(owner, hostViewModel,
                    Services.GetRequiredService<Kora.Core.Automations.IAutomationService>(), access,
                    Services.GetRequiredService<Kora.Core.Providers.IProviderProfilePreferences>(),
                    Services.GetRequiredService<Kora.Core.Providers.IProviderCapabilityCatalogue>(),
                    () => modes.WithInitialMode((mode, _) => mode),
                    Services.GetRequiredService<TimeProvider>(), sessions.OpenAutomationRun));
            };
            settingsWindow.BindWorkbench(responseWindow.PrepareWorkbenchOwner,
                view => responseWindow.ShowHostedView(WorkbenchActivity.Settings, view));
            Services.GetRequiredService<Kora.Application.Dependencies.ModelTurnHost>()
                .BindSettingsNavigation(viewModel.ShowSettingFilterAsync);
            viewModel.BindVisibilityPresenter((action, admitted) => action switch
            {
                Kora.Core.Commands.SurfaceVisibility.ShowPresence or Kora.Core.Commands.SurfaceVisibility.HidePresence =>
                    presenceWindows.IsAvailable && desktop.MainWindow is MainWindow presence
                        && presence.SetPresenceVisible(action == Kora.Core.Commands.SurfaceVisibility.ShowPresence, admitted),
                Kora.Core.Commands.SurfaceVisibility.ShowWindow or Kora.Core.Commands.SurfaceVisibility.HideWindow =>
                    responseWindow.SetWindowVisible(action == Kora.Core.Commands.SurfaceVisibility.ShowWindow, admitted),
                _ => throw new ArgumentOutOfRangeException(nameof(action)),
            });
            Services.GetRequiredService<Kora.Application.Dependencies.ModelTurnHost>()
                .BindVisibility(viewModel.PresentModelVisibilityAsync);
            documentationWindow.BindWorkbench(responseWindow.PrepareWorkbenchOwner,
                view => responseWindow.ShowHostedView(WorkbenchActivity.Help, view));
            BindExactGrants(viewModel);
            exactGrants!.BindWorkbench(responseWindow.PrepareWorkbenchOwner,
                view => responseWindow.ShowHostedView(WorkbenchActivity.Permissions, view));
            responseWindow.OpenPermissionGrants = () => exactGrants.Open();
            Services.GetRequiredService<Kora.Windows.Storage.WindowsSqliteHostInteractionStore>()
                .BindAuthorizationPolicyGate(viewModel.AuthorizationPolicyGate);
            var nativeQuestions = new NativeQuestionHost(Services.GetRequiredService<Kora.Windows.Storage.WindowsSqliteHostInteractionStore>(),
                Services.GetRequiredService<TimeProvider>(), Services.GetRequiredService<ILogger<NativeQuestionViewModel>>(),
                questions => viewModel.BindQuestionVoiceReplies(questions, Services.GetRequiredService<TimeProvider>(),
                    Services.GetRequiredService<ILogger<Kora.Application.Interaction.HostQuestionVoiceReplyService>>()));
            nativeQuestions.BindWorkspace(Services.GetRequiredService<Kora.Application.Hosting.SessionWorkspaceService>());
            viewModel.BindSpokenToolApprovals(nativeQuestions.CaptureSpokenToolApprovals);
        var fileAccess = Services.GetRequiredService<Kora.Application.Interaction.FileAccess.ScriptFileAccessService>();
        viewModel.BindFileAccessCards(() => fileAccess.CurrentCard);
            viewModel.BindQuestionVoiceCommands(nativeQuestions.CaptureQuestionVoiceCommands);
            viewModel.BindBackgroundDecisions(nativeQuestions.CaptureBackgroundDecisions, Services.GetRequiredService<TimeProvider>());
            viewModel.BindTurnCheckIns(Kora.Application.ViewModels.MainViewModel.TurnCheckInPort.For(
                Services.GetRequiredService<Kora.Application.Hosting.SessionConversationService>()));
            viewModel.BindDetailsOfferPriority(() => !nativeQuestions.IsWaiting);
            nativeQuestions.BindPrivateRevision(() => Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>().ControlRevision);
            nativeQuestions.BindClipboardAnswers(model => new QuestionClipboardAnswer(model,
                Services.GetRequiredService<Kora.Core.Context.IPlainTextClipboardReader>(),
                Services.GetRequiredService<Kora.Application.Context.ClipboardExplanationAdmission>(),
                Services.GetRequiredService<Kora.Windows.Storage.WindowsSqliteHostInteractionStore>(),
                viewModel.CaptureLocalFilePresentationEligibility, () => viewModel.CallObservation,
                () => OwnershipBridge.AdmissionRevision,
                () => Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>().ControlRevision,
                Services.GetRequiredService<TimeProvider>(),
                Services.GetRequiredService<ILogger<Kora.Tools.Clipboard.ClipboardSnapshotBroker>>(),
                Services.GetRequiredService<ILogger<NativeQuestionViewModel>>(),
                new NativeDetailRenderer(Services.GetRequiredService<ILogger<NativeDetailRenderer>>())));
            questionWindow = new QuestionWindowController(viewModel,
                nativeQuestions,
                Services.GetRequiredService<Kora.Application.Hosting.DurableVersionQuery>(),
                Services.GetRequiredService<IApplicationInfo>(),
                new NativeDetailRenderer(Services.GetRequiredService<ILogger<NativeDetailRenderer>>()),
                () => OwnershipBridge.IsCapabilityAdmissionOpen
                    && !OwnershipBridge.IsHandoffRecoveryRequired,
                Services.GetRequiredService<ILogger<QuestionWindowController>>(),
                () => OwnershipBridge.AdmissionRevision);
            ResponseWindow? conversationQuestionWorkbench = null;
            sharedSkillSources = new SharedSkillSourcesWindowController(viewModel,
                Services.GetRequiredService<Kora.Application.Skills.SharedSkillDiscoveryService>(),
                () => OwnershipBridge.IsReady
                    && !OwnershipBridge.IsHandoffRecoveryRequired,
                Services.GetRequiredService<ILogger<SharedSkillSourcesWindowController>>());
            sharedSkillSources.BindWorkbench(responseWindow.PrepareWorkbenchOwner,
                view => responseWindow.ShowHostedView(WorkbenchActivity.SharedSkills, view));
            BindSharedSkillInvocation(viewModel, sharedSkillSources);
            BindAgentRuns(viewModel);
            BindCustomizationDiscovery(viewModel);
            customizations = new(viewModel,
                Services.GetRequiredService<Kora.Application.Definitions.CustomizationManagementService>(),
                Services.GetRequiredService<Kora.Application.Definitions.CustomizationAuthoringService>(),
                Services.GetRequiredService<Kora.Core.Artifacts.ArtifactCatalogue>(),
                Services.GetRequiredService<ArtifactCatalogueReloadService>(),
                () => OwnershipBridge.IsReady
                    && !OwnershipBridge.IsHandoffRecoveryRequired,
                () => OwnershipBridge.AdmissionRevision,
                Services.GetRequiredService<ILogger<CustomizationWindowController>>(), agentAuthoring!.Add,
                Services.GetRequiredService<McpServerConfigurationService>(),
                Services.GetRequiredService<ArtifactDirectoryConfigurationService>(),
                Services.GetRequiredService<SessionConversationService>(),
                () => ActivatorUtilities.CreateInstance<Kora.Application.Definitions.CopilotCustomizationWorkflow>(Services),
                () => ActivatorUtilities.CreateInstance<Kora.Application.Definitions.HostedCustomizationWorkflow>(Services,
                    Kora.Core.Providers.ProviderService.Claude),
                Services.GetRequiredService<Kora.Application.Definitions.OwnedInstructionEditorActions>(),
                Services.GetRequiredKeyedService<Kora.Application.Definitions.OwnedInstructionEditorActions>(Kora.Core.Artifacts.ArtifactKind.Prompt),
                viewModel.BindComposerDictation(Services.GetRequiredService<ILogger<Kora.Application.Voice.ComposerDictationService>>()));
            customizations.Bind();
            exactGrants.BindComponents(customizations);
            customizations.BindWorkbench(responseWindow.PrepareWorkbenchOwner,
                view => responseWindow.ShowHostedView(WorkbenchActivity.Customizations, view));
            BindBundledRuntimeSetup();
            viewModel.BindSkillReviewNavigation(new CustomizationSkillReviewNavigation(customizations, sharedSkillSources,
                eligible => settingsWindow!.TryShowSkillRuntimeSetup(eligible)),
                () => OwnershipBridge.AdmissionRevision);
            responseWindow.OpenCustomizations = customizations.Open;
            knowledgeSources = new(viewModel, responseWindow.PrepareWorkbenchOwner);
            customizations.OpenKnowledgeSources = knowledgeSources.Open;
            customizations.OpenSharedSkillSources = sharedSkillSources.Open;
            knowledgeSources.BindPresentation(customizations.ShowKnowledgeSources, customizations.ClearKnowledgeSources);
            BindInstructionUse(viewModel);
            promptParameters = new(viewModel, Services.GetRequiredService<Kora.Core.Artifacts.ArtifactCatalogue>(),
                Services.GetRequiredService<Kora.Application.Definitions.PromptConversationSubmission>(),
                () => OwnershipBridge.IsReady
                    && !OwnershipBridge.IsHandoffRecoveryRequired,
                () => OwnershipBridge.AdmissionRevision,
                Services.GetRequiredService<ILogger<PromptParameterController>>(),
                viewModel.BindPromptInputVoice(Services.GetRequiredService<ILogger<Kora.Application.Definitions.PromptInputVoiceController>>()));
            promptParameters.Bind();
            var promptResponses = responseWindow ?? throw new InvalidOperationException("Prompt preparation requires the owning response workbench.");
            promptParameters.BindWorkbench(promptResponses.PrepareWorkbenchOwner,
                view =>
                {
                    var owner = promptResponses.PrepareWorkbenchOwner();
                    owner.ShowSessions(expanded: true);
                    owner.ShowNativeReview(view, "Required prompt inputs and exact request review", view,
                        () => viewModel.CanRevealPrivatePresentation, _ => { });
                });
            viewModel.PrivacyClosureRequested += (_, _) =>
                Services.GetRequiredService<Kora.Application.Definitions.OwnedInstructionEditorActions>().RetireCapturedUse();
            viewModel.PrivacyClosureRequested += (_, _) =>
                Services.GetRequiredKeyedService<Kora.Application.Definitions.OwnedInstructionEditorActions>(Kora.Core.Artifacts.ArtifactKind.Prompt)
                    .RetireCapturedUse();
            viewModel.BindOwnedInstructionFreshnessWithCancellation((candidate, token) =>
            {
                var ownership = OwnershipBridge.AdmissionRevision;
                var eligible = viewModel.CaptureInstructionEditorEligibility();
                var actions = candidate.Kind == Kora.Core.Artifacts.ArtifactKind.Prompt
                    ? Services.GetRequiredKeyedService<Kora.Application.Definitions.OwnedInstructionEditorActions>(Kora.Core.Artifacts.ArtifactKind.Prompt)
                    : Services.GetRequiredService<Kora.Application.Definitions.OwnedInstructionEditorActions>();
                return actions
                    .IsCurrent(candidate, () => eligible()
                        && OwnershipBridge.AdmissionRevision == ownership, token);
            });
            viewModel.BindFileArtifactFreshness((candidate, token) =>
            {
                var ownership = OwnershipBridge.AdmissionRevision;
                var eligible = viewModel.CaptureInstructionEditorEligibility();
                return Services.GetRequiredService<ArtifactCatalogueReloadService>().IsCurrentAsync(candidate,
                    () => eligible() && OwnershipBridge.AdmissionRevision == ownership, token);
            });
            systemTray = new SystemTrayController(
                viewModel,
                Services.GetRequiredService<ILogger<SystemTrayController>>(),
                () => evidenceWindow?.Open(),
                viewModel.ShowSessions,
                () =>
                {
                    if (sessionsWindow is null || !viewModel.CanRevealPrivatePresentation)
                    {
                        viewModel.ReportPrivateWindowUnavailable("New session", true);
                        return Task.CompletedTask;
                    }
                    sessionsWindow.PrepareDetailsHost();
                    return responseWindow.PrepareWorkbenchOwner().StartNewSessionAsync();
                },
                () => customizations.Open());
            evidenceWindow = new EvidenceWindowController(viewModel,
                Services.GetRequiredService<Kora.Application.Diagnostics.DurableEvidenceQuery>(),
                Services.GetRequiredService<Kora.Core.Diagnostics.IEvidenceQueryAccess>(),
                Services.GetRequiredService<ILogger<EvidenceViewModel>>(),
                Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>(),
                Services.GetRequiredService<TimeProvider>(),
                Services.GetRequiredService<Kora.Application.Diagnostics.GitHubIssueReportWorkflow>(),
                Services.GetRequiredService<Kora.Core.Hosting.IApplicationInfo>(),
                motionSource: Services.GetRequiredService<Func<Kora.Core.Presentation.IMotionPreferenceSource>>()(),
                sessions: Services.GetRequiredService<Kora.Application.Hosting.SessionWorkspaceService>());
            evidenceWindow.Bind();
            evidenceWindow.BindWorkbench(responseWindow.PrepareWorkbenchOwner,
                view => responseWindow.ShowHostedView(view.DataContext is EvidenceViewModel { IsLogs: true }
                    ? WorkbenchActivity.Logs : WorkbenchActivity.Audit, view));
            responseWindow.OpenEvidence = evidenceWindow.Open;
            responseWindow.OpenLogs = evidenceWindow.OpenLogs;
            fileWindow = new LocalFilePreviewWindowController(viewModel, GetPresenceOwner);
            fileWindow.BindWorkbench(responseWindow.PrepareWorkbenchOwner);
            var sessionFiles = Services.GetRequiredService<SessionFileAttachmentService>();
            Services.GetRequiredService<SessionWorkspaceService>().BindAttachmentLifecycle(sessionFiles);
            viewModel.BindSessionAttachments(sessionFiles);
            attachmentWindow = new SessionAttachmentWindowController(viewModel.ReportHostInteractionFailure, sessionFiles,
                Services.GetRequiredService<SessionWorkspaceService>(),
                Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>(), fileWindow, viewModel);
            attachmentWindow.BindWorkbench(responseWindow.PrepareWorkbenchOwner);
            viewModel.BindSessionAttachmentCommands(new(Services.GetRequiredService<SessionWorkspaceService>(), sessionFiles,
                Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>(), attachmentWindow));
            attachmentCatalogue = new(viewModel, Services.GetRequiredService<SessionWorkspaceService>(), sessionFiles,
                attachmentWindow, Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>(),
                Services.GetRequiredService<ILogger<AttachmentCatalogueViewModel>>(),
                Services.GetRequiredService<SessionAttachmentCatalogueService>());
            attachmentCatalogue.BindWorkbench(responseWindow.PrepareWorkbenchOwner,
                view => responseWindow.ShowHostedView(WorkbenchActivity.Attachments, view));
            viewModel.BindPinnedModels(Services.GetRequiredService<Kora.Application.Configuration.PinnedModelService>());
            sessionsWindow = new SessionsWindowController(viewModel,
                Services.GetRequiredService<Kora.Application.Hosting.SessionWorkspaceService>(),
                Services.GetRequiredService<Kora.Application.Diagnostics.DurableEvidenceQuery>(),
                Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>(),
                Services.GetRequiredService<ILogger<SessionsViewModel>>(),
                Services.GetRequiredService<Kora.Application.Interaction.LocalEventBroker>(), detailWindow,
                Services.GetRequiredService<Kora.Application.Memory.MemoryManagementService>(), attachmentWindow,
                Services.GetRequiredService<Kora.Application.Configuration.SessionProviderProfileConfigurationService>(),
                Services.GetRequiredService<SessionConversationService>(),
                Services.GetRequiredService<ScopedInstructionUseBroker>(),
                Services.GetRequiredService<SessionInstructionScopeCommandService>(),
                Services.GetRequiredService<SessionInstructionScopeBroker>(),
                Services.GetRequiredService<Kora.Application.Dependencies.VerifiedLocalHandoffOperation>(),
                Services.GetRequiredService<SessionRetentionApplyService>(),
                new ExactAnswerExportWindowController(
                    new Kora.Windows.Presentation.WindowsExactAnswerExportWriter(
                        Services.GetRequiredService<Kora.Core.Dependencies.IApplicationDataPaths>(),
                        Services.GetRequiredService<ILogger<Kora.Windows.Presentation.WindowsExactAnswerExportWriter>>()),
                    Services.GetRequiredService<Kora.Core.Auditing.ISecurityAuditLog>(),
                    Services.GetRequiredService<ILogger<Kora.Application.Presentation.ExactAnswerExportReview>>(),
                    ExactAnswerExportWindowController.SelectDestinationAsync),
                Services.GetRequiredService<Kora.Application.Configuration.DetailPresentationConfigurationService>(),
                Services.GetRequiredService<Kora.Application.Presentation.DetailsOfferService>(),
                knowledgeSources: CreateSessionKnowledgeSources(viewModel),
                screenshots: Services.GetRequiredService<Kora.Application.Hosting.SessionScreenshotReader>());
            sessionsWindow.Bind();
            viewModel.BindSessionKnowledgeSourceOpener(sessionsWindow);
            sessionsWindow.McpCapabilityObserved = inventory => customizations?.ObserveMcpCapabilities(inventory);
            responseWindow.PrepareDetailsHost = sessionsWindow.PrepareDetailsHost;
            viewModel.BindSessionRetentionCommands(Services.GetRequiredService<SessionRetentionCommandService>(),
                sessionsWindow.OpenRetentionReviewAsync);
            sessionsWindow.CreateInteraction = (state, owner) =>
            {
                var primary = responseWindow.PrepareSessions(state, owner);
                primary.SessionView.BindAttachmentCatalogue(attachmentCatalogue.Open);
                primary.SessionView.BindSidebarMotion(primary, hostViewModel, Services.GetRequiredService<Func<Kora.Core.Presentation.IMotionPreferenceSource>>()());
                conversationQuestionWorkbench = primary;
                questionWindow.BindSessionWorkbench(primary);
                return primary;
            };
            BindSessionRouting(viewModel);
            ConversationShutdownGuard.Bind(viewModel, sessionsWindow, sessionRouting, evidenceWindow);
            BindApplicationLifecycle(viewModel, nativeQuestions);
            sessionsWindow.ConversationQuestions = questionWindow;
            sessionsWindow.OpenPermissionGrants = (target, name, admitted) => exactGrants?.Open(target, admitted, name);
            sessionsWindow.SynchronizePermissionGrants = () => exactGrants?.SynchronizeSessionAdmission();
            workspaceSurfaceCommands = new(viewModel,
                Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>(),
                sessionsWindow);
            workspaceSurfaceCommands.Bind();
            workspaceSurfaceCommands.BindManagement(settingsWindow, customizations, evidenceWindow);
            BindPickerOpeners(viewModel);
            var localEvents = Services.GetRequiredService<Kora.Application.Interaction.LocalEventBroker>();
            Services.GetRequiredService<SessionWorkspaceService>().BindLocalEvents(localEvents);
            viewModel.BindLocalEvents(localEvents);
            var sessionRetention = Services.GetRequiredService<SessionRetentionService>();
            Services.GetRequiredService<SessionWorkspaceService>().BindRetention(sessionRetention);
            sessionRetention.Revoking += sessionsWindow.RevokeSession;
            sessionRetention.Revoking += session => Avalonia.Threading.Dispatcher.UIThread.Invoke(() => detailWindow.RevokeSession(session));
            sessionRetention.Revoking += viewModel.RevokeSessionPresentation;
            sessionRetention.Revoking += session => attachmentWindow?.RevokeSession(session);
            var memories = Services.GetRequiredService<Kora.Application.Memory.MemoryManagementService>();
            sessionRetention.Revoking += memories.ExpireSession;
            Services.GetRequiredService<SessionWorkspaceService>().SessionRetired += Services.GetRequiredService<Kora.Application.Dependencies.ModelTurnHost>().ForgetMetrics;
            sessionRetention.Revoking += Services.GetRequiredService<Kora.Application.Dependencies.ModelTurnHost>().ForgetMetrics;
            sessionRetention.Failed += viewModel.ReportSessionRetentionFailure;
            sessionRetention.Start();
            viewModel.BindSessionCommands(Services.GetRequiredService<Kora.Application.Hosting.SessionWorkspaceService>(),
                Services.GetRequiredService<SessionRequestCommandService>(),
                Services.GetRequiredService<ConversationSearchCommandService>(),
                Services.GetRequiredService<SessionPermissionCommandService>());
            viewModel.BindRemainingWork(Services.GetRequiredService<SessionRemainingWorkCommandService>(),
                Services.GetRequiredService<SessionConversationService>(), SessionRevocation(viewModel.RevokeSessionPresentation));
            viewModel.BindSpeechSummarySuggestions(Services.GetRequiredService<SessionConversationService>(),
                Services.GetRequiredService<TimeProvider>());
            viewModel.BindPresenceActivity(Services.GetRequiredService<SessionConversationService>());
            viewModel.BindResponseReadPlanner(Services.GetRequiredService<Kora.Core.Dependencies.IModelContextRunner>(),
                Services.GetRequiredService<TimeProvider>());
            viewModel.BindSessionProviderProfiles(Services.GetRequiredService<Kora.Application.Configuration.SessionProviderProfileConfigurationService>());
            viewModel.BindMemoryCommands(memories);
            clipboardWindow = new ClipboardPreviewWindowController(viewModel);
            clipboardWindow.BindWorkbench(responseWindow.PrepareWorkbenchOwner);
            Services.GetRequiredService<Kora.Application.Context.ClipboardPermissionSourceUsePolicy>()
                .BindPresenter((proposal, generation, current, token) =>
                    string.Equals(proposal.Binding.ActionId, Kora.Application.Context.ClipboardPermissionSourceUsePolicy.ReadActionId, StringComparison.Ordinal)
                        ? questionWindow.RequestClipboardPermissionAsync(conversationQuestionWorkbench
                            ?? throw new InvalidOperationException("The original session question workbench is unavailable."),
                            proposal, generation, current, token)
                        : clipboardWindow.RequestPermissionAsync(questionWindow, proposal, generation, current, token));
            Services.GetRequiredService<Kora.Application.Screen.ScreenToolPermissionPolicy>()
                .BindPresenter((proposal, generation, current, token) =>
                    questionWindow.RequestScreenToolPermissionAsync(conversationQuestionWorkbench
                        ?? throw new InvalidOperationException("The original session question workbench is unavailable."),
                        proposal, generation, current, token));
            Services.GetRequiredService<Kora.Application.Tools.ConversationMetadataTool>()
                .BindPresenter((review, generation, current, token) =>
                    questionWindow.AskConversationAsync(conversationQuestionWorkbench
                        ?? throw new InvalidOperationException("The original session question workbench is unavailable."),
                        review.Proposal.Request, generation, review.Spec,
                        review.Proposal.ExpiresAt, current, token, metadataReview: review));
            Services.GetRequiredService<Kora.Application.Network.ConversationWebPageTool>()
                .BindPresenter((review, generation, current, token) =>
                    questionWindow.AskConversationAsync(conversationQuestionWorkbench
                        ?? throw new InvalidOperationException("The original session question workbench is unavailable."),
                        review.Proposal.Request, generation, review.Spec,
                        review.Proposal.ExpiresAt, current, token, webProposal: review.Proposal,
                        webAddress: review.Address, pageReview: review));
            var conversationMcp = new ConversationMcpPresenter(questionWindow,
                Services.GetRequiredService<McpServerConfigurationService>(),
                Services.GetRequiredService<Kora.Core.Mcp.IMcpConnectionBroker>(),
                sessionsWindow.CaptureConversationMcpSource, () => conversationQuestionWorkbench);
            Services.GetRequiredService<Kora.Application.Mcp.ConversationMcpTool>()
                .BindPresenters(conversationMcp.SelectAsync, conversationMcp.PresentAsync);
            ObservePowerShellReadiness(viewModel);
            var scriptPresenter = questionWindow;
            var scriptResults = viewModel;
            Services.GetRequiredService<Kora.Application.Scripts.ConversationScriptTool>()
                .BindPresenter((review, generation, current, token) =>
                    scriptPresenter.RequestSessionScriptPermissionAsync(review, generation, current, token),
                    () => powerShellReady,
                    report => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        if (scriptResults.CanRevealPrivatePresentation) { scriptResults.PresentScriptResult(report); }
                    }));
            copilotAccountWindow = new CopilotAccountWindowController(viewModel,
                Services.GetRequiredService<Kora.Windows.Dependencies.CopilotAccountBroker>(),
                Services.GetRequiredService<Kora.Application.Voice.AudioControlAdmission>(),
                Services.GetRequiredService<ILogger<CopilotAccountWindowController>>(),
                Services.GetRequiredService<Kora.Windows.Dependencies.CopilotRuntimeLocator>(),
                Services.GetRequiredService<Kora.Core.Network.ExternalBrowser.IExternalBrowserLauncher>());
            var copilotSettings = settingsWindow;
            copilotAccountWindow.BindSettingsHost(() => copilotSettings?.CurrentView);
            viewModel.BindFilePreview(Services.GetRequiredService<Kora.Tools.Files.LocalFilePreview>(), fileWindow,
                Services.GetRequiredService<Kora.Tools.Files.LocalFileSearch>(), fileWindow,
                Services.GetRequiredService<Kora.Tools.Files.LocalFileRefresh>());
            viewModel.BindFileAnswer(Services.GetRequiredService<Kora.Tools.Files.LocalFileAnswer>());
            viewModel.BindFolderAnswer(Services.GetRequiredService<Kora.Tools.Files.FolderAnswers.LocalFolderAnswer>());
            maintenanceWindow = new MaintenanceWindowController(viewModel,
                Services.GetRequiredService<MaintenanceViewModel>(),
                () => OwnershipBridge.IsCapabilityAdmissionOpen
                    && !OwnershipBridge.IsHandoffRecoveryRequired);
            maintenanceWindow.ShowInSettings = settingsWindow.ShowMaintenance;
            settingsWindow.Maintenance = Services.GetRequiredService<MaintenanceViewModel>();
            var maintenanceCommands = Services.GetRequiredService<MaintenanceCommands>();
            Services.GetRequiredService<MaintenanceViewModel>().BindCachedCommands(maintenanceCommands,
                () => viewModel.CanRunMaintenanceCommands);
            viewModel.BindMaintenanceCommands(maintenanceCommands);
            viewModel.BindMaintenanceUpdateTools(Services.GetRequiredService<Kora.Tools.Application.ApplicationCheckForUpdates>(),
                Services.GetRequiredService<Kora.Tools.Application.ApplicationUpgrade>());
            var host = viewModel;
            host.BindClipboardOwnershipGate(() => OwnershipBridge.IsCapabilityAdmissionOpen
                && !OwnershipBridge.IsHandoffRecoveryRequired);
            host.BindCallOwnershipGate(() => OwnershipBridge.IsPresentationAdmissionOpen,
                () => OwnershipBridge.AdmissionRevision);
            host.BindVoiceOwnershipGate(() => OwnershipBridge.IsCapabilityAdmissionOpen
                && !OwnershipBridge.IsHandoffRecoveryRequired);
            var dispatcher = Services.GetRequiredService<IUiDispatcher>();
            OwnershipBridge.BindCallbacks(
                cancellationToken => dispatcher.InvokeAsync(() =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    host.ShowApplication();
                    return Task.CompletedTask;
                }),
                async cancellationToken =>
                {
                    await dispatcher.InvokeAsync(() =>
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        desktop.Shutdown();
                        return Task.CompletedTask;
                    });
                    return true;
                },
                _ => dispatcher.InvokeAsync(() =>
                {
                    host.AbandonHandoffPreparation();
                    return Task.CompletedTask;
                }),
                async cancellationToken =>
                {
                    var prepared = false;
                    await dispatcher.InvokeAsync(async () =>
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        prepared = await host.TryPrepareHandoffAsync();
                        cancellationToken.ThrowIfCancellationRequested();
                    });
                    return prepared;
                });
            // Device changes seen before desktop ownership was ready are checked now.
            StartProviderCatalogue(host);
            automations = Services.GetRequiredService<AutomationScheduler>();
            automationPrivacy = Services.GetRequiredService<IWindowsPrivacyObservationService>();
            automationPrivacy.Changed += OnAutomationPrivacyChanged;
            OwnershipBridge.AdmissionChanged += OnAutomationAdmissionChanged;
            automations.Start();
            StartKnowledgeSourceRefresh(host);
            host.RetryDeferredMicrophoneRefresh();
            desktopLifetime = new(viewModel, () => desktop.Shutdown(),
                Services.GetRequiredService<ILogger<DesktopLifetimeController>>());
            BindInstallerShutdown(host, dispatcher, desktop);
            desktop.Exit += OnDesktopExit;
            StartupTimings?.Mark(StartupPhase.DesktopFrameworkInitialization);
            // Background priority runs after the shown windows have laid out and rendered.
            Avalonia.Threading.Dispatcher.UIThread.Post(static () =>
            {
                if (StartupTimings is { } timings)
                {
                    timings.Mark(StartupPhase.StartupUiIdle);
                    timings.WriteTo(Services.GetRequiredService<ILoggerFactory>().CreateLogger("Kora.Desktop"));
                    StartupTimings = null;
                }
                StartupRetention?.Start();
            }, Avalonia.Threading.DispatcherPriority.Background);
        }

        base.OnFrameworkInitializationCompleted();
    }

    // Remaining work owns the subscriptions. Deliver revocation on the UI thread before the caller observes completion.
    internal static Action<HostId<SessionIdentity>> SessionRevocation(Action<HostId<SessionIdentity>> revoke) =>
        session => Avalonia.Threading.Dispatcher.UIThread.Invoke(() => revoke(session));

    private async Task ApplyStartupPresentationAsync()
    {
        var host = viewModel ?? throw new InvalidOperationException("The startup presentation host is unavailable.");
        manualStartupPresentation ??= new(Services.GetRequiredService<StartupPresentationConfigurationService>(),
            host, (expanded, admitted) => (sessionsWindow ?? throw new InvalidOperationException("The startup workspace is unavailable."))
                .ShowStartupWorkspace(expanded, admitted));
        try
        {
            var showInitialResponse = !host.IsListening && host.IsPresenceDisplayEnabled
                && host.IsVisualResponseVisible && !string.IsNullOrWhiteSpace(host.ResponseTitle);
            await manualStartupPresentation.ApplyAsync(AppliesStartupPresentation, CancellationToken.None, showInitialResponse);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or OperationCanceledException)
        {
            DesktopLog.Error(logger!, exception, "Applying confirmed manual startup presentation");
            host.ReportHostInteractionFailure($"{AssistantNameDisplay.Current.Name} couldn't show its windows the way your startup setting asks. Open them from the tray icon instead.");
        }
        Services.GetRequiredService<MaintenanceViewModel>().InitializeConfiguredChecks();
    }

    private void OnAutomationPrivacyChanged(object? sender, WindowsPrivacyChangedEventArgs args)
    {
        if (args.Previous.SessionState != args.Current.SessionState || args.Reason.HasFlag(WindowsPrivacyChangeReason.Power))
        { automations?.RequestCheck(); knowledgeSourceRefresh?.Recheck(); }
    }

    private void OnAutomationAdmissionChanged(object? sender, EventArgs args)
    {
        automations?.RequestCheck();
        knowledgeSourceRefresh?.Recheck();
    }

    private void OnDesktopExit(object? sender, ControlledApplicationLifetimeExitEventArgs eventArgs)
        => HostRequestRunner.Run(RequestOrigin.HostSystem, DisposeDesktopControllers,
            HostActivityLayer.Desktop, HostOperation.Recovery);

    internal void DisposeDesktopControllers()
    {
        if (automationPrivacy is not null)
        {
            automationPrivacy.Changed -= OnAutomationPrivacyChanged;
            automationPrivacy = null;
            OwnershipBridge.AdmissionChanged -= OnAutomationAdmissionChanged;
        }
        // Program joins this same shutdown task before disposing the provider or releasing ownership.
        if (automations is not null) { _ = automations.StopAsync(); automations = null; }
        StopKnowledgeSourceRefresh();
        UnbindProviderCatalogue();
        globalPushToTalk?.Dispose();
        GlobalPttQuiescence = globalPushToTalk?.Quiescence ?? GlobalPttQuiescence;
        globalPushToTalk = null;
        assistantWindowTitles?.Dispose();
        assistantWindowTitles = null;
        desktopLifetime?.Dispose();
        desktopLifetime = null;
        installerShutdownHost?.BindInstallerShutdown(null);
        installerShutdownHost?.BindExitRefusalReporter(null);
        installerShutdownHost = null;
        presenceRendererTimer.Stop();
        presenceRendererTimer.Tick -= OnPresenceRendererTick;
        presenceWindows?.Stop();
        applicationLifecycle?.Dispose();
        applicationLifecycle = null;
        rendererSwitchContext = null;
        DisposeHandoffPresentation();
        OwnershipBridge.UnbindCallbacks();
        if (logger is not null)
        {
            DesktopLog.Information(logger, "Shutting down the Kora desktop application");
        }
        if (viewModel is not null)
        {
            viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            typographyBinding?.Dispose();
            typographyBinding = null;
            viewModel.PrivacyClosureRequested -= OnPrivacyClosureRequested;
            viewModel = null;
        }
        systemTray?.Dispose();
        customizations?.Dispose();
        customizations = null;
        knowledgeSources?.Dispose();
        knowledgeSources = null;
        instructionUse?.Dispose();
        instructionUse = null;
        promptParameters?.Dispose();
        promptParameters = null;
        systemTray = null;
        settingsWindow?.Dispose();
        settingsWindow = null;
        documentationWindow?.Dispose();
        documentationWindow = null;
        detailWindow?.Dispose();
        DetailPreferenceQuiescence = detailWindow?.JoinPreferenceReadsAsync() ?? Task.CompletedTask;
        detailWindow = null;
        DetailPreferenceQuiescence = Task.WhenAll(DetailPreferenceQuiescence,
            responseWindow?.DisposeAsync().AsTask() ?? Task.CompletedTask);
        speechCaptionWindow?.Dispose();
        speechCaptionWindow = null;
        responseWindow = null;
        exactGrants?.Dispose();
        exactGrants = null;
        questionWindow?.Dispose();
        questionWindow = null;
        evidenceWindow?.Dispose();
        evidenceWindow = null;
        bundledFixedActions?.Dispose();
        bundledFixedActions = null;
        sharedSkillSources?.Dispose();
        sharedSkillInvocation?.Dispose();
        sharedSkillSources = null;
        workspaceSurfaceCommands?.Dispose();
        workspaceSurfaceCommands = null;
        sessionRouting?.Dispose();
        sessionRouting = null;
        sessionsWindow?.Dispose();
        sessionsWindow = null;
        attachmentCatalogue?.Dispose();
        attachmentCatalogue = null;
        attachmentWindow?.Dispose();
        attachmentWindow = null;
        clipboardWindow?.Dispose();
        clipboardWindow = null;
        copilotAccountWindow?.Dispose();
        copilotAccountWindow = null;
        fileWindow?.Dispose();
        fileWindow = null;
        maintenanceWindow?.Dispose();
        maintenanceWindow = null;
    }

    private void ObservePowerShellReadiness(MainViewModel main) =>
        powerShellReady = main.PowerShellDependency?.Readiness == Kora.Core.Dependencies.DependencyReadiness.Ready;

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (string.Equals(eventArgs.PropertyName, nameof(MainViewModel.PowerShellDependency), StringComparison.Ordinal)
            && viewModel is not null)
        { ObservePowerShellReadiness(viewModel); }
        if (string.Equals(eventArgs.PropertyName, nameof(MainViewModel.AssistantName), StringComparison.Ordinal)
            && viewModel is not null)
        {
            AssistantNameDisplay.Current.Update(viewModel.AssistantName);
        }
        if (string.Equals(eventArgs.PropertyName, nameof(MainViewModel.IsNativePresenceRenderer), StringComparison.Ordinal)
            && viewModel is not null && presenceWindows is not null)
        {
            PresenceSwitchTiming.Mark(PresenceSwitchPhase.DesktopRequest);
            rendererTimingFirstTick = true;
            presenceWindows.Request(viewModel.IsNativePresenceRenderer);
            if (presenceWindows.HasPendingChange)
            {
                rendererSwitchContext = HostActivity.CaptureContinuation(HostActivityLayer.Desktop,
                    HostOperation.Presentation, RequestOrigin.LocalUi);
                viewModel.ReportPresenceRendererStatus(
                    "Animation mode saved. Waiting for startup, dragging and open dialogs to finish.");
                presenceRendererTimer.Start();
                PresenceSwitchTiming.Mark(PresenceSwitchPhase.TimerStarted);
            }
            else
            {
                presenceRendererTimer.Stop();
                rendererSwitchContext = null;
                viewModel.ReportPresenceRendererStatus(viewModel.IsNativePresenceRenderer
                    ? "Experimental animation mode selected." : "Standard animation mode selected.");
            }
        }
        if (string.Equals(
            eventArgs.PropertyName,
            nameof(MainViewModel.ThemeMode),
            StringComparison.Ordinal)
            && viewModel is not null)
        {
            ApplyThemeMode(viewModel.ThemeMode);
        }

    }

    private void OnPrivacyClosureRequested(object? sender, EventArgs eventArgs)
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            foreach (var window in desktop.Windows.ToArray())
            {
                window.Hide();
            }
        }
    }

    private void ApplyThemeMode(ApplicationThemeMode mode)
    {
        RequestedThemeVariant = mode switch
        {
            ApplicationThemeMode.System => ThemeVariant.Default,
            ApplicationThemeMode.Light => ThemeVariant.Light,
            ApplicationThemeMode.Dark => ThemeVariant.Dark,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "The appearance theme is invalid."),
        };
        if (logger is not null)
        {
            DesktopLog.Information(logger, "Application appearance theme updated");
        }
    }
}
