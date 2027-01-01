using Avalonia.Controls;

using AwesomeAssertions;

using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;
using Kora.Windows.IntegrationTests.Audio;
using Kora.NativeUxFixture;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionDispositionReviewControllerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectedDispositionUsesBoundRowAndCannotConfirmAfterOwnerCloses(bool closeOwner)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var f = new NativeUxFixtureSession(parent);
            await f.InitializeAsync();
            await using var controller = new SessionsWindowController(f.Main, f.Sessions, f.Evidence, f.Access, NullLogger<SessionsViewModel>.Instance);
            controller.Bind();
            ChatTestWindow.Bind(controller, f.Main);
            ResponseWindow? window = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<ResponseWindow>((view, _) => window = view);
            await controller.ShowInteractionAsync(true, static () => true);
            var model = (SessionsViewModel)window!.SessionView.DataContext!;
            await model.RefreshAsync();
            var target = model.Sessions.Single(row => row.Authority.SessionId == f.LifecycleTarget!.SessionId);
            await model.SelectAsync(target);
            f.Main.CommandText = "review session disposition selected";
            await f.Main.RunTypedCommand.ExecuteAsync();
            model.CanConfirmDisposition.Should().BeTrue();
            window.SessionView.FindControl<SessionDeleteQuestion>("DeleteQuestion")!.IsEffectivelyVisible.Should().BeTrue();
            model.SelectedSessionRecord.Should().Be(target);
            (await f.Interactions.ReadHistoryAsync(target.Authority.SessionId, null, 50, f.Token)).Disposed.Should().BeFalse();
            if (closeOwner) { window.Close(); }
            f.Main.CommandText = "confirm session disposition selected";
            await f.Main.RunTypedCommand.ExecuteAsync();
            (await f.Interactions.ReadHistoryAsync(target.Authority.SessionId, null, 50, f.Token)).Disposed.Should().Be(!closeOwner);
            f.Main.ResponseTitle.Should().Be(closeOwner ? "Session disposition review unavailable." : "Session disposition confirmed.");
            if (!closeOwner) { window.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ControllerDisposalJoinsAutomaticSelectionEvenAfterItsWindowCloses(bool closeOwner) =>
        HeadlessSession.RunAsync(async () =>
        {
            var token = TestContext.Current.CancellationToken;
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var controller = new SessionsWindowController(fixture.Main, fixture.Sessions, fixture.Evidence,
                fixture.Access, NullLogger<SessionsViewModel>.Instance);
            controller.Bind();
            ChatTestWindow.Bind(controller, fixture.Main);
            ResponseWindow? window = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<ResponseWindow>((view, _) => window = view);
            await controller.ShowInteractionAsync(true, static () => true);
            var model = (SessionsViewModel)window!.SessionView.DataContext!;
            window.SessionView.DataContext = null;
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Task selection = Task.CompletedTask;
            model.BindAutomaticChatSelection(_ => selection = HoldStoreAsync());
            try
            {
                model.RevokeSessionPresentation(fixture.LifecycleTarget!.SessionId);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
                if (closeOwner) { window.Close(); }
                var disposal = controller.DisposeAsync().AsTask();
                disposal.IsCompleted.Should().BeFalse("retired automatic selection still owns the interaction database");
                model.CanRead.Should().BeFalse();
                model.Sessions.Should().BeEmpty();
                Directory.Exists(fixture.LocalRoot).Should().BeTrue();
                release.TrySetResult();
                await disposal.WaitAsync(TimeSpan.FromSeconds(10), token);
                selection.IsCompleted.Should().BeTrue();
                model.SelectedSessionRecord.Should().BeNull();
                model.Sessions.Should().BeEmpty("late store completion cannot disclose retired session rows");
                fixture.Dispose();
                Directory.Exists(fixture.LocalRoot).Should().BeFalse();
            }
            finally
            {
                release.TrySetResult();
                await selection.WaitAsync(TimeSpan.FromSeconds(10), token);
                await controller.DisposeAsync();
            }

            async Task HoldStoreAsync()
            {
                using var held = new FileStream(Path.Combine(fixture.LocalRoot, "InteractionStorageV1", "interaction.db"),
                    FileMode.Open, FileAccess.Read, FileShare.None);
                entered.TrySetResult();
                await release.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            }
        });

    [Theory]
    [InlineData(0, SessionRetentionApplyEffect.DeadlinesOnly, false, false)]
    [InlineData(2, SessionRetentionApplyEffect.Archive, false, false)]
    [InlineData(3, SessionRetentionApplyEffect.Delete, true, false)]
    [InlineData(0, SessionRetentionApplyEffect.DeadlinesOnly, false, true)]
    public async Task VoiceRetentionReviewDisclosesExactNativeImpactAndSeparateConfirmationKeepsVoiceAudit(
        int age, SessionRetentionApplyEffect effect, bool nativeConfirm, bool closeOwner)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteSessionWorkspaceTests.FinishAsync(storage, HostTaskState.Succeeded);
            var id = storage.Request.SessionId;
            var before = await storage.Store.ReadRetentionAsync(id, storage.Token);
            var policy = new SessionRetentionPolicy();
            storage.Reopen(sessionRetentionPolicy: policy);
            await storage.Store.InitializeAsync(storage.Token);
            storage.Time.Now = before.LastMeaningfulActivity.AddDays(age);
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var host = new NativeUxFixtureSession(parent);
            await host.InitializeAsync();
            var workspace = new SessionWorkspaceService(storage.Store, new(storage.Tasks), host.Access,
                NullLogger<SessionWorkspaceService>.Instance);
            await using var admission = new DiagnosticRetentionAdmission(storage.Store, storage.Store, new(storage.Tasks));
            var configuration = new SessionRetentionConfigurationService(new ApplyPreferences(), policy, admission, new ApplyNoAudit());
            configuration.Observe();
            await using var conversation = new SessionConversationService(storage.Store, storage.Store, workspace,
                host.Access, new ApplyNoModel(), storage.Time, NullLogger<SessionConversationService>.Instance);
            var apply = new SessionRetentionApplyService(workspace, conversation, configuration, host.Access);
            SessionsViewModel? presented = null;
            ResponseWindow? hosted = null;
            try
            {
                await using var controller = new SessionsWindowController(host.Main, workspace, host.Evidence, host.Access,
                    NullLogger<SessionsViewModel>.Instance, conversation: conversation, retentionApply: apply);
                controller.Bind();
                ChatTestWindow.Bind(controller, host.Main);
                var create = controller.CreateInteraction!;
                controller.CreateInteraction = (state, owner) =>
                {
                    presented = state;
                    return hosted = create(state, owner);
                };
                await controller.ShowInteractionAsync(true, static () => true);
                var window = hosted ?? throw new InvalidOperationException("The Chat window was not created.");
                var model = (SessionsViewModel)window.SessionView.DataContext!;
                model.HistorySessionId = id.Value.ToString("D");
                await model.ReadExactRetentionAsync();
                var metadata = await storage.Store.ReadMetadataAsync(id, storage.Token);
                var command = new SessionDispositionReviewCommand(id.Value, metadata.Authority.Generation.Value,
                    metadata.Metadata?.Revision.Value ?? 0) { ApplyRetention = true };
                var audits = storage.Count("security_audit_events");
                await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, async () =>
                {
                    (await controller.ReviewRetentionApplyAsync(command, RequestOrigin.ActivatedVoice,
                        () => true, storage.Token)).Should().BeTrue();
                    model.CanConfirmRetentionApply.Should().BeTrue();
                    window.SessionView.FindControl<Button>("ConfirmRetentionApply")!.IsEffectivelyVisible.Should().BeTrue();
                    var decision = controller.CaptureRetentionApplyConfirmation(command with { Confirm = true })!;
                    decision.Readback.Should().Be(model.RetentionApplyPreview);
                    decision.Readback.Should().Contain(id.Value.ToString("D")).And.Contain(effect.ToString())
                        .And.Contain(LocalTimeDisplay.Format(before.ArchiveDue))
                        .And.Contain(LocalTimeDisplay.Format(before.DeleteDue))
                        .And.Contain(LocalTimeDisplay.Format(before.LastMeaningfulActivity.AddDays(1)))
                        .And.Contain(LocalTimeDisplay.Format(before.LastMeaningfulActivity.AddDays(3)))
                        .And.Contain(LocalTimeDisplay.Format(storage.Time.Now))
                        .And.Contain(LocalTimeDisplay.Format(storage.Time.Now.AddSeconds(30)));
                    if (effect == SessionRetentionApplyEffect.Delete) { decision.Readback.Should().Contain(SessionDispositionPreview.Scope); }
                    controller.CaptureRetentionApplyConfirmation(command with { Confirm = true, MetadataRevision = command.MetadataRevision + 1 })
                        .Should().BeNull();
                    (await storage.Store.ReadRetentionAsync(id, storage.Token)).Should().Be(before);
                    storage.Count("security_audit_events").Should().Be(audits);
                    decision.ReadbackCompleted!();
                    (await storage.Store.ReadRetentionAsync(id, storage.Token)).Should().Be(before);
                    if (closeOwner)
                    {
                        window.Close();
                        decision.IsCurrent().Should().BeFalse();
                        controller.CaptureRetentionApplyConfirmation(command with { Confirm = true }).Should().BeNull();
                        (await decision.Execute(RequestOrigin.ActivatedVoice, () => true, storage.Token)).Should().BeFalse();
                        (await storage.Store.ReadRetentionAsync(id, storage.Token)).Should().Be(before);
                        storage.Count("security_audit_events").Should().Be(audits);
                        return;
                    }
                    if (nativeConfirm) { await model.ConfirmRetentionApplyAsync(); }
                    else { (await decision.Execute(RequestOrigin.ActivatedVoice, () => true, storage.Token)).Should().BeTrue(model.Status); }
                    decision.IsCurrent().Should().BeFalse();
                    controller.CaptureRetentionApplyConfirmation(command with { Confirm = true }).Should().BeNull();
                });
                if (closeOwner) { return; }
                model.Status.Should().Be(effect == SessionRetentionApplyEffect.Delete
                    ? "Kora started a new conversation." : string.Empty);
                if (effect == SessionRetentionApplyEffect.Delete)
                {
                    (await storage.Store.ReadHistoryAsync(id, null, 25, storage.Token)).Disposed.Should().BeTrue();
                    var replacement = model.SelectedSessionRecord!;
                    replacement.Should().NotBeNull();
                    replacement.Authority.SessionId.Should().NotBe(id);
                    replacement.Authority.IsActive.Should().BeTrue();
                    replacement.Metadata!.NameSource.Should().Be(SessionNameSource.AutomaticPlaceholder);
                    model.ConversationMessages.Should().BeEmpty();
                }
                var after = await storage.Store.ReadRetentionAsync(id, storage.Token);
                after.ArchiveDue.Should().Be(before.LastMeaningfulActivity.AddDays(1));
                after.DeleteDue.Should().Be(before.LastMeaningfulActivity.AddDays(3));
                after.LastMeaningfulActivity.Should().Be(before.LastMeaningfulActivity);
                using (var connection = storage.OpenRaw())
                using (var audit = connection.CreateCommand())
                {
                    audit.CommandText = """
                        SELECT count(*) FROM security_audit_events
                        WHERE json_extract(envelope,'$.Audit.Initiator')=$voice
                          AND json_extract(envelope,'$.Audit.ActionId')='session.retention.apply-now';
                        """;
                    audit.Parameters.AddWithValue("$voice", (int)SecurityAuditInitiator.VoiceCommand);
                    audit.ExecuteScalar().Should().Be(2L);
                }
                window.Close();
            }
            finally
            {
                await Task.WhenAll(presented?.JoinStoreWorkAsync() ?? Task.CompletedTask,
                    hosted?.SessionView.AutomaticSelection ?? Task.CompletedTask);
            }
        });
    }

    [Fact]
    public async Task RetentionCommandNeverSubstitutesAnUnrefreshedConversation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var host = new NativeUxFixtureSession(parent);
            await host.InitializeAsync();
            await using var controller = new SessionsWindowController(host.Main, host.Sessions, host.Evidence,
                host.Access, NullLogger<SessionsViewModel>.Instance);
            controller.Bind();
            ChatTestWindow.Bind(controller, host.Main);
            var target = host.LifecycleTarget!;
            var metadata = await host.Interactions.ReadMetadataAsync(target.SessionId, host.Token);
            var exact = target.SessionId.Value.ToString("D") + " " + target.Generation.Value + " "
                + (metadata.Metadata?.Revision.Value ?? 0);
            host.Main.CommandText = "review session retention-apply " + exact;
            await host.Main.RunTypedCommand.ExecuteAsync();
            host.Main.ResponseTitle.Should().Be("Retention apply-now review unavailable.");
            controller.CaptureRetentionApplyConfirmation(new(target.SessionId.Value, target.Generation.Value,
                metadata.Metadata?.Revision.Value ?? 0) { ApplyRetention = true, Confirm = true }).Should().BeNull();
            (await host.Interactions.ReadMetadataAsync(target.SessionId, host.Token)).Should().Be(metadata);
        });
    }

    private sealed class ApplyPreferences : ISessionRetentionPreferences
    {
        public SessionRetentionSettings? Load() => new(1, 3);
        public SessionRetentionSettings? ReadBack() => new(1, 3);
        public void BeginWrite() => throw new NotSupportedException();
        public void ConfirmWrite() => throw new NotSupportedException();
        public void Save(SessionRetentionSettings value) => throw new NotSupportedException();
        public void Reset() => throw new NotSupportedException();
    }

    private sealed class ApplyNoAudit : ISecurityAuditLog
    {
        public void Write(SecurityAuditEvent auditEvent) => throw new InvalidOperationException("No preference changes.");
    }

    private sealed class ApplyNoModel : IModelTurnAdmission
    {
        public bool IsQuiescent => true;
        public Task<ModelTurnAdmission> AdmitAsync(ModelTurnChoice choice, ModelContextEnvelope context,
            ModelHandoffReview? review, CancellationToken token) => throw new InvalidOperationException("No model requests.");
    }

    [Fact]
    public async Task TypedCommandOpensOnlyExactNativeReviewAndClosingOwnerRetiresConfirmation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var f = new NativeUxFixtureSession(parent);
            await f.InitializeAsync();
            await using var controller = new SessionsWindowController(f.Main, f.Sessions, f.Evidence, f.Access, NullLogger<SessionsViewModel>.Instance);
            controller.Bind();
            ChatTestWindow.Bind(controller, f.Main);
            ResponseWindow? window = null;
            var opens = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<ResponseWindow>((view, _) => { window = view; opens++; });
            var target = f.LifecycleTarget!;
            var metadata = await f.Interactions.ReadMetadataAsync(target.SessionId, f.Token);
            var tasks = await f.Interactions.ReadTaskPageAsync(target.SessionId, null, 50, f.Token);
            var exact = target.SessionId.Value.ToString("D") + " " + target.Generation.Value + " "
                + (metadata.Metadata?.Revision.Value ?? 0);
            f.Main.CommandText = "review session disposition " + exact;
            await f.Main.RunTypedCommand.ExecuteAsync();
            opens.Should().Be(1);
            window!.IsVisible.Should().BeTrue();
            var model = (SessionsViewModel)window.SessionView.DataContext!;
            model.SelectedSessionRecord.Should().Be(metadata);
            model.CanConfirmDisposition.Should().BeTrue();
            model.Detail.Should().Contain("not forensic deletion");
            f.Main.ResponseBody.Should().NotContain(metadata.Metadata?.Name.Value ?? "Unnamed")
                .And.NotContain(target.SessionId.Value.ToString("D"));
            controller.OpenCompact();
            await controller.InteractionOperation;
            window.IsExpanded.Should().BeFalse();
            model.CanConfirmDisposition.Should().BeFalse("the original review owner is gone even while Compact still exists");
            f.Main.CommandText = "confirm session disposition " + exact;
            await f.Main.RunTypedCommand.ExecuteAsync();
            f.Main.ResponseTitle.Should().Be("Session disposition review unavailable.");
            (await f.Interactions.ReadTaskPageAsync(target.SessionId, null, 50, f.Token)).Should().BeEquivalentTo(tasks);
            (await f.Interactions.ReadMetadataAsync(target.SessionId, f.Token)).Should().Be(metadata);
            f.Main.CommandText = "review session disposition " + exact;
            await f.Main.RunTypedCommand.ExecuteAsync();
            opens.Should().Be(1, "the compact chat expands in its original owner");
            window.IsExpanded.Should().BeTrue();
            model.CanConfirmDisposition.Should().BeTrue();
            f.Main.CommandText = "confirm session disposition " + exact;
            await f.Main.RunTypedCommand.ExecuteAsync();
            f.Main.ResponseTitle.Should().Be("Session disposition confirmed.");
            (await f.Interactions.ReadHistoryAsync(target.SessionId, null, 50, f.Token)).Disposed.Should().BeTrue();
            window.Close();
            model.CanConfirmDisposition.Should().BeFalse();
            controller.Dispose();
            var review = () => controller.ReviewDispositionAsync(new(target.SessionId.Value, target.Generation.Value,
                metadata.Metadata?.Revision.Value ?? 0), RequestOrigin.LocalUi, () => true, f.Token);
            await review.Should().ThrowAsync<OperationCanceledException>();
        });
    }
}
