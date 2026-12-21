using Avalonia.Controls;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionsRetentionCommandTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task VoiceConfirmationCommitsAfterCompleteReadbackAndKeepsApplyNowNativeOnly(bool speechAllowed)
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync();
        await WindowsSqliteSessionWorkspaceTests.FinishAsync(fixture, HostTaskState.Succeeded);
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var workspace = WindowsSqliteSessionWorkspaceTests.Service(fixture, access);
        var id = fixture.Request.SessionId;
        var sink = new WindowsSqliteEvidenceSink(fixture.Paths);
        sink.Initialize();
        var viewer = new SessionsViewModel(workspace,
            new(new WindowsSqliteEvidenceReader(sink), access, fixture.Time, NullLogger<DurableEvidenceQuery>.Instance),
            access, NullLogger<SessionsViewModel>.Instance);
        var commands = new SessionRetentionCommandService(workspace, access, fixture.Time);
        foreach (var keep in new[] { true, false })
        {
            var before = await fixture.Store.ReadRetentionObservationAsync(id, fixture.Token);
            var audits = fixture.Count("security_audit_events");
            var review = (await commands.ExecuteAsync(new(SessionCommandOperation.RetentionReview, id.Value) { KeepRetention = keep },
                RequestOrigin.ActivatedVoice, () => true, viewer.OpenRetentionReviewAsync, fixture.Token)).RetentionReview!;
            var confirm = new SessionCommand(SessionCommandOperation.RetentionConfirm, id.Value) { RetentionReviewId = review.Id };
            var action = () => commands.ExecuteAsync(confirm, RequestOrigin.ActivatedVoice, () => true,
                viewer.OpenRetentionReviewAsync, fixture.Token, (text, live, _) =>
                {
                    viewer.CanConfirmRetention.Should().BeTrue();
                    live().Should().BeTrue();
                    fixture.Count("security_audit_events").Should().Be(audits);
                    text.Should().Contain(id.Value.ToString("D"))
                        .And.Contain(keep ? "Keep this session" : "Use normal retention");
                    if (!speechAllowed) { throw new InvalidOperationException("Speech policy refused exact playback."); }
                    return Task.CompletedTask;
                });
            if (speechAllowed)
            {
                var result = await action();
                result.Outcome.Should().Be("confirmed");
                result.Retention!.State.Should().Be(before.State with { Perpetual = keep });
                fixture.Count("security_audit_events").Should().Be(audits + 1);
            }
            else
            {
                await action.Should().ThrowAsync<InvalidOperationException>();
                (await fixture.Store.ReadRetentionObservationAsync(id, fixture.Token)).MatchesRecordedState(before).Should().BeTrue();
                fixture.Count("security_audit_events").Should().Be(audits);
                viewer.CanConfirmRetention.Should().BeTrue();
            }
            viewer.CanReviewRetentionApply.Should().BeFalse();
        }
        viewer.Close();
    }

    [WindowsFact]
    public async Task WorkerContinuationOpensExactNativeReviewOnUiThreadWithoutWritingHold()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var fixture = new NativeUxFixtureSession(parent);
            await fixture.InitializeAsync();
            using var controller = new SessionsWindowController(fixture.Main, fixture.Sessions, fixture.Evidence,
                fixture.Access, NullLogger<SessionsViewModel>.Instance);
            controller.Bind();
            ChatTestWindow.Bind(controller, fixture.Main);
            ResponseWindow? window = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<ResponseWindow>((view, _) => window = view);
            var id = fixture.LifecycleTarget!.SessionId;
            var commands = new SessionRetentionCommandService(fixture.Sessions, fixture.Access, TimeProvider.System);
            var before = await fixture.Interactions.ReadRetentionObservationAsync(id, fixture.Token);
            var review = (await commands.ExecuteAsync(new(SessionCommandOperation.RetentionReview, id.Value) { KeepRetention = true },
                RequestOrigin.ActivatedVoice, () => true, controller.OpenRetentionReviewAsync, fixture.Token)).RetentionReview!;
            var result = await Task.Run(() => commands.ExecuteAsync(new(SessionCommandOperation.RetentionConfirm, id.Value)
                { RetentionReviewId = review.Id }, RequestOrigin.LocalUi, () => true, controller.OpenRetentionReviewAsync, fixture.Token));
            result.Outcome.Should().Be("native-review");
            window!.IsVisible.Should().BeTrue();
            var model = (SessionsViewModel)window.SessionView.DataContext!;
            window.SessionView.FindControl<Button>("ConfirmRetention")!.IsEffectivelyVisible.Should().BeTrue();
            model.RetentionPreview.Should().Contain("ActivatedVoice").And.Contain("Nothing has changed yet");
            model.CanConfirmRetention.Should().BeTrue();
            var after = await fixture.Interactions.ReadRetentionObservationAsync(id, fixture.Token);
            after.MatchesRecordedState(before).Should().BeTrue();
            window.Close();
        });
    }

    [WindowsFact]
    public async Task VoiceHandoffToSameNativeReviewRequiresNewNativeDecisionAndNeverResumesDoneOrRenewsDueDates()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync();
        await WindowsSqliteSessionWorkspaceTests.FinishAsync(fixture, HostTaskState.Succeeded);
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var workspace = WindowsSqliteSessionWorkspaceTests.Service(fixture, access);
        var id = fixture.Request.SessionId;
        var done = await workspace.ChangeLifecycleAsync(id, new(1), false, RequestOrigin.LocalUi, fixture.Token);
        var sink = new WindowsSqliteEvidenceSink(fixture.Paths);
        sink.Initialize();
        var viewer = new SessionsViewModel(workspace,
            new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, fixture.Time,
                NullLogger<DurableEvidenceQuery>.Instance), access, NullLogger<SessionsViewModel>.Instance);
        var commands = new SessionRetentionCommandService(workspace, access, fixture.Time);
        var before = await fixture.Store.ReadRetentionObservationAsync(id, fixture.Token);
        foreach (var keep in new[] { true, false })
        {
            if (!keep) { fixture.Time.Now = before.State.DeleteDue; }
            var audits = fixture.Count("security_audit_events");
            var review = (await commands.ExecuteAsync(new(SessionCommandOperation.RetentionReview, id.Value) { KeepRetention = keep },
                RequestOrigin.ActivatedVoice, () => true, viewer.OpenRetentionReviewAsync, fixture.Token)).RetentionReview!;
            var result = await commands.ExecuteAsync(new(SessionCommandOperation.RetentionConfirm, id.Value)
                { RetentionReviewId = review.Id }, RequestOrigin.LocalUi, () => true, viewer.OpenRetentionReviewAsync, fixture.Token);
            result.Outcome.Should().Be("native-review");
            viewer.SelectedSessionRecord.Should().BeNull();
            viewer.Detail.Should().BeEmpty();
            viewer.CanResume.Should().BeFalse();
            viewer.RetentionPreview.Should().Contain("ActivatedVoice").And.Contain("confirm here to change it");
            viewer.CanConfirmRetention.Should().BeTrue();
            fixture.Count("security_audit_events").Should().Be(audits, "commands only observe and open; they cannot write native retention audits");
            (await fixture.Store.ReadRetentionObservationAsync(id, fixture.Token)).State.Should().Be(before.State with { Perpetual = !keep });
            // A separate native event enters the existing LocalUi-only action after the original command has ended.
            await viewer.ConfirmRetentionAsync();
            viewer.Status.Should().BeEmpty("a confirmed retention change is routine");
            (await fixture.Store.ReadRetentionObservationAsync(id, fixture.Token)).State.Should().Be(before.State with { Perpetual = keep });
            (await fixture.Store.ReadSessionAsync(id, fixture.Token)).Should().Be(done);
        }
        viewer.Close();
    }

    [Theory]
    [InlineData("closed")]
    [InlineData("admission")]
    [InlineData("stale")]
    [InlineData("control")]
    public async Task NativeHandoffRefusesUnusableSurfaceOrChangedExactObservation(string failure)
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync();
        await WindowsSqliteSessionWorkspaceTests.FinishAsync(fixture, HostTaskState.Succeeded);
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var workspace = WindowsSqliteSessionWorkspaceTests.Service(fixture, access);
        var sink = new WindowsSqliteEvidenceSink(fixture.Paths);
        sink.Initialize();
        var viewer = new SessionsViewModel(workspace,
            new(new WindowsSqliteEvidenceReader(sink), access, fixture.Time, NullLogger<DurableEvidenceQuery>.Instance),
            access, NullLogger<SessionsViewModel>.Instance);
        var observed = await fixture.Store.ReadRetentionObservationAsync(fixture.Request.SessionId, fixture.Token);
        if (failure is "closed") { viewer.Close(); }
        if (failure is "control") { access.CanControl = false; }
        var review = new Kora.Core.Storage.SessionRetentionReview(Guid.NewGuid(),
            failure is "stale" ? observed with { ExemptionAuditSequence = 99 } : observed,
            true, RequestOrigin.ActivatedVoice, fixture.Time.Now.AddSeconds(60));
        var action = () => viewer.OpenRetentionReviewAsync(review, () => failure is not "admission", fixture.Token);
        await action.Should().ThrowAsync<InvalidOperationException>();
        (await fixture.Store.ReadRetentionObservationAsync(fixture.Request.SessionId, fixture.Token)).State.Perpetual.Should().BeFalse();
        viewer.CanConfirmRetention.Should().BeFalse();
        viewer.Close();
    }
}
