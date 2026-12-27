using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionLifecycleSidebarTests
{
    [Theory]
    [InlineData(SessionQueueState.Running, false)]
    [InlineData(SessionQueueState.Running, true)]
    [InlineData(SessionQueueState.Unknown, false)]
    [InlineData(SessionQueueState.Unknown, true)]
    [InlineData(SessionQueueState.Succeeded, false)]
    public Task Mark_done_on_selected_first_row_checks_admitted_queue_work(SessionQueueState state, bool menu) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(isolated: true, reopenedAccess: true);
            await f.Initialize();
            var active = f.View.FindControl<ListBox>("ActiveSessionList")!;
            var target = (SessionWorkspaceEntry)active.Items[0]!;
            var other = (SessionWorkspaceEntry)active.Items[1]!;
            var session = target.Authority.SessionId;
            await RetainAnswer(f, target, timeout: false);
            var entry = await AdmitQueueWork(f, target, state);
            var work = await f.Native.Interactions.ReadWorkAsync(session, f.Native.Access.ControlRevision, new(), f.Native.Token);
            work.PendingCount.Should().Be(0);
            work.PendingQuestions.Should().BeEmpty();
            work.Tasks.Should().OnlyContain(task => task.Task.IsTerminal && task.Task.State != HostTaskState.Unknown);
            work.QueueRecords.Should().ContainSingle().Which.Entry.Should().Be(entry);
            await f.Select(other);
            await f.Select(target);
            f.Model.SelectedSessionRecord.Should().Be(target);
            f.Model.ComposerBody.Should().BeEmpty();
            active.SelectedIndex.Should().Be(0);
            var cleared = false;
            f.Model.PropertyChanged += Observe;
            try
            {
                await MarkDone(f, target, menu);
                await SettleList(f);
            }
            finally { f.Model.PropertyChanged -= Observe; }

            var changed = await f.Native.Interactions.ReadMetadataAsync(session, f.Native.Token);
            (await f.Native.Interactions.ReadQueueEntryAsync(session, entry.Request.TaskId, f.Native.Token)).Should().Be(entry);
            (await f.Native.Interactions.ReadMetadataAsync(other.Authority.SessionId, f.Native.Token)).Should().Be(other);
            f.Admission.Calls.Should().Be(0);
            if (state == SessionQueueState.Succeeded)
            {
                changed.Authority.IsActive.Should().BeFalse(f.Model.Status);
                changed.Authority.Generation.Value.Should().Be(target.Authority.Generation.Value + 1);
                f.Model.SelectedSessionRecord.Should().Be(changed);
                f.Model.ConversationMessages.Should().ContainSingle().Which.Body.Should().Be(Question);
                return;
            }
            changed.Should().Be(target);
            f.Model.Status.Should().Contain("Check work");
            cleared.Should().BeFalse("a refusal must not clear and automatically reopen the selected conversation");
            var after = await f.Native.Interactions.ReadWorkAsync(session, f.Native.Access.ControlRevision, new(), f.Native.Token);
            after.Tasks.Should().Equal(work.Tasks, "preflight must refuse before recording a lifecycle attempt");
            f.Model.SelectedSessionRecord.Should().Be(target);
            f.Model.ConversationMessages.Should().ContainSingle().Which.Body.Should().Be(Question);
            active.Items.Should().Equal(target, other);
            await CheckWorkRecovery(f, target, state == SessionQueueState.Running ? "unfinished work" : "uncertain");
            await MarkDone(f, other, menu);
            (await f.Native.Interactions.ReadMetadataAsync(other.Authority.SessionId, f.Native.Token)).Authority.IsActive
                .Should().BeFalse("a hold on the selected row must not block an idle row");
            f.Model.SelectedSessionRecord.Should().Be(target);
            (await f.Native.Interactions.ReadQueueEntryAsync(session, entry.Request.TaskId, f.Native.Token)).Should().Be(entry);

            void Observe(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (args.PropertyName is nameof(SessionsViewModel.SelectedSessionRecord) && f.Model.SelectedSessionRecord is null)
                { cleared = true; }
            }
        });

    private static async Task<SessionQueueEntry> AdmitQueueWork(Fixture f, SessionWorkspaceEntry target, SessionQueueState state)
    {
        var authority = target.Authority;
        var token = f.Native.Token;
        var queued = await f.Native.Queue.ExecuteCommandAsync(new(SessionCommandOperation.QueueEnqueue,
            authority.SessionId.Value, authority.Generation.Value)
        {
            WorkRequestId = Guid.NewGuid(), TaskId = Guid.NewGuid(),
        }, RequestOrigin.LocalUi, static () => true, token);
        var entry = queued.Queue!.Entries.Single();
        using var root = HostActivity.BeginRoot(entry.Request, HostActivityLayer.Application, HostOperation.Request);
        var running = await f.Native.Interactions.AdmitAsync(entry, f.Native.Access.ControlRevision, new(), static () => true, token);
        return state == SessionQueueState.Running ? running.Entry
            : await f.Native.Interactions.CompleteAsync(running.Entry, state, static () => true, token);
    }

    private const string Question = "Which trees keep their leaves through the winter?";

    private static async Task<HostRequest> RetainAnswer(Fixture f, SessionWorkspaceEntry target, bool timeout)
    {
        var request = WindowsSqliteConversationTests.Fresh(target.Authority.SessionId);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await f.Native.Interactions.RetainConversationMessageAsync(request, target.Authority.Generation,
            target.Metadata!.Revision.Value, Question, static () => true, f.Native.Token);
        await f.Native.Interactions.BeginConversationExecutionAsync(request, provenance, target.Metadata.Revision.Value,
            static () => true, f.Native.Token);
        await f.Native.Interactions.CompleteConversationExecutionAsync(request, timeout
            ? new(ModelTurnOutcome.TimedOut, ModelTurnReason.ProviderOutcome, provenance)
            : new(ModelTurnOutcome.Succeeded, ModelTurnReason.None, provenance, new("Evergreens", null)),
            static () => true, f.Native.Token);
        return request;
    }

    [Theory]
    [InlineData(true, false, false, 1100)]
    [InlineData(false, true, false, 1100)]
    [InlineData(false, false, true, 490)]
    [InlineData(true, true, true, 1100)]
    public Task Mark_done_on_the_first_row_respects_the_stored_outcome(bool selected, bool menu, bool timeout, int width) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(isolated: true, reopenedAccess: true);
            await f.Initialize();
            await f.Click("NewConversation");
            await f.Settle();
            foreach (var seed in new[] { f.Target, f.Other })
            {
                await f.Native.Sessions.ChangeLifecycleAsync(seed.Authority.SessionId, seed.Authority.Generation,
                    false, RequestOrigin.LocalUi, f.Native.Token);
            }
            await f.Settle();
            await f.Click("NewConversation");
            await f.Settle();
            var active = f.View.FindControl<ListBox>("ActiveSessionList")!;
            var rows = active.Items.Cast<SessionWorkspaceEntry>().ToArray();
            rows.Should().HaveCount(2);
            await f.Select(rows[1]);
            var target = await f.Native.Sessions.SetAutomaticNameAsync(rows[0], new(Question), SessionNameSource.FirstPrompt,
                Question, null, RequestOrigin.LocalUi, static () => true, f.Native.Token);
            var request = await RetainAnswer(f, target, timeout);
            await f.Model.RefreshAsync();
            await f.Settle();
            f.Model.ComposerBody = "keep this draft";
            if (selected) { await f.Select(target); }
            f.Window.Width = width;
            await f.Settle();
            using (f.Window.CaptureRenderedFrame()) { }
            f.Window.UpdateLayout();
            if (!f.View.IsSessionSidebarPresented) { await f.Click("ToggleSessionSidebar"); }
            f.Window.UpdateLayout();
            f.View.IsSessionSidebarPresented.Should().BeTrue();
            active.Items[0].Should().Be(target);
            var original = f.Model.SelectedSessionRecord;
            var draft = f.Model.ComposerBody;
            await MarkDone(f, target, menu);

            var changed = await f.Native.Interactions.ReadMetadataAsync(target.Authority.SessionId, f.Native.Token);
            f.Admission.Calls.Should().Be(0);
            if (timeout)
            {
                changed.Should().Be(target);
                f.Model.SelectedSessionRecord.Should().Be(original);
                f.Model.ComposerBody.Should().Be(draft);
                active.Items.Should().Equal(target, rows[1]);
                (await f.Native.Interactions.ReadTaskAsync(request.SessionId, request.TaskId, f.Native.Token))!
                    .Task.State.Should().Be(HostTaskState.Unknown);
                await CheckWorkRecovery(f, target);
                return;
            }
            changed.Authority.IsActive.Should().BeFalse("status: {0}; conversation: {1}; stale checks: {2}",
                f.Model.Status, f.Model.ConversationStatus, f.Logger.StaleChecks);
            changed.Authority.Generation.Value.Should().Be(target.Authority.Generation.Value + 1);
            active.Items.Should().Equal(rows[1]);
            f.View.FindControl<ListBox>("DoneSessionList")!.Items.Should().Contain(changed);
            f.Model.SelectedSessionRecord.Should().Be(selected ? changed : rows[1]);
            if (!selected)
            {
                f.Model.ComposerBody.Should().Be("keep this draft");
                await f.Select(changed);
            }
            f.Model.ConversationMessages.Should().ContainSingle().Which.Body.Should().Be(Question);
            f.Model.CanCompose.Should().BeFalse();
        });

    private static async Task CheckWorkRecovery(Fixture f, SessionWorkspaceEntry target, string reason = "uncertain")
    {
        f.Window.UpdateLayout();
        var sidebar = f.View.FindControl<Grid>("SessionSidebar")!;
        var feedback = sidebar.GetVisualDescendants().OfType<TextBlock>().Single(text =>
            AutomationProperties.GetName(text) is "Session navigation outcome or failure");
        feedback.IsEffectivelyVisible.Should().BeTrue();
        feedback.Text.Should().Contain("Couldn't mark this session done").And.Contain(reason)
            .And.Contain("Open that session").And.Contain("More session actions > Activity > Check work");
        feedback.TextLayout.TextLines.Should().OnlyContain(line => !line.HasCollapsed);
        feedback.TextLayout.Height.Should().BeLessThanOrEqualTo(feedback.Bounds.Height);
        feedback.Bounds.Height.Should().BeLessThanOrEqualTo(feedback.FindAncestorOfType<ScrollViewer>()!.Viewport.Height);
        feedback.Bounds.Width.Should().BeLessThanOrEqualTo(sidebar.Bounds.Width);
        f.View.FindControl<ScrollViewer>("SessionGroupViewport")!.Viewport.Height.Should().BeGreaterThan(0);
        if (f.Model.SelectedSessionRecord != target) { await f.Select(target); }
        if (f.View.FindControl<Button>("HideSessionSidebar")!.IsEffectivelyVisible) { await f.Click("HideSessionSidebar"); }
        f.Model.SelectedSessionRecord.Should().Be(target);
        var actions = f.View.FindControl<ToggleButton>("ChatMenuButton")!;
        actions.IsEffectivelyVisible.Should().BeTrue();
        actions.IsChecked = true;
        await f.Settle();
        f.View.FindControl<Button>("ShowActivity")!.IsEffectivelyVisible.Should().BeTrue();
        await f.Click("ShowActivity");
        var checkWork = f.View.FindControl<Button>("CheckWork")!;
        checkWork.IsEffectivelyVisible.Should().BeTrue();
        checkWork.IsEffectivelyEnabled.Should().BeTrue();
    }

    private static async Task MarkDone(Fixture f, SessionWorkspaceEntry target, bool menu)
    {
        if (menu)
        {
            await f.Choose(f.RightClick(target), "Mark done");
            return;
        }
        var row = f.Row(target);
        f.Window.MouseMove(row.TranslatePoint(new Point(12, 12), f.Window)!.Value);
        using (f.Window.CaptureRenderedFrame()) { }
        var tick = row.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("row-done"));
        tick.IsEffectivelyVisible.Should().BeTrue();
        var point = tick.TranslatePoint(new Point(11, 11), f.Window)!.Value;
        f.Window.MouseMove(point);
        var hit = f.Window.InputHitTest(point) as Visual;
        (hit?.GetSelfAndVisualAncestors().Contains(tick) == true).Should().BeTrue(
            $"the first row tick at {point} must be reachable, not {hit?.GetType().Name}");
        f.Window.MouseDown(point, MouseButton.Left);
        tick.IsPressed.Should().BeTrue();
        f.Window.MouseUp(point, MouseButton.Left);
        await f.Settle();
    }
}
