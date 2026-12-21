using Avalonia.Controls;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.Diagnostics;
using Kora.Application.Interaction;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class LocalEventBrokerWindowTests
{
    [WindowsFact]
    public async Task ComposedNoticeCommandsConfirmTheSameSelectedSessionsQuietChoice()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Storage.InitializeAsync();
            await WindowsSqliteSessionWorkspaceTests.FinishAsync(f.Storage, HostTaskState.Succeeded);
            using var native = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
            await native.InitializeAsync();
            await using var broker = f.Broker();
            var sink = new WindowsSqliteEvidenceSink(f.Storage.Paths);
            sink.Initialize();
            var evidence = new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), f.Access, f.Storage.Time,
                NullLogger<DurableEvidenceQuery>.Instance);
            SessionsViewModel? viewer = null;
            ResponseWindow? primary = null;
            using var controller = new SessionsWindowController(native.Main,
                WindowsSqliteSessionWorkspaceTests.Service(f.Storage, f.Access), evidence, f.Access,
                NullLogger<SessionsViewModel>.Instance, broker)
            {
                CreateInteraction = (state, owner) =>
                {
                    viewer = state;
                    primary = new(native.Main);
                    primary.AttachSessions(state, owner, static () => { });
                    return primary;
                },
            };
            controller.Bind();
            await controller.ShowInteractionAsync(true, static () => true);
            primary!.SessionView.ShowReviewTarget(activity: true);
            try
            {
                await viewer!.RefreshAsync();
                await viewer.SelectAsync(viewer.Sessions.Single());
                await native.Main.RunChatCommandAsync("Kora, quiet routine notices for this run");
                broker.RoutineQuiet.Enabled.Should().BeFalse();
                native.Main.Transcript.Should().Contain("confirm notice choice");
                await native.Main.RunChatCommandAsync("Kora, confirm notice choice");
                broker.RoutineQuiet.Enabled.Should().BeTrue(native.Main.Transcript);
                await native.Main.RunChatCommandAsync("Kora, turn routine quiet off");
                await native.Main.RunChatCommandAsync("Kora, confirm notice choice");
                broker.RoutineQuiet.Enabled.Should().BeFalse(native.Main.Transcript);
            }
            finally { primary.Close(); }
        });
    }

    [Theory]
    [InlineData("unchanged")]
    [InlineData("hidden")]
    [InlineData("choice")]
    [InlineData("selection")]
    [InlineData("host")]
    public async Task CapturedVoiceNoticeChoiceRevalidatesSurfaceSelectionAndChoiceBeforeCommit(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Storage.InitializeAsync();
            await WindowsSqliteSessionWorkspaceTests.FinishAsync(f.Storage, HostTaskState.Succeeded);
            await using var broker = f.Broker();
            var viewer = f.Viewer(broker);
            await viewer.RefreshAsync();
            await viewer.SelectAsync(viewer.Sessions.Single());
            var window = new ChatTestWindow(viewer);
            window.ShowActivity();
            try
            {
                var target = viewer.CaptureNoticeVoiceCommand(NoticeVoiceCommand.Operation.Quiet, () => true, () => true)!;
                target.Readback.Should().Contain("Selected session:").And.Contain("across sessions").And.Contain("no backlog replay");
                var before = broker.RoutineQuiet.Revision;
                if (change is "hidden") { window.Hide(); window.Show(); }
                if (change is "choice") { await viewer.ClearRoutineQuietAsync(); }
                if (change is "selection") { await viewer.SelectAsync(null); }
                var tasks = f.Storage.Count("host_tasks");
                var apply = () => target.ApplyAsync(RequestOrigin.ActivatedVoice, () => change is not "host");
                if (change is "unchanged")
                {
                    await apply();
                    broker.RoutineQuiet.Enabled.Should().BeTrue();
                    f.Audits.Where(item => item.ActionId is "local-event.routine-quiet.on")
                        .Should().HaveCount(2).And.OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
                }
                else
                {
                    await apply.Should().ThrowAsync<InvalidOperationException>();
                    broker.RoutineQuiet.Enabled.Should().BeFalse();
                    broker.RoutineQuiet.Revision.Should().Be(change is "choice" ? before + 1 : before);
                }
                f.Storage.Count("host_tasks").Should().Be(tasks);
            }
            finally { window.Close(); }
        });
    }

    [WindowsFact]
    public async Task VoiceNoticeResultDisplaysOnlyItsSelectedCanonicalAnswerWithoutSendingOrSpeakingContent()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Storage.InitializeAsync();
            await WindowsSqliteSessionWorkspaceTests.FinishAsync(f.Storage, HostTaskState.Succeeded);
            var request = new HostRequest(new(Guid.NewGuid()), f.Storage.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
            using (var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
            {
                var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
                var metadata = await f.Storage.Store.ReadMetadataAsync(request.SessionId, f.Token);
                var revision = metadata.Metadata?.Revision.Value ?? 0;
                await f.Storage.Store.RetainConversationMessageAsync(request, metadata.Authority.Generation, revision,
                    "original request marker", () => true, f.Token);
                await f.Storage.Store.BeginConversationExecutionAsync(request, provenance, revision, () => true, f.Token);
                await f.Storage.Store.CompleteConversationExecutionAsync(request, new(ModelTurnOutcome.Succeeded,
                    ModelTurnReason.ProviderOutcome, provenance, new("private answer marker", null)), () => true, f.Token);
            }
            await using var broker = f.Broker();
            var shown = 0;
            var viewer = f.Viewer(broker, open: async (content, current, resolve, token) =>
            {
                HostActivity.RequireCurrent().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                content.Source.Should().Be("private answer marker");
                content.ConversationMessage!.Request.Should().Be(request);
                current().Should().BeTrue();
                content.IsSameSnapshot(await resolve(token)).Should().BeTrue();
                shown++;
                return "Exact terminal result opened.";
            });
            await viewer.RefreshAsync();
            await viewer.SelectAsync(viewer.Sessions.Single());
            var window = new ChatTestWindow(viewer);
            window.ShowActivity();
            try
            {
                await viewer.RefreshWorkAsync();
                viewer.SelectLocalEvent(viewer.LocalEvents.Single(item => item.Event.Source == LocalEventSource.ConversationTask));
                var target = viewer.CaptureNoticeVoiceCommand(NoticeVoiceCommand.Operation.ReadExactResult, () => true, () => true)!;
                target.Readback.Should().NotContain("private answer marker").And.NotContain("original request marker");
                var tasks = f.Storage.Count("host_tasks");
                var history = await f.Storage.Store.ReadHistoryAsync(request.SessionId, null, 50, f.Token);
                await target.ApplyAsync(RequestOrigin.ActivatedVoice, () => true);
                shown.Should().Be(1);
                f.Storage.Count("host_tasks").Should().Be(tasks);
                (await f.Storage.Store.ReadHistoryAsync(request.SessionId, null, 50, f.Token)).Should().BeEquivalentTo(history);
                viewer.ConversationMessages.Should().BeEmpty();
            }
            finally { window.Close(); }
        });
    }

    [WindowsFact]
    public async Task NativeCompletionNoticeControlsStayUnavailableWithoutAnEligibleVoiceOwnerAndPreserveFocus()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Storage.InitializeAsync();
            await using var broker = f.Broker();
            var model = f.Viewer(broker);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            var window = new ChatTestWindow(model);
            window.ShowActivity();
            try
            {
                var refresh = window.FindControl<Button>("ReadQueue")!;
                refresh.Focus().Should().BeTrue();
                window.FindControl<Button>("EnableCompletionNotices")!.IsEnabled.Should().BeFalse();
                window.FindControl<Button>("DisableCompletionNotices")!.IsEnabled.Should().BeFalse();
                model.CompletionNoticeStatus.Should().Contain("aren't available");
                await model.EnableCompletionNoticesAsync();
                model.Status.Should().Contain("isn't sure whether spoken notices were changed");
                window.FocusManager!.GetFocusedElement().Should().BeSameAs(refresh);
            }
            finally { window.Close(); }
        });
    }
}