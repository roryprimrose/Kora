using Avalonia.Controls;

using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Application.Tools;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed partial class SessionsConversationTests
{
    private const string ModelUnavailableStatus = "The selected model wasn't available. Check the available models in Settings > Models.";

    [Fact]
    public async Task NativeComposerActualProductionHostRetainsExactMessageAndReportsUnavailableWithoutLegacyRuntimeFallback()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var model = composed.Model;
            await using var hosted = await OpenHostedActionAsync(model);
            model.SelectedSessionRecord!.Authority.SessionId.Should().Be(f.Request.SessionId);
            const string body = "  exact native user message e\u0301🙂\r\n ending  ";
            var composer = hosted.Chat.FindControl<TextBox>("SessionComposer")!;
            composer.IsEffectivelyEnabled.Should().BeTrue();
            composer.Text = body;
            model.ComposerBody.Should().Be(body);
            model.CanSubmitConversation.Should().BeTrue();
            ClickHostedAction(hosted.Chat, "SubmitMessage");
            await hosted.Chat.Operation;
            model.ConversationStatus.Should().Be(ModelUnavailableStatus);
            hosted.Chat.FindControl<TextBlock>("ConversationStatusMessage")!.Text.Should().Be(model.ConversationStatus);
            model.ComposerBody.Should().BeEmpty();
            composer.Text.Should().BeNullOrEmpty();
            var saved = (await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token)).Messages.Single();
            saved.Body.Should().Be(body);
            saved.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
            saved.Reason.Should().Be(ModelTurnReason.UnregisteredModel);
            composed.Audit.Events.Should().NotBeEmpty();
            f.Count("host_questions").Should().Be(0);
            f.Count("scoped_grants").Should().Be(0);
            model.ConversationStatus.Should().NotContain("answer:").And.NotContain("Succeeded");
        });
    }

    [Fact]
    public async Task DirtySessionSwitchRetainsSeparateExactBuffersWithoutDecisionSaveOrSubmission()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var original = f.Request.SessionId;
        f.Request = InteractionStorageFixture.NewRequest();
        await f.AdmitAsync(newSession: true);
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single(entry => entry.Authority.SessionId == original));
        await model.ReadConversationAsync();
        model.ComposerBody = "unsaved original-session buffer";
        model.DecideComposerDraft = () => throw new InvalidOperationException("Switching topics must not prompt.");
        await model.SelectAsync(model.Sessions.Single(entry => entry.Authority.SessionId != original));
        model.SelectedSessionRecord!.Authority.SessionId.Should().NotBe(original);
        model.ComposerBody.Should().BeEmpty();
        model.ComposerBody = "second topic input";
        await model.SelectAsync(model.Sessions.Single(entry => entry.Authority.SessionId == original));
        model.ComposerBody.Should().Be("unsaved original-session buffer");
        await model.SelectAsync(model.Sessions.Single(entry => entry.Authority.SessionId != original));
        model.ComposerBody.Should().Be("second topic input");
        var saved = await f.Store.ReadConversationDraftAsync(original, f.Token);
        saved.Draft.Body.Should().BeNull();
        f.Count("conversation_messages").Should().Be(0);
        model.Close();
    }

    [Fact]
    public async Task PrivacyClosingClearsPrivateDraftAndLateControlsWithoutImplicitSaveOrSubmission()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var model = composed.Model;
            await using var hosted = await OpenHostedActionAsync(model);
            model.SelectedSessionRecord!.Authority.SessionId.Should().Be(f.Request.SessionId);
            var composer = hosted.Chat.FindControl<TextBox>("SessionComposer")!;
            composer.IsEffectivelyEnabled.Should().BeTrue();
            composer.Text = "private unsaved buffer";
            model.ComposerBody.Should().Be("private unsaved buffer");
            hosted.Revoke();
            await hosted.CloseOperation;
            composer.Text.Should().BeNullOrEmpty();
            composer.IsEnabled.Should().BeFalse();
            model.ComposerBody.Should().BeEmpty();
            model.ConversationMessages.Should().BeEmpty();
            model.CanSubmitConversation.Should().BeFalse();
            (await f.Store.ReadConversationDraftAsync(f.Request.SessionId, f.Token)).Draft.Revision.Should().Be(0);
            f.Count("conversation_messages").Should().Be(0);
        });
    }

    [Fact]
    public async Task OpeningAConversationRestoresItsSavedUnsentTextOnceWithoutWritesOrSubmission()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var saved = await WindowsSqliteConversationTests.Save(f,
            await f.Store.ReadConversationDraftAsync(f.Request.SessionId, f.Token), "existing saved text");
        var audits = WindowsSqliteConversationTests.AuditText(f);
        var retention = await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token);
        await using var composed = new Composition(f);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        await model.ReadConversationAsync();
        model.ComposerBody.Should().Be("existing saved text");
        model.ComposerDirty.Should().BeTrue();
        model.ShowsConversationStatus.Should().BeFalse("restoring is routine and needs no notice");
        model.ComposerBody = "new unsent input";
        await model.ReadConversationAsync();
        model.ComposerBody.Should().Be("new unsent input", "restoring never overwrites text being written");
        model.ComposerBody = string.Empty;
        await model.ReadConversationAsync();
        model.ComposerBody.Should().BeEmpty("once restored, the text in this run is what counts");
        (await f.Store.ReadConversationDraftAsync(f.Request.SessionId, f.Token)).Should().Be(saved);
        (await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token)).Should().Be(retention);
        WindowsSqliteConversationTests.AuditText(f).Should().Be(audits);
        f.Count("conversation_messages").Should().Be(0);
        f.Count("host_questions").Should().Be(0);
        model.Close();
    }

    [Fact]
    public async Task InvalidBodyRefusalLeavesMemoryEditableAndNeverCreatesARequestOrImplicitSave()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        model.ComposerBody = new string('x', 4097);
        await model.SubmitConversationAsync();
        model.CanCompose.Should().BeTrue();
        model.ComposerBody.Length.Should().Be(4097);
        f.Count("conversation_messages").Should().Be(0);
        model.ComposerBody = "corrected original message";
        await model.SubmitConversationAsync();
        f.Count("conversation_messages").Should().Be(1);
        model.ConversationStatus.Should().Be(ModelUnavailableStatus);
    }

    [Fact]
    public async Task DetectedCredentialRefusalKeepsOnlyMemoryDraftForCorrectionAndNoSaveAnywayRoute()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        await model.ReadConversationAsync();
        const string candidate = "password=synthetic-native-correction-only";
        model.ComposerBody = candidate;
        model.ComposerBody.AsSpan().SequenceEqual(candidate.AsSpan()).Should().BeTrue();
        model.CanCompose.Should().BeTrue();
        f.Count("conversation_drafts").Should().Be(0);
        await model.SubmitConversationAsync();
        f.Count("conversation_messages").Should().Be(0);
        model.ComposerBody.AsSpan().SequenceEqual(candidate.AsSpan()).Should().BeTrue();
        model.ConversationStatus.Contains(candidate, StringComparison.Ordinal).Should().BeFalse();
        model.ComposerBody = "corrected ordinary message";
        await model.SubmitConversationAsync();
        f.Count("conversation_messages").Should().Be(1);
    }

    [Fact]
    public async Task SelectedSessionChangeAtPhysicalSubmissionCommitCannotRetargetBodyOrLoseOriginalMemoryBuffer()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var original = f.Request.SessionId;
        f.Request = InteractionStorageFixture.NewRequest();
        await f.AdmitAsync(newSession: true);
        await WindowsSqliteConversationTests.FinishInitial(f);
        SessionsViewModel? subject = null;
        Kora.Core.Storage.SessionWorkspaceEntry? other = null;
        f.Reopen(new SelectionCheckpoint(() => subject!.SelectAsync(other).IsCompletedSuccessfully.Should().BeTrue()));
        await f.Store.InitializeAsync(f.Token);
        await using var composed = new Composition(f);
        subject = composed.Model;
        await subject.RefreshAsync();
        other = subject.Sessions.Single(entry => entry.Authority.SessionId != original);
        await subject.SelectAsync(subject.Sessions.Single(entry => entry.Authority.SessionId == original));
        subject.ComposerBody = "original addressed memory-only buffer";
        await subject.SubmitConversationAsync();
        f.Count("conversation_messages").Should().Be(0);
        subject.SelectedSessionRecord!.Authority.SessionId.Should().Be(original);
        subject.ComposerBody.Should().Be("original addressed memory-only buffer");
        subject.CanSubmitConversation.Should().BeFalse();
        await subject.SubmitConversationAsync();
        f.Count("conversation_messages").Should().Be(0, "a stale original submission must remain held without replay");
        subject.SelectedSessionRecord!.Authority.SessionId.Should().Be(original);
        subject.ComposerBody.Should().Be("original addressed memory-only buffer");
    }

    private sealed class SelectionCheckpoint(Action changed) : IHostInteractionTransactionCheckpoint
    {
        public void BeforeAudit(Microsoft.Data.Sqlite.SqliteConnection connection, Microsoft.Data.Sqlite.SqliteTransaction transaction) { }
        public void BeforeCommit(Microsoft.Data.Sqlite.SqliteConnection connection, Microsoft.Data.Sqlite.SqliteTransaction transaction) => changed();
    }

    private sealed class Composition : IAsyncDisposable
    {
        private readonly AudioControlAdmission admission;
        private readonly ModelTurnHost turns;
        private readonly ModelTurnHost? managementTurns;
        internal RemainingWorkManagement? Management { get; }
        private readonly Kora.Application.Memory.MemoryManagementService? memories;
        internal WindowsSqliteSessionWorkspaceTests.Access Access { get; } = new();
        internal AuditLog Audit { get; } = new();
        internal SessionsViewModel Model { get; }
        internal SessionWorkspaceService Workspace { get; }
        internal SessionConversationService Conversation { get; }
        internal ModelTurnHost Turns => turns;
        internal VerifiedLocalHandoffOperation? LocalHandoff { get; }
        internal ModelHandoffPresentation? HandoffPresentation { get; }
        internal ModelProviderHandoffWorkflow? HandoffWorkflow { get; }
        internal Kora.Application.Memory.MemoryManagementService Memories =>
            memories ?? throw new InvalidOperationException("Memory context was not composed for this fixture.");

        internal Composition(InteractionStorageFixture f,
            Func<Kora.Core.Presentation.AdmittedDetailContent, Func<bool>,
                Func<CancellationToken, Task<Kora.Core.Presentation.AdmittedDetailContent>>, CancellationToken, Task<string>>? openDetail = null,
            ISessionWorkspaceStore? conversationReader = null,
            Action<HostId<SessionIdentity>>? revokeDetails = null,
            IModelTurnAdapter? adapter = null, AppearanceConfigurationService? appearance = null,
            Func<ISessionWorkspaceAccess, ScopedInstructionUseBroker>? instructionFactory = null,
            bool memoryContext = false,
            SpeechConfigurationService? speech = null,
            Kora.Application.Communication.CallCommunicationPolicy? speechPolicy = null,
            Kora.Core.Network.IWebPageTransport? pageTransport = null,
            ISessionAnswerPlayback? answerPlayback = null,
            ICopilotTurnRuntime? copilot = null,
            McpServerConfigurationService? mcpConfiguration = null,
            Kora.Core.Mcp.IMcpConnectionBroker? mcpBroker = null,
            Kora.Application.Mcp.McpReadOnlyPolicy? mcpEffects = null,
            PlaybackVolumeConfigurationService? volume = null, bool localFirst = false,
            HandoffCatalogue? localFirstCatalogue = null, IProviderCapabilityCatalogue? localRequestCatalogue = null,
            Kora.Core.Memory.IMemoryStore? memoryStore = null, ISessionWorkspaceStore? workspaceReader = null,
            bool management = false, IModelTurnAdapter? managementAdapter = null,
            ISessionWorkspaceStore? conversationControlStore = null, ISessionConversationStore? conversationStore = null,
            Action<Kora.Application.Tools.ConversationMetadataTool>? metadata = null,
            Action<Kora.Application.Network.ConversationWebPageTool>? conversationPage = null,
            Action<Kora.Application.Mcp.ConversationMcpTool>? conversationMcp = null,
            Kora.Core.Scripts.IScriptHost? scriptHost = null,
            Action<Kora.Application.Scripts.ConversationScriptTool>? conversationScript = null,
            Func<ProviderProfileTuple, ProviderCapabilityCatalogue, ProviderProfileTuple?>? upgradeLegacyThinking = null,
            ModelProviderSelection? localSelection = null, TimeProvider? contentSearchTime = null,
            ICopilotConversationToolAdmission? copilotToolAdmission = null,
            Func<HostedTransmissionReviewService, IModelProviderRegistrationSource>? providerFactory = null)
        {
            var workspace = workspaceReader is null ? WindowsSqliteSessionWorkspaceTests.Service(f, Access)
                : new SessionWorkspaceService(workspaceReader, new(f.Tasks), Access, NullLogger<SessionWorkspaceService>.Instance);
            Workspace = workspace;
            admission = new(f.Store, f.Store, new(f.Tasks));
            var mode = new ProviderModeConfigurationService(new LocalModelProviderModePreferences(f.Paths), admission, Audit);
            mode.Observe();
            var profilePreferences = new LocalProviderProfilePreferences(f.Paths);
            var catalogue = localRequestCatalogue ?? (localFirst ? localFirstCatalogue ?? new HandoffCatalogue(f) : copilot is null
                    ? new UnavailableProviderCapabilityCatalogue(new Installed(), f.Time) : new CopilotCatalogue(f));
            var profiles = new ProviderProfileConfigurationService(profilePreferences, catalogue, admission, Audit, f.Time, upgradeLegacyThinking);
            var dependencies = new DependencyBootstrapper([], NullLogger<DependencyBootstrapper>.Instance);
            var boundary = new HostBoundary();
            var runtimes = new Kora.Tools.Runtime.RecordedRuntimeObservation(dependencies);
            var registry = new ReadOnlyCapabilityRegistry(boundary, new(), new(), new(boundary), new(dependencies),
                new(runtimes), new(runtimes), NullLogger<ReadOnlyCapabilityRegistry>.Instance);
            if (copilot is not null)
            {
                new LocalModelProviderModePreferences(f.Paths).Save(localFirst ? ModelProviderMode.LocalFirst : ModelProviderMode.HostedPreferred);
                mode.Observe();
                new LocalProviderProfilePreferences(f.Paths).Save(localFirst
                    ? new(ProviderService.Local, [HandoffCatalogue.Local, CopilotCatalogue.Profile])
                    : new(ProviderService.Copilot, [CopilotCatalogue.Profile]));
            }
            Reviews = new(Audit, f.Time);
            turns = providerFactory is not null
                ? new(f.Store, Access, boundary, registry, Audit, NullLogger<ModelTurnHost>.Instance, f.Time,
                    [], mode, profiles, f.Store, providerFactory(Reviews), hostedReviews: Reviews)
                : localFirst
                ? new(f.Store, Access, boundary, registry, Audit, NullLogger<ModelTurnHost>.Instance, f.Time,
                    [new(ModelProviderSelection.OllamaCandidate,
                        ModelQualificationGate.LocalCandidateSelection | ModelQualificationGate.IntegratedHost,
                        f.Time.Now.AddMinutes(5), adapter ?? throw new InvalidOperationException("The local handoff test needs its actual local adapter.")),
                    new(ModelProviderSelection.CopilotCandidate,
                        ModelQualificationGate.DotNetFinalRequest | ModelQualificationGate.AllPathLifecycle
                            | ModelQualificationGate.ExecutionAccount | ModelQualificationGate.IntegratedHost,
                        f.Time.Now.AddMinutes(5), new CopilotModelTurnAdapter(copilot
                            ?? throw new InvalidOperationException("The handoff test needs a final-egress runtime."), Reviews, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance))],
                    mode, profiles, f.Store, hostedReviews: Reviews)
                : copilot is not null
                ? new(f.Store, Access, boundary, registry, Audit, NullLogger<ModelTurnHost>.Instance, f.Time,
                    [new(ModelProviderSelection.CopilotCandidate,
                        ModelQualificationGate.DotNetFinalRequest | ModelQualificationGate.AllPathLifecycle
                            | ModelQualificationGate.ExecutionAccount | ModelQualificationGate.IntegratedHost,
                        f.Time.Now.AddMinutes(5), new CopilotModelTurnAdapter(copilot, Reviews, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance))],
                    mode, profiles, f.Store, hostedReviews: Reviews)
                : adapter is null
                ? new(f.Store, Access, boundary, registry, Audit, NullLogger<ModelTurnHost>.Instance, f.Time, mode, profiles, f.Store)
                : new(f.Store, Access, boundary, registry, Audit, NullLogger<ModelTurnHost>.Instance, f.Time,
                    [new(localSelection ?? ModelProviderSelection.OllamaCandidate,
                        ModelQualificationGate.LocalCandidateSelection | ModelQualificationGate.IntegratedHost,
                        f.Time.Now.AddMinutes(5), adapter)], mode,
                        localRequestCatalogue is null ? null : profiles,
                        localRequestCatalogue is null ? null : f.Store);
            var conversationWorkspace = conversationReader is null ? workspace
                : new SessionWorkspaceService(conversationReader, new(f.Tasks), Access, NullLogger<SessionWorkspaceService>.Instance);
            var metadataTool = metadata is null ? null
                : new Kora.Application.Tools.ConversationMetadataTool(conversationWorkspace, f.Store, f.Store, f.Time);
            if (metadataTool is not null) { metadata!(metadataTool); }
            var pageTool = conversationPage is null ? null : new Kora.Application.Network.ConversationWebPageTool(
                new(pageTransport ?? throw new InvalidOperationException("A fresh page test requires its network seam."), Audit),
                f.Store, f.Time);
            if (pageTool is not null) { conversationPage!(pageTool); }
            var mcpTool = conversationMcp is null ? null : new Kora.Application.Mcp.ConversationMcpTool(
                mcpConfiguration ?? throw new InvalidOperationException("A fresh MCP test requires its source configuration."),
                mcpBroker ?? throw new InvalidOperationException("A fresh MCP test requires its transport seam."),
                mcpEffects ?? throw new InvalidOperationException("A fresh MCP test requires its exact effect mapping."),
                f.Store, f.Store, Access, Audit, f.Time);
            if (mcpTool is not null) { conversationMcp!(mcpTool); }
            var scriptTool = conversationScript is null ? null : new Kora.Application.Scripts.ConversationScriptTool(
                new(scriptHost ?? throw new InvalidOperationException("A model script test requires its script host."),
                    f.Authorization, Audit), f.Time);
            if (scriptTool is not null) { conversationScript!(scriptTool); }
            var conversation = new SessionConversationService(conversationStore ?? f.Store, conversationControlStore ?? f.Store, conversationWorkspace, Access, turns, f.Time,
                NullLogger<SessionConversationService>.Instance, execution: turns, cancellationAudit: Audit, interactions: f.Store,
                webPageAction: pageTransport is null ? null : new(pageTransport, Audit),
                mcpConfiguration: mcpConfiguration, mcpBroker: mcpBroker, mcpEffects: mcpEffects,
                explicitTaskCoordinator: new(f.Tasks), metadataTool: metadataTool, conversationPageTool: pageTool,
                conversationMcpTool: mcpTool, conversationScriptTool: scriptTool, copilotToolAdmission: copilotToolAdmission);
            Conversation = conversation;
            if (management)
            {
                managementTurns = new(f.Store, Access, boundary, registry, Audit, NullLogger<ModelTurnHost>.Instance, f.Time,
                    [new(ModelProviderSelection.OllamaCandidate, managementAdapter is null ? ModelQualificationGate.None
                        : ModelQualificationGate.LocalCandidateSelection | ModelQualificationGate.IntegratedHost,
                        f.Time.Now.AddMinutes(5), managementAdapter)], mode);
                var answers = new SessionConversationService(f.Store, f.Store, workspace, Access, managementTurns, f.Time,
                    NullLogger<SessionConversationService>.Instance, execution: managementTurns);
                Management = new(conversation, answers, workspace, Access, f.Time, NullLogger<RemainingWorkManagement>.Instance);
            }
            if (localFirst)
            {
                f.Store.BindAuthorizationPolicyGate(new HandoffPolicyGate(Access));
                var workflow = new ModelProviderHandoffWorkflow(turns, f.Questions, Audit,
                    NullLogger<ModelProviderHandoffWorkflow>.Instance, new(f.Store, f.Time), f.Store);
                HandoffWorkflow = workflow;
                LocalHandoff = new(workflow, turns, conversation, f.Store, f.Store, f.Time);
                HandoffPresentation = new(workflow);
            }
            memories = memoryContext ? new(workspace, f.Store, Access, boundary, memoryStore ?? f.Store, Audit,
                NullLogger<Kora.Application.Memory.MemoryAdmissionService>.Instance, f.Time) : null;
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            Model = new(workspace, new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), Access, f.Time,
                NullLogger<DurableEvidenceQuery>.Instance), Access, NullLogger<SessionsViewModel>.Instance,
                memories: memories, conversation: conversation, openConversationDetail: openDetail, revokeConversationDetails: revokeDetails,
                reviewAppearanceSuggestion: appearance is null ? null : (message, eligible, validate, token) =>
                    AppearanceSuggestionReview.ReviewAsync(appearance, message, eligible, validate, token),
                confirmAppearanceSuggestion: appearance is null ? null : (review, token) => review.ConfirmAsync(token),
                instructionUse: instructionFactory?.Invoke(Access),
                reviewSpeechSummarySuggestion: speech is null ? null : (message, eligible, validate, token) =>
                    SpeechSummarySuggestionReview.ReviewAsync(speech,
                        speechPolicy ?? throw new InvalidOperationException("Test speech policy is required."),
                        f.Time, message, eligible, validate, token),
                confirmSpeechSummarySuggestion: speech is null ? null : (review, token) => review.ConfirmAsync(token),
                answerReads: answerPlayback is null ? null : new(workspace, answerPlayback),
                reviewPlaybackVolumeSuggestion: volume is null ? null : (message, eligible, validate, token) =>
                    PlaybackVolumeSuggestionReview.ReviewAsync(volume,
                        speechPolicy ?? throw new InvalidOperationException("Test volume call policy is required."),
                        f.Time, message, eligible, validate, token),
                confirmPlaybackVolumeSuggestion: volume is null ? null : (review, token) => review.ConfirmAsync(token),
                localHandoff: LocalHandoff, providers: localRequestCatalogue is null ? null
                    : new(workspace, f.Store, profilePreferences, catalogue, f.Time,
                        NullLogger<SessionProviderProfileConfigurationService>.Instance, profiles), workManagement: Management,
                contentSearchTime: contentSearchTime);
        }
        internal HostedTransmissionReviewService Reviews { get; }
        public async ValueTask DisposeAsync()
        {
            Model.Close();
            await Model.JoinStoreWorkAsync();
            if (Management is not null) { await Management.DisposeAsync(); }
            if (managementTurns is not null) { await managementTurns.DisposeAsync(); }
            await Conversation.DisposeAsync();
            if (memories is not null) { await memories.DisposeAsync(); }
            await turns.DisposeAsync();
            await admission.DisposeAsync();
        }
    }

    private sealed class HostBoundary : ICapabilityHostAccess, IApplicationInfo
    {
        public bool IsCurrentHost => true;
        public string Version => "1.0.0";
    }
    private sealed class Installed : ILocalProviderInstallationObservation
    {
        public Task<LocalProviderInstallation> ObserveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(LocalProviderInstallation.Installed);
    }
    private sealed class AuditLog : ISecurityAuditLog
    {
        internal RequestOrigin ExpectedOrigin { get; set; } = RequestOrigin.LocalUi;
        internal List<SecurityAuditEvent> Events { get; } = [];
        public void Write(SecurityAuditEvent auditEvent)
        {
            HostActivity.RequireCurrent().Request.Origin.Should().Be(ExpectedOrigin);
            Events.Add(auditEvent);
        }
    }
}
