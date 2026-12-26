using System.Text.Json;

using Avalonia.Controls;
using Avalonia.Interactivity;

using AwesomeAssertions;

using Kora.Application;
using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Definitions;
using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Application.Tools;
using Kora.Application.Voice;
using Kora.Core.Artifacts;
using Kora.Core.Conversation;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionInstructionScopeWorkflowTests
{
    [Fact]
    public async Task AutomaticLabelTransitionPreservesTheInstalledInstructionButManualNamingRetiresIt()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = await Fixture.CreateAsync();
            await f.Model.NewChatAsync();
            var target = f.Model.SelectedSessionRecord!;
            await f.Scopes.ConfirmAsync(await f.Scopes.ReviewAsync(target, f.Commands.Choices.Single(),
                static () => true, static () => true, f.Storage.Token), static () => true, f.Storage.Token);
            f.Model.ComposerBody = "First guided prompt\nExact next line";
            await f.Model.SubmitConversationAsync(PromptSubmissionMode.Queue);
            var named = f.Model.SelectedSessionRecord!;
            named.Metadata!.Name.Value.Should().Be("First guided prompt");
            named.Metadata.NameSource.Should().Be(SessionNameSource.FirstPrompt);
            f.Scopes.Applies(target.Authority.SessionId).Should().BeTrue();
            f.Scopes.Status(named).Should().StartWith("Applying example");
            f.Adapter.Guidance.Should().Equal(true);
            f.Model.ConversationMessages.Should().ContainSingle().Which.AssistantResponse!.Body.Should().Be("Genuine guided local answer");
            f.Model.NameDraft = named.Metadata.Name.Value;
            await f.Model.RenameAsync();
            f.Scopes.Applies(target.Authority.SessionId).Should().BeFalse("even a same-text manual rename ends automatic applicability");
            f.Model.SelectedSessionRecord!.Metadata!.NameSource.Should().Be(SessionNameSource.Protected);
            f.Model.ComposerBody = "Next ordinary request";
            await f.Model.SubmitConversationAsync(PromptSubmissionMode.Queue);
            f.Adapter.Guidance.Should().Equal(true, false);
        });
    }

    [Fact]
    public async Task StoppingAnInstructionDuringAutomaticNamingNeverResurrectsIt()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var dispatcher = new SessionsConversationTests.DeferredConversationDispatcher();
            await using var f = await Fixture.CreateAsync(dispatcher: dispatcher);
            await f.Model.NewChatAsync();
            var target = f.Model.SelectedSessionRecord!;
            await f.Scopes.ConfirmAsync(await f.Scopes.ReviewAsync(target, f.Commands.Choices.Single(),
                static () => true, static () => true, f.Storage.Token), static () => true, f.Storage.Token);
            f.Source.BeforeRead = () =>
            {
                f.Source.BeforeRead = null;
                f.Scopes.Stop(target, RequestOrigin.LocalUi, static () => true);
                return Task.CompletedTask;
            };
            f.Model.ComposerBody = "Original user prompt";
            await f.Model.SubmitConversationAsync(PromptSubmissionMode.Queue);
            f.Scopes.Applies(target.Authority.SessionId).Should().BeFalse();
            f.Adapter.Guidance.Should().Equal(false);
            f.Model.ConversationMessages.Should().ContainSingle().Which.AssistantResponse!.Body.Should().Be("Genuine context-free answer");
            dispatcher.Drain();
            await f.Model.ReadConversationAsync();
            var stored = await f.Storage.Store.ReadMetadataAsync(target.Authority.SessionId, f.Storage.Token);
            stored.Metadata!.NameSource.Should().Be(SessionNameSource.FirstPrompt);
            var presented = f.Model.SelectedSessionRecord!;
            presented.Metadata!.NameSource.Should().Be(SessionNameSource.FirstPrompt,
                "the explicit read applies the confirmed title without waiting for a posted notification");
            presented.Metadata.Name.Value.Should().Be("Original user prompt");
            presented.Should().Be(stored);
            f.Model.NameDraft = "Unconfirmed rename";
            dispatcher.Drain();
            f.Model.SelectedSessionRecord.Should().Be(presented);
            f.Model.NameDraft.Should().Be("Unconfirmed rename");
            f.Scopes.Applies(target.Authority.SessionId).Should().BeFalse();
        });
    }

    [Fact]
    public async Task RequestOnlyProfilePreservesSessionInstructionReviewAndNeverWritesPolicy()
    {
        await using var f = await Fixture.CreateAsync(requestProfile: true);
        var target = f.Model.SelectedSessionRecord!;
        await f.Scopes.ConfirmAsync(await f.Scopes.ReviewAsync(target, f.Commands.Choices.Single(),
            static () => true, static () => true, f.Storage.Token), static () => true, f.Storage.Token);
        var commands = new SessionRequestCommandService(f.Workspace, f.Conversation, f.Access, f.Storage.Time);
        var reviewed = (await commands.ExecuteAsync(new(Kora.Core.Commands.SessionCommandOperation.RequestReview,
            target.Authority.SessionId.Value, target.Authority.Generation.Value, target.Metadata?.Revision.Value ?? 0)
        {
            RequestBody = "Exact guided input",
            RequestLocalProfile = new(ProviderService.Local, new("account"), new(1), new("model"), new("effort-next"), new("window-next")),
        }, RequestOrigin.LocalUi, static () => true, f.Storage.Token)).RequestReview!;
        f.Adapter.Guidance.Should().BeEmpty();
        var receipt = (await commands.ExecuteAsync(new(Kora.Core.Commands.SessionCommandOperation.RequestConfirm,
            target.Authority.SessionId.Value) { RequestReviewId = reviewed.Id },
            RequestOrigin.LocalUi, static () => true, f.Storage.Token)).RequestSubmission!;
        receipt.Message.AssistantResponse!.Body.Should().Be("Genuine guided local answer");
        f.Adapter.Guidance.Should().Equal(true);
        (await f.Storage.Store.ReadProviderProfile(target.Authority.SessionId, f.Storage.Token)).Revision.Should().Be(0);
        new LocalProviderProfilePreferences(f.Storage.Paths).Load().Should().BeNull();
    }

    [Fact]
    public async Task RealStoreRetainsScopedOrdinarySubmission()
    {
        await using var f = await Fixture.CreateAsync();
        var target = f.Model.SelectedSessionRecord!;
        var review = await f.Scopes.ReviewAsync(target, f.Commands.Choices.Single(), static () => true, static () => true, f.Storage.Token);
        await f.Scopes.ConfirmAsync(review, static () => true, f.Storage.Token);
        var receipt = await f.Conversation.SubmitAsync(target, "Original ordinary request", static () => true, f.Storage.Token);
        receipt.Message.AssistantResponse!.Body.Should().Be("Genuine guided local answer");
    }

    [Fact]
    public async Task NativeApplyTwoActualOrdinaryRequestsStopAndNextRequestUseExactLocalScope()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = await Fixture.CreateAsync();
            var failures = new List<string>();
            var controller = new SessionInstructionScopeController(static () => static () => true, static () => true,
                failures.Add, f.Commands, f.Scopes, () => f.Model, static () => null);
            f.Model.OpenSessionInstructionScopes = controller.Open;
            var sessions = new ChatTestWindow(f.Model);
            sessions.Show();
            try
            {
                sessions.FindControl<Button>("SessionInstructionScopes")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var scope = controller.Window!;
                f.Source.Reads.Should().Be(0);
                scope.Sources.SelectedItem = f.Commands.Choices.Single();
                scope.Review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await controller.Operation;
                scope.Preview.Text.Should().Contain(f.Source.Snapshot!.Document.Text);
                f.Storage.Count("conversation_messages").Should().Be(0);
                scope.Confirm.IsEnabled.Should().BeTrue();
                scope.Confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await controller.Operation;
                f.Storage.Count("conversation_messages").Should().Be(0);
                scope.Close();
                await controller.CloseOperation;
                f.Scopes.Status(f.Model.SelectedSessionRecord!).Should().StartWith("Applying example");
                for (var index = 0; index < 2; index++)
                {
                    f.Model.ComposerBody = "Ordinary request " + index;
                    f.Model.CanSubmitConversation.Should().BeTrue(f.Model.ConversationStatus);
                    sessions.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await sessions.Chat.Operation;
                    f.Model.ConversationStatus.Should().Be("Kora answered your message.");
                    f.Model.ConversationMessages.Should().HaveCount(index + 1, "every turn completed in this chat stays visible");
                    f.Model.ConversationMessages[^1].AssistantResponse!.Body.Should().Be("Genuine guided local answer");
                }
                f.Adapter.Guidance.Should().Equal(true, true);
                controller.Open();
                controller.Window!.Stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await controller.Operation;
                f.Model.ComposerBody = "After stop";
                await f.Model.SubmitConversationAsync();
                f.Model.ConversationMessages[^1].AssistantResponse!.Body.Should().Be("Genuine context-free answer");
                f.Adapter.Guidance.Should().Equal(true, true, false);
                f.Storage.Count("conversation_messages").Should().Be(3);
                f.Storage.Count("host_questions").Should().Be(0);
                f.Storage.Count("scoped_grants").Should().Be(0);
                failures.Should().BeEmpty();
            }
            finally { await controller.ShutdownAsync(); sessions.ClosePrivate(); }
        });
    }

    internal sealed class Fixture : IAsyncDisposable
    {
        internal InteractionStorageFixture Storage { get; } = new();
        internal WindowsSqliteSessionWorkspaceTests.Access Access { get; } = new();
        internal Source Source { get; } = new();
        internal Adapter Adapter { get; } = new();
        internal SessionWorkspaceService Workspace { get; private set; } = null!;
        internal SessionInstructionScopeBroker Scopes { get; private set; } = null!;
        internal SessionInstructionScopeCommandService Commands { get; private set; } = null!;
        internal ArtifactCatalogue Catalogue { get; private set; } = null!;
        internal InstructionRevisionCatalogue Revisions { get; private set; } = null!;
        internal SessionsViewModel Model { get; private set; } = null!;
        internal SessionConversationService Conversation { get; private set; } = null!;
        private ModelTurnHost host = null!;
        private AudioControlAdmission admission = null!;

        internal static async Task<Fixture> CreateAsync(bool requestProfile = false, IUiDispatcher? dispatcher = null)
        {
            var f = new Fixture();
            await f.Storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f.Storage);
            f.Workspace = WindowsSqliteSessionWorkspaceTests.Service(f.Storage, f.Access);
            var snapshot = f.Source.Snapshot!;
            var revisions = new InstructionRevisionCatalogue(f.Storage.Paths);
            var catalogue = new ArtifactCatalogue(revisions.Reconcile(
                [snapshot.Document.Definition with { OwnedInstructionRevision = snapshot.Revision }]));
            f.Catalogue = catalogue;
            f.Revisions = revisions;
            var sources = new ScopedInstructionUseBroker(catalogue, revisions, f.Source, f.Storage.Store, f.Access, f.Storage.Time);
            var audit = new Audit();
            f.admission = new(f.Storage.Store, f.Storage.Store, new(f.Storage.Tasks));
            var mode = new ProviderModeConfigurationService(new LocalModelProviderModePreferences(f.Storage.Paths),
                f.admission, audit);
            mode.Observe();
            f.Scopes = new(sources, f.Workspace, audit, f.Storage.Time);
            f.Commands = new(f.Scopes);
            var boundary = new Boundary();
            var dependencies = new DependencyBootstrapper([], NullLogger<DependencyBootstrapper>.Instance);
            var runtimes = new Kora.Tools.Runtime.RecordedRuntimeObservation(dependencies);
            var registry = new ReadOnlyCapabilityRegistry(boundary, new(), new(), new(boundary), new(dependencies),
                new(runtimes), new(runtimes), NullLogger<ReadOnlyCapabilityRegistry>.Instance);
            var profiles = new ProviderProfileConfigurationService(new LocalProviderProfilePreferences(f.Storage.Paths),
                new SessionsProviderProfileTests.Catalogue(f.Storage.Time), f.admission, audit, f.Storage.Time);
            f.host = new(f.Storage.Store, f.Access, boundary, registry, audit, NullLogger<ModelTurnHost>.Instance, f.Storage.Time,
                [new(ModelProviderSelection.OllamaCandidate,
                    ModelQualificationGate.LocalCandidateSelection | ModelQualificationGate.IntegratedHost,
                    f.Storage.Time.Now.AddMinutes(5), f.Adapter)], mode, requestProfile ? profiles : null,
                    requestProfile ? f.Storage.Store : null);
            var conversation = new SessionConversationService(f.Storage.Store, f.Storage.Store, f.Workspace, f.Access,
                f.host, f.Storage.Time, NullLogger<SessionConversationService>.Instance, execution: f.host,
                sessionInstructionScopes: f.Scopes);
            f.Conversation = conversation;
            var sink = new WindowsSqliteEvidenceSink(f.Storage.Paths);
            sink.Initialize();
            f.Model = new(f.Workspace, new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), f.Access,
                f.Storage.Time, NullLogger<DurableEvidenceQuery>.Instance), f.Access, NullLogger<SessionsViewModel>.Instance,
                conversation: conversation, conversationPresentationDispatcher: dispatcher);
            await f.Model.RefreshAsync();
            await f.Model.SelectAsync(f.Model.Sessions.Single());
            await f.Model.ReadConversationAsync();
            return f;
        }
        public async ValueTask DisposeAsync()
        {
            // Session creation posts a list reload; join its store read before storage is deleted.
            Model.Close();
            await Model.JoinStoreWorkAsync();
            Scopes.Dispose(); await host.DisposeAsync(); await admission.DisposeAsync(); Storage.Dispose();
        }
    }

    internal sealed class Source : IOwnedInstructionStore
    {
        internal int Reads { get; private set; }
        internal Func<Task>? BeforeRead { get; set; }
        internal OwnedInstructionSnapshot? Snapshot { get; set; } = new("example", new string('a', 48), new string('b', 48),
            ArtifactFileDocument.Parse(ArtifactFileDocument.Encode(
                "---\nkora-format: 1\nname: example\ndescription: Brief style\n---\nUse concise guidance.", false),
                ArtifactKind.Instruction, "kora-profile", "example"));
        public Task<IReadOnlyList<string>> List(CancellationToken token) => throw new NotSupportedException();
        public async Task<OwnedInstructionSnapshot?> Read(string name, CancellationToken token)
        { Reads++; if (BeforeRead is { } before) { await before(); } return Snapshot; }
        public Task<InstructionWriteResult> Write(string name, OwnedInstructionSnapshot? expected, ArtifactFileDocument? replacement,
            Func<bool> eligible, Func<Func<InstructionWriteResult>, Task<InstructionWriteResult>> commit, CancellationToken token) =>
            throw new NotSupportedException();
    }
    internal sealed class Adapter : IModelTurnAdapter
    {
        internal List<bool> Guidance { get; } = [];
        internal List<string> Contexts { get; } = [];
        public Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            CancellationToken token)
        {
            using var wire = JsonDocument.Parse(context);
            Contexts.Add(wire.RootElement.GetRawText());
            var guided = SessionsConversationTests.AssertLocalContextEvidence(wire.RootElement, provenance);
            if (guided) { wire.RootElement.GetProperty("Tools").GetArrayLength().Should().Be(0); }
            Guidance.Add(guided);
            return Task.FromResult(new ModelProviderReply(ModelTurnOutcome.Succeeded, provenance.Selection,
                new(guided ? "Genuine guided local answer" : "Genuine context-free answer", null)));
        }
    }
    private sealed class Boundary : ICapabilityHostAccess, IApplicationInfo
    { public bool IsCurrentHost => true; public string Version => "1.0.0"; }
    private sealed class Audit : ISecurityAuditLog
    { public void Write(SecurityAuditEvent auditEvent) { } }
}
