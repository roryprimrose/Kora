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
    private MicrophoneRecoveryWindowController? microphoneRecovery;
    private DocumentationWindowController? documentationWindow;
    private DetailWindowController? detailWindow;
    private ResponseWindowController? responseWindow;
    private SpeechCaptionWindowController? speechCaptionWindow;
    private QuestionWindowController? questionWindow;
    private EvidenceWindowController? evidenceWindow;
    private SkillPackagesWindowController? skillPackagesWindow;
    private OwnedInstructionEditorController? instructionEditor;
    private CustomizationWindowController? customizations;
    private PromptParameterController? promptParameters;
    private SessionsWindowController? sessionsWindow;
    private NewRequestWindowController? newRequestWindow;
    private AllWorkWindowController? allWorkWindow;
    private WorkspaceSurfaceCommandController? workspaceSurfaceCommands;
    private ClipboardPreviewWindowController? clipboardWindow;
    private CopilotAccountWindowController? copilotAccountWindow;
    private LocalFilePreviewWindowController? fileWindow;
    private SessionAttachmentWindowController? attachmentWindow;
    private AttachmentCatalogueWindowController? attachmentCatalogue;
    private MaintenanceWindowController? maintenanceWindow;
    private MainViewModel? viewModel;
    private GlobalPushToTalkBinding? globalPushToTalk;
    private ILogger<App>? logger;
    private PresenceWindowController? presenceWindows;
    private readonly DispatcherTimer presenceRendererTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private Func<HostActivity>? rendererSwitchContext;

    private AssistantWindowTitles? assistantWindowTitles;
    internal static ServiceProvider Services { get; set; } = null!;
    internal static Task DetailPreferenceQuiescence { get; private set; } = Task.CompletedTask;
    internal static Task GlobalPttQuiescence { get; private set; } = Task.CompletedTask;
    internal static bool IsManualStartup { get; set; }
    private ManualStartupPresentationController? manualStartupPresentation;
    internal DetailWindowController? Details => detailWindow;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
        => HostRequestRunner.Run(RequestOrigin.HostSystem, InitializeFramework,
            HostActivityLayer.Desktop, HostOperation.Startup);

    private void InitializeFramework()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Services.GetRequiredService<AppearanceConfigurationService>().ConfigureNativePresenceStartupDefault(
                PresenceRendererSelection.UseNative(Environment.GetEnvironmentVariable(PresenceRendererSelection.EnvironmentVariable)));
            viewModel = Services.GetRequiredService<MainViewModel>();
            globalPushToTalk = new(viewModel, Services.GetRequiredService<GlobalPttConfigurationService>(),
                new Kora.Windows.Input.GlobalPushToTalkHotkey());
            GlobalPttQuiescence = globalPushToTalk.InitializeAsync();
            Services.GetRequiredService<DesktopSessionWorkspaceAccess>().Bind(viewModel);
            viewModel.BindWebSummaryWorkflow(Services.GetRequiredService<Kora.Application.Network.WebSummaryWorkflow>());
            viewModel.BindExternalBrowserWorkflow(Services.GetRequiredService<Kora.Application.Network.ExternalBrowser.ExternalBrowserWorkflow>());
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
            viewModel.PrivacyClosureRequested += OnPrivacyClosureRequested;
            AssistantNameDisplay.Current.Update(viewModel.AssistantName);
            assistantWindowTitles ??= AssistantWindowTitles.Install(() => desktop.Windows, AssistantNameDisplay.Current);
            ApplyThemeMode(viewModel.ThemeMode);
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
            microphoneRecovery = new MicrophoneRecoveryWindowController(viewModel,
                Services.GetRequiredService<ILogger<MicrophoneRecoveryWindow>>());
            var captionView = new SpeechCaptionWindow(viewModel);
            speechCaptionWindow = new SpeechCaptionWindowController(viewModel, captionView,
                new AvaloniaCaptionDisplaySource(captionView.Screens));
            settingsWindow = new SettingsWindowController(
                viewModel,
                Services.GetRequiredService<ILogger<SettingsWindowController>>(),
                microphoneRecovery.Open, speechCaptionWindow);
            settingsWindow.BindLocalEvaluation(Services.GetRequiredService<Kora.Windows.Dependencies.WindowsOllamaEvaluationSource>(),
                Services.GetRequiredService<Kora.Application.Voice.AudioControlAdmission>());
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
                detailWindow);
            responseWindow = new ResponseWindowController(
                viewModel,
                Services.GetRequiredService<ILogger<ResponseWindowController>>(), detailWindow,
                Services.GetRequiredService<Kora.Core.Configuration.IWorkbenchPlacementPreferences>());
            settingsWindow.BindWorkbench(responseWindow.PrepareWorkbenchOwner,
                view => responseWindow.ShowHostedView(WorkbenchActivity.Settings, view));
            Services.GetRequiredService<Kora.Application.Dependencies.ModelTurnHost>()
                .BindSettingsNavigation(viewModel.ShowSettingFilterAsync);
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
            viewModel.BindTurnCheckIns(Kora.Application.ViewModels.MainViewModel.TurnCheckInPort.For(
                Services.GetRequiredService<Kora.Application.Hosting.SessionConversationService>()));
            viewModel.BindDetailsOfferPriority(() => !nativeQuestions.IsWaiting);
            nativeQuestions.BindPrivateRevision(() => Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>().ControlRevision);
            nativeQuestions.BindClipboardAnswers(model => new QuestionClipboardAnswer(model,
                Services.GetRequiredService<Kora.Core.Context.IPlainTextClipboardReader>(),
                Services.GetRequiredService<Kora.Application.Context.ClipboardExplanationAdmission>(),
                Services.GetRequiredService<Kora.Windows.Storage.WindowsSqliteHostInteractionStore>(),
                viewModel.CaptureLocalFilePresentationEligibility, () => viewModel.CallObservation,
                () => Services.GetRequiredService<DesktopInstanceOwnershipBridge>().AdmissionRevision,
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
                () => Services.GetRequiredService<DesktopInstanceOwnershipBridge>().IsCapabilityAdmissionOpen
                    && !Services.GetRequiredService<DesktopInstanceOwnershipBridge>().IsHandoffRecoveryRequired,
                Services.GetRequiredService<ILogger<QuestionWindowController>>(),
                () => Services.GetRequiredService<DesktopInstanceOwnershipBridge>().AdmissionRevision);
            skillPackagesWindow = new SkillPackagesWindowController(viewModel,
                () => Services.GetRequiredService<DesktopInstanceOwnershipBridge>().IsReady
                    && !Services.GetRequiredService<DesktopInstanceOwnershipBridge>().IsHandoffRecoveryRequired,
                Services.GetRequiredService<ILogger<SkillPackagesWindowController>>(),
                new NativeDetailRenderer(Services.GetRequiredService<ILogger<NativeDetailRenderer>>()),
                Services.GetRequiredService<Kora.Application.Skills.SharedSkillDiscoveryService>(),
                Services.GetRequiredService<ILogger<SharedSkillSourcesWindowController>>());
            skillPackagesWindow.BindWorkbench(responseWindow.PrepareWorkbenchOwner,
                view => responseWindow.ShowHostedView(WorkbenchActivity.SkillPackages, view),
                view => responseWindow.ShowHostedView(WorkbenchActivity.SharedSkills, view));
            BindBundledRuntimeSetup();
            viewModel.BindSkillReviewNavigation(skillPackagesWindow,
                () => Services.GetRequiredService<DesktopInstanceOwnershipBridge>().AdmissionRevision);
            BindSharedSkillInvocation(viewModel, skillPackagesWindow);
            BindAgentRuns(viewModel);
            BindCustomizationDiscovery(viewModel);
            instructionEditor = new(viewModel,
                Services.GetRequiredService<Kora.Application.Definitions.OwnedInstructionEditorActions>(),
                Services.GetRequiredService<Kora.Application.Definitions.InstructionSaveWorkflow>(),
                Services.GetRequiredService<ArtifactCatalogueReloadService>(),
                Services.GetRequiredService<Kora.Core.Dependencies.IApplicationDataPaths>(),
                () => Services.GetRequiredService<DesktopInstanceOwnershipBridge>().IsReady
                    && !Services.GetRequiredService<DesktopInstanceOwnershipBridge>().IsHandoffRecoveryRequired,
                () => Services.GetRequiredService<DesktopInstanceOwnershipBridge>().AdmissionRevision,
                Services.GetRequiredService<ILogger<OwnedInstructionEditorController>>(),
                Services.GetRequiredKeyedService<Kora.Application.Definitions.OwnedInstructionEditorActions>(Kora.Core.Artifacts.ArtifactKind.Prompt),
                Services.GetRequiredKeyedService<Kora.Application.Definitions.InstructionSaveWorkflow>(Kora.Core.Artifacts.ArtifactKind.Prompt),
                Services.GetRequiredService<Kora.Application.Definitions.ProfileInstructionForkWorkflow>(),
                refinement: Services.GetRequiredService<Kora.Application.Definitions.OwnedInstructionRefinementService>(),
                saveQuestions: questionWindow,
                profileOriginals: Services.GetRequiredService<Kora.Application.Definitions.ProfileInstructionEditorWorkflow>(),
                dictation: viewModel.BindComposerDictation(Services.GetRequiredService<ILogger<Kora.Application.Voice.ComposerDictationService>>()));
            instructionEditor.Bind();
            var instructionResponses = responseWindow ?? throw new InvalidOperationException("Instruction authoring requires the owning response workbench.");
            instructionEditor.BindWorkbench(instructionResponses.PrepareWorkbenchOwner,
                view => instructionResponses.ShowHostedView(WorkbenchActivity.InstructionEditor, view));
            customizations = new(viewModel,
                Services.GetRequiredService<Kora.Application.Definitions.CustomizationManagementService>(),
                Services.GetRequiredService<Kora.Application.Definitions.CustomizationAuthoringService>(),
                Services.GetRequiredService<Kora.Core.Artifacts.ArtifactCatalogue>(),
                Services.GetRequiredService<ArtifactCatalogueReloadService>(),
                () => Services.GetRequiredService<DesktopInstanceOwnershipBridge>().IsReady
                    && !Services.GetRequiredService<DesktopInstanceOwnershipBridge>().IsHandoffRecoveryRequired,
                () => Services.GetRequiredService<DesktopInstanceOwnershipBridge>().AdmissionRevision,
                Services.GetRequiredService<ILogger<CustomizationWindowController>>(), agentAuthoring!.Add,
                Services.GetRequiredService<McpServerConfigurationService>(),
                Services.GetRequiredService<ArtifactDirectoryConfigurationService>(),
                Services.GetRequiredService<SessionConversationService>(),
                () => ActivatorUtilities.CreateInstance<Kora.Application.Definitions.CopilotCustomizationWorkflow>(Services),
                () => ActivatorUtilities.CreateInstance<Kora.Application.Definitions.HostedCustomizationWorkflow>(Services,
                    Kora.Core.Providers.ProviderService.Claude));
            customizations.Bind();
            customizations.BindWorkbench(responseWindow.PrepareWorkbenchOwner,
                view => responseWindow.ShowHostedView(WorkbenchActivity.Customizations, view));
            responseWindow.OpenCustomizations = customizations.Open;
            BindInstructionUse(viewModel);
            promptParameters = new(viewModel, Services.GetRequiredService<Kora.Core.Artifacts.ArtifactCatalogue>(),
                Services.GetRequiredService<Kora.Application.Definitions.PromptConversationSubmission>(),
                () => Services.GetRequiredService<DesktopInstanceOwnershipBridge>().IsReady
                    && !Services.GetRequiredService<DesktopInstanceOwnershipBridge>().IsHandoffRecoveryRequired,
                () => Services.GetRequiredService<DesktopInstanceOwnershipBridge>().AdmissionRevision,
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
                Services.GetRequiredService<Kora.Application.Definitions.OwnedInstructionEditorActions>().SuspendReviewedUse();
            viewModel.PrivacyClosureRequested += (_, _) =>
                Services.GetRequiredKeyedService<Kora.Application.Definitions.OwnedInstructionEditorActions>(Kora.Core.Artifacts.ArtifactKind.Prompt)
                    .SuspendReviewedUse();
            viewModel.BindOwnedInstructionFreshnessWithCancellation((candidate, token) =>
            {
                var ownership = Services.GetRequiredService<DesktopInstanceOwnershipBridge>().AdmissionRevision;
                var eligible = viewModel.CaptureInstructionEditorEligibility();
                var actions = candidate.Kind == Kora.Core.Artifacts.ArtifactKind.Prompt
                    ? Services.GetRequiredKeyedService<Kora.Application.Definitions.OwnedInstructionEditorActions>(Kora.Core.Artifacts.ArtifactKind.Prompt)
                    : Services.GetRequiredService<Kora.Application.Definitions.OwnedInstructionEditorActions>();
                return actions
                    .IsCurrent(candidate, () => eligible()
                        && Services.GetRequiredService<DesktopInstanceOwnershipBridge>().AdmissionRevision == ownership, token);
            });
            viewModel.BindFileArtifactFreshness((candidate, token) =>
            {
                var ownership = Services.GetRequiredService<DesktopInstanceOwnershipBridge>().AdmissionRevision;
                var eligible = viewModel.CaptureInstructionEditorEligibility();
                return Services.GetRequiredService<ArtifactCatalogueReloadService>().IsCurrentAsync(candidate,
                    () => eligible() && Services.GetRequiredService<DesktopInstanceOwnershipBridge>().AdmissionRevision == ownership, token);
            });
            systemTray = new SystemTrayController(
                viewModel,
                Services.GetRequiredService<ILogger<SystemTrayController>>(),
                () => evidenceWindow?.Open(),
                () => sessionsWindow?.Open(),
                microphoneRecovery.Open,
                () => newRequestWindow?.Open(),
                () => customizations.Open());
            settingsWindow.EditOwnedInstructions = () => instructionEditor.Open();
            settingsWindow.InspectSkillPackages = () => skillPackagesWindow.Open();
            settingsWindow.InspectExactGrants = () => exactGrants?.Open();
            settingsWindow.ReviewLocalVersion = () => questionWindow.ReviewVersionAsync(GetPresenceOwner());
            settingsWindow.ReturnToVersionQuestion = () => questionWindow.ReturnToCurrentQuestionAsync(GetPresenceOwner());
            evidenceWindow = new EvidenceWindowController(viewModel,
                Services.GetRequiredService<Kora.Application.Diagnostics.DurableEvidenceQuery>(),
                Services.GetRequiredService<Kora.Core.Diagnostics.IEvidenceQueryAccess>(),
                Services.GetRequiredService<ILogger<EvidenceViewModel>>(),
                Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>(),
                CreateEvidenceAnswers(), Services.GetRequiredService<TimeProvider>(),
                Services.GetRequiredService<Kora.Application.Diagnostics.GitHubIssueReportWorkflow>(),
                Services.GetRequiredService<Kora.Core.Hosting.IApplicationInfo>(),
                new EvidencePageExportWindowController(
                    new Kora.Windows.Presentation.WindowsEvidencePageExportWriter(
                        Services.GetRequiredService<Kora.Core.Dependencies.IApplicationDataPaths>(),
                        Services.GetRequiredService<ILogger<Kora.Windows.Presentation.WindowsEvidencePageExportWriter>>()),
                    Services.GetRequiredService<Kora.Core.Auditing.ISecurityAuditLog>(),
                    Services.GetRequiredService<ILogger<Kora.Application.Diagnostics.EvidencePageExportReview>>(),
                    EvidencePageExportWindowController.SelectDestinationAsync));
            evidenceWindow.Bind();
            evidenceWindow.BindWorkbench(responseWindow.PrepareWorkbenchOwner,
                view => responseWindow.ShowHostedView(WorkbenchActivity.Audit, view));
            responseWindow.OpenEvidence = evidenceWindow.Open;
            BindSettingInspection(settingsWindow);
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
            sessionsWindow.McpCapabilityObserved = inventory => customizations?.ObserveMcpCapabilities(inventory);
            sessionsWindow.CreateInteraction = (state, owner) =>
                responseWindow.PrepareSessions(state, owner, sessionsWindow.Open);
            responseWindow.PrepareDetailsHost = sessionsWindow.PrepareDetailsHost;
            viewModel.BindSessionRetentionCommands(Services.GetRequiredService<SessionRetentionCommandService>(),
                sessionsWindow.OpenRetentionReviewAsync);
            newRequestWindow = new(viewModel, Services.GetRequiredService<SessionWorkspaceService>(),
                Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>(),
                () => Services.GetRequiredService<NewRequestComposer>(), sessionsWindow,
                Services.GetRequiredService<IUiDispatcher>());
            newRequestWindow.BindDictation(Services.GetRequiredService<ILogger<Kora.Application.Voice.ComposerDictationService>>());
            newRequestWindow.Bind();
            newRequestWindow.BindWorkbench(responseWindow.PrepareWorkbenchOwner,
                view => responseWindow.ShowHostedView(WorkbenchActivity.NewRequest, view));
            BindSessionRouting(viewModel);
            ConversationShutdownGuard.Bind(viewModel, newRequestWindow, sessionsWindow, sessionRouting, evidenceWindow);
            BindApplicationLifecycle(viewModel, nativeQuestions);
            sessionsWindow.ConversationQuestions = questionWindow;
            sessionsWindow.OpenNewRequest = newRequestWindow.Open;
            sessionsWindow.OpenRetainedAttachments = attachmentCatalogue.Open;
            sessionsWindow.OpenPermissionGrants = (target, admitted) => exactGrants?.Open(target, admitted);
            sessionsWindow.SynchronizePermissionGrants = () => exactGrants?.SynchronizeSessionAdmission();
            sessionsWindow.ReviewOriginalMessageReuse = newRequestWindow.ReviewOriginalReuseAsync;
            allWorkWindow = new AllWorkWindowController(viewModel,
                Services.GetRequiredService<SessionWorkspaceService>(),
                Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>(),
                Services.GetRequiredService<ILogger<AllWorkViewModel>>(), sessionsWindow);
            allWorkWindow.Bind();
            allWorkWindow.BindWorkbench(responseWindow.PrepareWorkbenchOwner,
                view => responseWindow.ShowHostedView(WorkbenchActivity.Work, view));
            responseWindow.OpenWork = allWorkWindow.Open;
            sessionsWindow.OpenAllWork = allWorkWindow.Open;
            workspaceSurfaceCommands = new(viewModel,
                Services.GetRequiredService<Kora.Core.Storage.ISessionWorkspaceAccess>(),
                allWorkWindow, sessionsWindow);
            workspaceSurfaceCommands.Bind();
            workspaceSurfaceCommands.BindManagement(settingsWindow, customizations, evidenceWindow);
            BindPickerOpeners(viewModel);
            var localEvents = Services.GetRequiredService<Kora.Application.Interaction.LocalEventBroker>();
            Services.GetRequiredService<SessionWorkspaceService>().BindLocalEvents(localEvents);
            viewModel.BindLocalEvents(localEvents);
            var sessionRetention = Services.GetRequiredService<SessionRetentionService>();
            Services.GetRequiredService<SessionWorkspaceService>().BindRetention(sessionRetention);
            sessionRetention.Revoking += sessionsWindow.RevokeSession;
            sessionRetention.Revoking += newRequestWindow.RevokeSession;
            sessionRetention.Revoking += session => Avalonia.Threading.Dispatcher.UIThread.Invoke(() => detailWindow.RevokeSession(session));
            sessionRetention.Revoking += viewModel.RevokeSessionPresentation;
            sessionRetention.Revoking += session => attachmentWindow?.RevokeSession(session);
            var memories = Services.GetRequiredService<Kora.Application.Memory.MemoryManagementService>();
            sessionRetention.Revoking += memories.ExpireSession;
            Services.GetRequiredService<SessionWorkspaceService>().SessionLifecycleChanged += viewModel.RevokeSessionPresentation;
            Services.GetRequiredService<SessionWorkspaceService>().SessionRetired += viewModel.RevokeSessionPresentation;
            Services.GetRequiredService<SessionWorkspaceService>().SessionRetired += Services.GetRequiredService<Kora.Application.Dependencies.ModelTurnHost>().ForgetMetrics;
            sessionRetention.Revoking += Services.GetRequiredService<Kora.Application.Dependencies.ModelTurnHost>().ForgetMetrics;
            sessionRetention.Failed += viewModel.ReportHostInteractionFailure;
            sessionRetention.Start();
            viewModel.BindSessionCommands(Services.GetRequiredService<Kora.Application.Hosting.SessionWorkspaceService>(),
                Services.GetRequiredService<SessionRequestCommandService>(),
                Services.GetRequiredService<ConversationSearchCommandService>(),
                Services.GetRequiredService<SessionPermissionCommandService>());
            viewModel.BindRemainingWork(Services.GetRequiredService<SessionRemainingWorkCommandService>(),
                Services.GetRequiredService<SessionConversationService>());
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
                        ? questionWindow.RequestClipboardPermissionAsync(null, proposal, generation, current, token)
                        : clipboardWindow.RequestPermissionAsync(questionWindow, proposal, generation, current, token));
            Services.GetRequiredService<Kora.Application.Screen.ScreenToolPermissionPolicy>()
                .BindPresenter((proposal, generation, current, token) =>
                    questionWindow.RequestScreenToolPermissionAsync(null, proposal, generation, current, token));
            Services.GetRequiredService<Kora.Application.Tools.ConversationMetadataTool>()
                .BindPresenter((review, generation, current, token) =>
                    questionWindow.AskConversationAsync(null, review.Proposal.Request, generation, review.Spec,
                        review.Proposal.ExpiresAt, current, token, metadataReview: review));
            Services.GetRequiredService<Kora.Application.Network.ConversationWebPageTool>()
                .BindPresenter((review, generation, current, token) =>
                    questionWindow.AskConversationAsync(null, review.Proposal.Request, generation, review.Spec,
                        review.Proposal.ExpiresAt, current, token, webProposal: review.Proposal,
                        webAddress: review.Address, pageReview: review));
            var conversationMcp = new ConversationMcpPresenter(questionWindow,
                Services.GetRequiredService<McpServerConfigurationService>(),
                Services.GetRequiredService<Kora.Core.Mcp.IMcpConnectionBroker>(),
                sessionsWindow.CaptureConversationMcpSource);
            Services.GetRequiredService<Kora.Application.Mcp.ConversationMcpTool>()
                .BindPresenters(conversationMcp.SelectAsync, conversationMcp.PresentAsync);
            copilotAccountWindow = new CopilotAccountWindowController(viewModel,
                Services.GetRequiredService<Kora.Windows.Dependencies.CopilotAccountBroker>(),
                Services.GetRequiredService<Kora.Application.Voice.AudioControlAdmission>(),
                Services.GetRequiredService<ILogger<CopilotAccountWindowController>>(),
                Services.GetRequiredService<Kora.Windows.Dependencies.CopilotRuntimeLocator>(),
                Services.GetRequiredService<Kora.Core.Network.ExternalBrowser.IExternalBrowserLauncher>());
            copilotAccountWindow.BindWorkbench(responseWindow.PrepareWorkbenchOwner);
            viewModel.BindFilePreview(Services.GetRequiredService<Kora.Tools.Files.LocalFilePreview>(), fileWindow,
                Services.GetRequiredService<Kora.Tools.Files.LocalFileSearch>(), fileWindow,
                Services.GetRequiredService<Kora.Tools.Files.LocalFileRefresh>());
            viewModel.BindFileAnswer(Services.GetRequiredService<Kora.Tools.Files.LocalFileAnswer>());
            viewModel.BindFolderAnswer(Services.GetRequiredService<Kora.Tools.Files.FolderAnswers.LocalFolderAnswer>());
            maintenanceWindow = new MaintenanceWindowController(viewModel,
                Services.GetRequiredService<MaintenanceViewModel>(),
                () => Services.GetRequiredService<DesktopInstanceOwnershipBridge>().IsCapabilityAdmissionOpen
                    && !Services.GetRequiredService<DesktopInstanceOwnershipBridge>().IsHandoffRecoveryRequired);
            var maintenanceCommands = Services.GetRequiredService<MaintenanceCommands>();
            Services.GetRequiredService<MaintenanceViewModel>().BindCachedCommands(maintenanceCommands,
                () => viewModel.CanRunMaintenanceCommands);
            viewModel.BindMaintenanceCommands(maintenanceCommands);
            viewModel.BindMaintenanceUpdateTools(Services.GetRequiredService<Kora.Tools.Application.ApplicationCheckForUpdates>(),
                Services.GetRequiredService<Kora.Tools.Application.ApplicationUpgrade>());
            var host = viewModel;
            var ownershipBridge = Services.GetRequiredService<DesktopInstanceOwnershipBridge>();
            host.BindClipboardOwnershipGate(() => ownershipBridge.IsCapabilityAdmissionOpen
                && !ownershipBridge.IsHandoffRecoveryRequired);
            host.BindCallOwnershipGate(() => ownershipBridge.IsReady
                && !ownershipBridge.IsHandoffRecoveryRequired,
                () => ownershipBridge.AdmissionRevision);
            host.BindVoiceOwnershipGate(() => ownershipBridge.IsCapabilityAdmissionOpen
                && !ownershipBridge.IsHandoffRecoveryRequired);
            var dispatcher = Services.GetRequiredService<IUiDispatcher>();
            ownershipBridge.BindCallbacks(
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
            desktopLifetime = new(viewModel, () => desktop.Shutdown(),
                Services.GetRequiredService<ILogger<DesktopLifetimeController>>());
            BindInstallerShutdown(host, dispatcher, desktop);
            desktop.Exit += OnDesktopExit;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private async Task ApplyStartupPresentationAsync()
    {
        var host = viewModel ?? throw new InvalidOperationException("The startup presentation host is unavailable.");
        manualStartupPresentation ??= new(Services.GetRequiredService<StartupPresentationConfigurationService>(),
            host, admitted => (sessionsWindow ?? throw new InvalidOperationException("The startup workspace is unavailable."))
                .ShowStartupWorkspace(admitted));
        try { await manualStartupPresentation.ApplyAsync(IsManualStartup, CancellationToken.None); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or OperationCanceledException)
        {
            DesktopLog.Error(logger!, exception, "Applying confirmed manual startup presentation");
            host.ReportHostInteractionFailure("Manual startup presentation unavailable. Inspect saved intent and audit before manual recovery. " + exception.Message);
        }
#if DEBUG
        Services.GetRequiredService<SettingOverrideArguments>().ShowStartup(host);
#endif
        Services.GetRequiredService<MaintenanceViewModel>().InitializeConfiguredChecks();
    }

    private void OnDesktopExit(object? sender, ControlledApplicationLifetimeExitEventArgs eventArgs)
        => HostRequestRunner.Run(RequestOrigin.HostSystem, DisposeDesktopControllers,
            HostActivityLayer.Desktop, HostOperation.Recovery);

    internal void DisposeDesktopControllers()
    {
        globalPushToTalk?.Dispose();
        GlobalPttQuiescence = globalPushToTalk?.Quiescence ?? GlobalPttQuiescence;
        globalPushToTalk = null;
        assistantWindowTitles?.Dispose();
        assistantWindowTitles = null;
        desktopLifetime?.Dispose();
        desktopLifetime = null;
        installerShutdownHost?.BindInstallerShutdown(null);
        installerShutdownHost = null;
        presenceRendererTimer.Stop();
        presenceRendererTimer.Tick -= OnPresenceRendererTick;
        presenceWindows?.Stop();
        applicationLifecycle?.Dispose();
        applicationLifecycle = null;
        rendererSwitchContext = null;
        DisposeHandoffPresentation();
        Services.GetRequiredService<DesktopInstanceOwnershipBridge>().UnbindCallbacks();
        if (logger is not null)
        {
            DesktopLog.Information(logger, "Shutting down the Kora desktop application");
        }
        if (viewModel is not null)
        {
            viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            viewModel.PrivacyClosureRequested -= OnPrivacyClosureRequested;
            viewModel = null;
        }
        systemTray?.Dispose();
        instructionEditor?.Dispose();
        customizations?.Dispose();
        customizations = null;
        instructionEditor = null;
        instructionUse?.Dispose();
        instructionUse = null;
        promptParameters?.Dispose();
        promptParameters = null;
        systemTray = null;
        settingsWindow?.Dispose();
        settingsWindow = null;
        microphoneRecovery?.Dispose();
        microphoneRecovery = null;
        documentationWindow?.Dispose();
        documentationWindow = null;
        detailWindow?.Dispose();
        DetailPreferenceQuiescence = detailWindow?.JoinPreferenceReadsAsync() ?? Task.CompletedTask;
        detailWindow = null;
        responseWindow?.Dispose();
        DetailPreferenceQuiescence = Task.WhenAll(DetailPreferenceQuiescence,
            responseWindow?.PlacementOperation ?? Task.CompletedTask);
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
        skillPackagesWindow?.Dispose();
        sharedSkillInvocation?.Dispose();
        skillPackagesWindow = null;
        workspaceSurfaceCommands?.Dispose();
        workspaceSurfaceCommands = null;
        allWorkWindow?.Dispose();
        allWorkWindow = null;
        sessionRouting?.Dispose();
        sessionRouting = null;
        sessionsWindow?.Dispose();
        sessionsWindow = null;
        newRequestWindow?.Dispose();
        newRequestWindow = null;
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

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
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
