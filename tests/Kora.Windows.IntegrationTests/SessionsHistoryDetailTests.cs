using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Interaction;
using Kora.Core.Presentation;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionsHistoryDetailTests
{
    private static readonly double[] ActivityWidths = [1100, 720];
    [WindowsFact]
    public async Task Selected_receipt_details_preserve_work_question_focus_queue_and_retention_without_writes()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var question = await WindowsSqliteTaskControlTests.WaitAsync(f);
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var service = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            AdmittedDetailContent? presented = null;
            var viewer = new SessionsViewModel(service,
                new(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance, openHistoryDetail: content =>
                { presented = content; return "Resolved exact receipt."; });
            await viewer.RefreshAsync();
            await viewer.SelectAsync(viewer.Sessions.Single());
            viewer.SelectWorkRecord(viewer.WorkRecords.Single());
            var work = viewer.SelectedWorkRecord;
            var window = new ChatTestWindow(viewer);
            window.ShowActivity(requests: false);
            try
            {
                var focus = window.FindControl<Button>("ReadActivity")!;
                focus.Focus().Should().BeTrue();
                var prompt = window.FindControl<TextBlock>("ActivityPrompt")!;
                prompt.IsEffectivelyVisible.Should().BeTrue();
                prompt.Text.Should().Contain("Read activity");
                viewer.HistoryRecords.Should().BeEmpty();
                window.FindControl<Button>("ActivityDetails")!.IsVisible.Should().BeFalse();
                window.FindControl<Button>("NextActivity")!.IsVisible.Should().BeFalse();
                var clock = await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token);
                var queue = await f.Store.ReadQueueAsync(f.Request.SessionId, f.Token);
                var audits = f.Count("security_audit_events");
                var events = f.Count("host_task_events");
                var history = f.Count("session_history");
                viewer.HistorySessionId = f.Request.SessionId.Value.ToString("D").ToUpperInvariant();
                await viewer.ReadHistoryAsync();
                prompt.IsVisible.Should().BeFalse();
                viewer.CanOpenHistoryDetail.Should().BeFalse();
                var receipt = viewer.HistoryRecords[0];
                viewer.SelectHistoryRecord(receipt);
                viewer.CanOpenHistoryDetail.Should().BeTrue();
                window.FindControl<Button>("ActivityDetails")!.IsVisible.Should().BeTrue();
                await viewer.OpenHistoryDetailAsync();
                presented!.HistorySession.Should().Be(f.Request.SessionId);
                presented.Reference.ItemId.Value.Should().Be(receipt.Id);
                presented.Reference.Revision.Should().Be(receipt.Sequence);
                presented.Source.Should().Contain(receipt.ProvenanceDigest);
                window.FocusManager!.GetFocusedElement().Should().BeSameAs(focus);
                viewer.SelectedWorkRecord.Should().BeSameAs(work);
                viewer.PendingQuestions.Should().ContainSingle().Which.Key.Should().Be(question.Key);
                (await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token)).Should().Be(clock);
                (await f.Store.ReadQueueAsync(f.Request.SessionId, f.Token)).Should().BeEquivalentTo(queue);
                f.Count("security_audit_events").Should().Be(audits);
                f.Count("host_task_events").Should().Be(events);
                f.Count("session_history").Should().Be(history);
                ControlAutomationPeer.CreatePeerForElement(window.FindControl<Button>("ActivityDetails")!)!
                    .GetName().Should().Contain("read-only native details");
                viewer.HistorySessionId = Guid.NewGuid().ToString("D");
                viewer.HistoryRecords.Should().BeEmpty();
                viewer.CanOpenHistoryDetail.Should().BeFalse();
                access.CanInspect = false;
                await viewer.OpenHistoryDetailAsync();
                viewer.Detail.Should().BeEmpty();
                viewer.Status.Should().Be("Sessions could not be read. The cause is unknown. No current list is confirmed. Refresh the session list before choosing another operation.");
            }
            finally { window.Close(); }
            viewer.HistoryRecords.Should().BeEmpty();
            viewer.SelectedHistoryRecord.Should().BeNull();
        });
    }

    [WindowsFact]
    public async Task Activity_rows_read_as_plain_summaries_and_stop_actions_stay_separate_reachable_and_inert()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var question = await WindowsSqliteTaskControlTests.WaitAsync(f);
            var dispatched = new HostRequest(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
            using (HostActivity.BeginRoot(dispatched, HostActivityLayer.Application, HostOperation.Request))
            {
                var intent = await f.Store.RecordControlIntentAsync(dispatched, f.Token);
                await f.Tasks.CommitAsync(intent.Next(HostTaskState.DispatchRecorded), intent.Revision.Value, f.Token);
            }
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var viewer = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(f, access),
                new(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance);
            var stops = 0;
            viewer.BindStopAll((_, _) => { stops++; return new TaskCompletionSource<AllWorkStopResult>().Task; });
            await viewer.RefreshAsync();
            await viewer.SelectAsync(viewer.Sessions.Single());
            var window = new ChatTestWindow(viewer);
            window.ShowActivity(requests: false);
            try
            {
                var audits = f.Count("security_audit_events");
                var events = f.Count("host_task_events");
                var queue = await f.Store.ReadQueueAsync(f.Request.SessionId, f.Token);
                await viewer.ReadHistoryAsync();
                window.UpdateLayout();
                var list = window.FindControl<ListBox>("ActivityList")!;
                ControlAutomationPeer.CreatePeerForElement(list)!.GetName().Should().Be("Activity in this conversation");
                viewer.HistoryRecords.Select(record => record.Kind).Should().Contain(SessionHistoryKind.Gap)
                    .And.Contain(SessionHistoryKind.Decision).And.Contain(SessionHistoryKind.Question);
                var expected = new Dictionary<SessionHistoryKind, string>
                {
                    [SessionHistoryKind.Gap] = "Missing activity.",
                    [SessionHistoryKind.Decision] = "Shown for review.",
                    [SessionHistoryKind.Question] = "Question asked.",
                };
                for (var index = 0; index < viewer.HistoryRecords.Count; index++)
                {
                    var record = viewer.HistoryRecords[index];
                    var row = (ListBoxItem)list.ContainerFromIndex(index)!;
                    var name = ControlAutomationPeer.CreatePeerForElement(row)!.GetName();
                    name.Should().NotContain(question.Spec.Text)
                        .And.NotContain(nameof(SessionHistoryEvent)).And.NotContain("{").And.NotContain("MetadataOnly");
                    if (expected.TryGetValue(record.Kind, out var summary))
                    {
                        name.Should().Be($"{summary} Entry {record.Sequence}");
                    }
                    var text = row.GetVisualDescendants().OfType<TextBlock>().Where(block => block.IsEffectivelyVisible)
                        .Select(block => block.Text).ToArray();
                    text.Should().NotContain(value => value != null && (value.Contains("Retained content", StringComparison.Ordinal)
                        || value.Contains("MetadataOnly", StringComparison.Ordinal) || value == record.Kind.ToString()));
                    if (record.Kind == SessionHistoryKind.Question)
                    {
                        text.Should().Contain(question.Spec.Text, "the recorded question stays readable in the row itself");
                    }
                    if (record.Kind == SessionHistoryKind.Task && record.TaskId == dispatched.TaskId.Value
                        && record.TaskState == HostTaskState.DispatchRecorded)
                    {
                        // Dispatch is stored before verification and invocation, so the row must not claim the request ran.
                        name.Should().Be($"Kora recorded an attempt to start the request. Entry {record.Sequence}");
                        text.Should().Contain("Kora recorded an attempt to start the request");
                        text.Should().NotContain(value => value != null && (value.Contains("started", StringComparison.OrdinalIgnoreCase)
                            || value.Contains("finished", StringComparison.OrdinalIgnoreCase)
                            || value.Contains("failed", StringComparison.OrdinalIgnoreCase)));
                    }
                }
                viewer.HistoryRecords.Should().ContainSingle(record => record.Kind == SessionHistoryKind.Task
                    && record.TaskId == dispatched.TaskId.Value && record.TaskState == HostTaskState.DispatchRecorded,
                    "a real persisted dispatch-only row is shown");

                var asked = viewer.HistoryRecords.First(record => record.Kind == SessionHistoryKind.Question);
                ActivityRowText.Title(asked with { Kind = SessionHistoryKind.Answer, Decision = HostInteractionOutcome.Answered,
                    AnswerChannel = RequestOrigin.LocalUi }).Should().Be("Answer given in Kora");
                ActivityRowText.Title(asked with { Kind = SessionHistoryKind.Answer, Decision = HostInteractionOutcome.Approved,
                    AnswerChannel = RequestOrigin.ActivatedVoice }).Should().Be("Answer given by voice; decision approved");
                ActivityRowText.AccessibleName(asked with { Availability = SessionHistoryAvailability.Redacted, Question = null })
                    .Should().Be($"Question asked. Text removed. Only the type and outcome are kept. Entry {asked.Sequence}");
                ActivityRowText.Note(asked with { Availability = SessionHistoryAvailability.Unavailable, Question = null })
                    .Should().Be("Text is too large to show here.");
                ActivityRowText.Title(asked with { Kind = SessionHistoryKind.Task, QuestionStatus = null, TaskState = null })
                    .Should().Be("Request: outcome not recorded");
                foreach (var width in ActivityWidths)
                {
                    window.Width = width;
                    window.UpdateLayout();
                    var read = window.FindControl<Button>("ReadActivity")!;
                    var stopAll = window.FindControl<Button>("StopAllSubmittedWork")!;
                    var stopGroup = window.FindControl<Border>("ActivityStopActions")!;
                    read.GetVisualAncestors().Should().Contain(window.FindControl<WrapPanel>("ActivityReadActions")!);
                    stopAll.GetVisualAncestors().Should().Contain(stopGroup).And.NotContain(read.GetVisualParent()!);
                    window.FindControl<Button>("ReviewStopAndDelete")!.GetVisualAncestors().Should().Contain(stopGroup);
                    stopAll.IsEffectivelyVisible.Should().BeTrue($"emergency stop stays visible at {width}px");
                    stopAll.IsEffectivelyEnabled.Should().BeTrue();
                    stopGroup.Bounds.Top.Should().BeGreaterThanOrEqualTo(read.GetVisualParent<Visual>()!.Bounds.Bottom, "destructive actions sit below routine reading");
                    var peer = ControlAutomationPeer.CreatePeerForElement(stopAll)!;
                    peer.GetName().Should().Be("Stop all work in every conversation");
                    peer.GetHelpText().Should().Contain("Nothing stops until you confirm");
                    read.Focus().Should().BeTrue();
                    var reached = false;
                    for (var step = 0; step < 40 && !reached; step++)
                    {
                        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                        window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                        reached = ReferenceEquals(window.FocusManager!.GetFocusedElement(), stopAll);
                    }
                    reached.Should().BeTrue($"Tab reaches Stop all work from Read activity at {width}px");
                }

                stops.Should().Be(0, "reading, layout and focus never request a stop");
                viewer.StopAllStatus.Should().BeEmpty();
                f.Count("security_audit_events").Should().Be(audits);
                f.Count("host_task_events").Should().Be(events);
                (await f.Store.ReadQueueAsync(f.Request.SessionId, f.Token)).Should().BeEquivalentTo(queue);
            }
            finally { window.Close(); viewer.Close(); }
        });
    }

    [WindowsFact]
    public async Task Restart_and_disposition_resolve_only_retained_exact_metadata_never_old_private_content_or_work()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var question = await WindowsSqliteTaskControlTests.WaitAsync(f);
        await f.RunAsync(() => f.Questions.SubmitAsync(question.Key, new(["show"]), RequestOrigin.LocalUi, f.Token));
        await WindowsSqliteSessionWorkspaceTests.FinishAsync(f, HostTaskState.Succeeded);
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        var service = WindowsSqliteSessionWorkspaceTests.Service(f, new());
        var page = await f.Store.ReadHistoryAsync(f.Request.SessionId, null, 50, f.Token);
        var receipt = page.Records.Single(record => record.Kind == SessionHistoryKind.Answer);
        var original = await service.ReadHistoryDetailAsync(f.Request.SessionId, receipt.Id, f.Token);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        service = WindowsSqliteSessionWorkspaceTests.Service(f, new());
        var restored = await service.ReadHistoryDetailAsync(f.Request.SessionId, receipt.Id, f.Token);
        restored.IsSameSnapshot(original).Should().BeTrue();
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var sink = new WindowsSqliteEvidenceSink(f.Paths);
        sink.Initialize();
        HostId<SessionIdentity>? revoked = null;
        var viewer = new SessionsViewModel(service,
            new(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
            access, NullLogger<SessionsViewModel>.Instance, revokeHistoryDetails: session =>
            {
                f.Count("host_questions").Should().Be(1, "private viewers retire before logical disposition");
                revoked = session;
            });
        await viewer.RefreshAsync();
        await viewer.SelectAsync(viewer.Sessions.Single());
        await viewer.PreviewDispositionAsync();
        await viewer.ConfirmDispositionAsync();
        revoked.Should().Be(f.Request.SessionId);
        viewer.Close();
        var redacted = await service.ReadHistoryDetailAsync(f.Request.SessionId, receipt.Id, f.Token);
        redacted.Reference.Should().Be(original.Reference);
        redacted.IsSameSnapshot(original).Should().BeFalse();
        redacted.Source.Should().Contain("Redacted").And.NotContain(question.Spec.Text);
        var foreign = () => service.ReadHistoryDetailAsync(new(Guid.NewGuid()), receipt.Id, f.Token);
        await foreign.Should().ThrowAsync<Exception>();
        (await f.Store.ReadHistoryAsync(f.Request.SessionId, null, 50, f.Token)).Records
            .Should().OnlyContain(record => record.Availability == SessionHistoryAvailability.Redacted);
    }
}
