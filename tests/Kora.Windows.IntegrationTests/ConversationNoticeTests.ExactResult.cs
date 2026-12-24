using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Documentation;
using Kora.Application.Configuration;
using Kora.Application.Voice;
using Kora.Application.Presentation;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Presentation;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class ConversationNoticeTests
{
    [Fact]
    public async Task ReadingTerminalResultNeverReviewsOrActivatesAnIndependentPendingQuestion()
    {
        using var f = new Fixture();
        await f.Initialize();
        var terminal = await f.Submit(ModelTurnOutcome.Succeeded);
        var waiting = await f.Submit(null);
        var question = await f.Clarify(waiting);
        await using var broker = f.Broker();
        var opened = 0;
        var viewer = f.Viewer(broker, async (content, current, resolve, token) =>
        {
            current().Should().BeTrue();
            content.ConversationMessage!.Request.Should().Be(terminal);
            content.Source.Should().Be("private answer marker");
            content.IsSameSnapshot(await resolve(token)).Should().BeTrue();
            opened++;
            return "Exact terminal result opened.";
        });
        viewer.ConversationNoticeQuestion = _ =>
            throw new InvalidOperationException("Reading a terminal result cannot capture or activate a question.");
        viewer.SetRoutineQuietSurfaceOpen(true);
        await viewer.RefreshAsync();
        await viewer.SelectAsync(viewer.Sessions.Single());
        await viewer.RefreshWorkAsync();
        var terminalNotice = viewer.LocalEvents.Single(item => item.Event.TaskId == terminal.TaskId);
        var questionNotice = viewer.LocalEvents.Single(item => item.Event.TaskId == waiting.TaskId);
        var before = await f.Storage.Store.ReadRetentionAsync(terminal.SessionId, f.Token);
        var tasks = f.Storage.Count("host_tasks");
        var audits = f.Storage.Count("security_audit_events");
        var changes = new List<string?>();
        viewer.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        viewer.SelectLocalEvent(terminalNotice);
        viewer.CanReadExactNoticeResult.Should().BeTrue();
        viewer.CanAnswerConversationNotice.Should().BeFalse();
        await viewer.ReadExactNoticeResultAsync(() => true);
        viewer.Status.Should().Be("Exact terminal result opened.");
        opened.Should().Be(1);
        viewer.SelectLocalEvent(questionNotice);
        viewer.CanReadExactNoticeResult.Should().BeFalse();
        viewer.CanAnswerConversationNotice.Should().BeFalse("reading a result cannot acknowledge question review");
        changes.Should().Contain(nameof(SessionsViewModel.CanReadExactNoticeResult))
            .And.Contain(nameof(SessionsViewModel.CanAnswerConversationNotice));
        await viewer.ReviewLocalEventAsync();
        viewer.CanAnswerConversationNotice.Should().BeTrue("the question still requires its own deliberate Review");
        viewer.CanReadExactNoticeResult.Should().BeFalse();
        viewer.SelectLocalEvent(terminalNotice);
        viewer.CanAnswerConversationNotice.Should().BeFalse("question review cannot authorize a different notice");
        viewer.CanReadExactNoticeResult.Should().BeTrue();
        (await f.Storage.Store.ReadQuestionsAsync(waiting.SessionId, f.Token)).Single().Key.Should().Be(question.Key);
        (await f.Storage.Store.ReadQuestionsAsync(waiting.SessionId, f.Token)).Single().Status.Should().Be(QuestionStatus.Pending);
        f.Storage.Count("host_tasks").Should().Be(tasks);
        f.Storage.Count("security_audit_events").Should().Be(audits);
        f.Storage.Count("scoped_grants").Should().Be(0);
        (await f.Storage.Store.ReadRetentionAsync(terminal.SessionId, f.Token)).Should().Be(before);
        viewer.Close();
    }

    [Fact]
    public async Task UnavailableNativeNoticeReaderRecordsFailedOperationWithoutRenewingOrDisclosingTheResult()
    {
        using var f = new Fixture();
        await f.Initialize();
        var request = await f.Submit(ModelTurnOutcome.Succeeded);
        await using var broker = f.Broker();
        var clipboard = new ResultClipboard();
        using var details = new DetailWindowController(new EmbeddedUserDocumentationProvider(), () => f.Access.CanInspect,
            new(NullLogger<NativeDetailRenderer>.Instance), clipboard,
            (_, _, _) => throw new InvalidOperationException("fake unavailable native reader"),
            NullLogger<DetailWindowController>.Instance);
        HostActivity? operation = null;
        var viewer = f.Viewer(broker, (content, current, resolve, token) =>
        {
            operation = HostActivity.RequireCurrent();
            return details.OpenConversationDetailAsync(content, null, current, resolve, token);
        });
        viewer.SetRoutineQuietSurfaceOpen(true);
        await viewer.RefreshAsync();
        await viewer.SelectAsync(viewer.Sessions.Single());
        await viewer.RefreshWorkAsync();
        viewer.SelectLocalEvent(viewer.LocalEvents.Single());
        var retention = await f.Storage.Store.ReadRetentionAsync(request.SessionId, f.Token);
        var tasks = f.Storage.Count("host_tasks");
        var audits = f.Storage.Count("security_audit_events");
        await viewer.ReadExactNoticeResultAsync(() => true);
        operation.Should().NotBeNull();
        operation!.Outcome.Should().Be(HostOperationOutcome.Failed);
        viewer.Status.Should().Be("Sessions could not be read. The cause is unknown. No current list is confirmed. Refresh the session list before choosing another operation.");
        viewer.Detail.Should().NotContain("private answer marker");
        clipboard.Writes.Should().Be(0);
        f.Storage.Count("host_tasks").Should().Be(tasks);
        f.Storage.Count("security_audit_events").Should().Be(audits);
        (await f.Storage.Store.ReadRetentionAsync(request.SessionId, f.Token)).Should().Be(retention);
        viewer.Close();
    }

    [WindowsFact]
    public async Task NativeTerminalNoticeReadsItsCompleteAnswerInIntegratedDetailsAndReturnsToExactNotice()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var service = WindowsSqliteSessionWorkspaceTests.Service(f.Storage, f.Access);
            var first = await service.CreateAsync(new("Duplicate title"), RequestOrigin.LocalUi, f.Token);
            var second = await service.CreateAsync(new("Duplicate title"), RequestOrigin.LocalUi, f.Token);
            const string answer = "## Exact retained result\n\nFirst paragraph.\n\nLast paragraph: immutable ending.";
            var exact = await f.Submit(ModelTurnOutcome.Succeeded, first.Authority.SessionId, answer);
            await f.Submit(ModelTurnOutcome.Succeeded, first.Authority.SessionId, "newer answer must never replace the exact old result");
            await f.Submit(ModelTurnOutcome.Succeeded, second.Authority.SessionId, "same title foreign session answer");
            using var native = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
            await using var admission = new AudioControlAdmission(f.Storage.Store, f.Storage.Store, new(f.Storage.Tasks));
            await using var markdown = new MarkdownDisplayConfigurationService(new MarkdownDisplaySettingsTests.Preferences(),
                admission, native.Audit, f.Storage.Time, NullLogger<MarkdownDisplayConfigurationService>.Instance);
            await native.InitializeAsync(null, markdownDisplayConfiguration: markdown);
            await using var broker = f.Broker();
            ResponseWindow? primary = null;
            var clipboard = new ResultClipboard();
            using var details = new DetailWindowController(native.Documents, () => f.Access.CanInspect,
                new(NullLogger<NativeDetailRenderer>.Instance), clipboard,
                (state, result, copy) => new SessionDetailView(primary!.SessionView, state, result, copy, native.Main),
                NullLogger<DetailWindowController>.Instance, markdownDisplay: markdown.CaptureAsync);
            var viewer = f.Viewer(broker, (content, admitted, resolve, token) =>
                details.OpenConversationDetailAsync(content, primary, admitted, resolve, token));
            await viewer.RefreshAsync();
            await viewer.SelectAsync(viewer.Sessions.Single(row => row.Authority.SessionId == exact.SessionId));
            var owner = new SessionsPresentationOwner(viewer);
            primary = new(native.Main);
            primary.AttachSessions(viewer, owner);
            primary.ShowSessions(expanded: true);
            primary.SessionView.ShowReviewTarget(activity: true);
            try
            {
                await viewer.RefreshWorkAsync();
                viewer.ComposerBody = "independent unsent input";
                var notice = viewer.LocalEvents.Single(item => item.Event.TaskId == exact.TaskId);
                var list = primary.SessionView.FindControl<ListBox>("ActivityNotices")!;
                list.SelectedItem = list.Items.OfType<SessionsViewModel.ChatNotice>().Single(row => row.Source == notice);
                primary.UpdateLayout();
                Button ReadResult() => list.GetVisualDescendants().OfType<Button>().Single(item =>
                    item.Name is "OpenNoticeResult" && item.DataContext is SessionsViewModel.ChatNotice row && row.Source == notice);
                var gesture = ReadResult();
                gesture.IsEnabled.Should().BeTrue();
                primary.SessionView.DetailsVisible.Should().BeFalse("observing and selecting a notice cannot disclose its body");
                var before = await f.Storage.Store.ReadRetentionAsync(exact.SessionId, f.Token);
                var tasks = f.Storage.Count("host_tasks");
                var audits = f.Storage.Count("security_audit_events");
                var selectedWork = viewer.SelectedWorkRecord;
                gesture.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await primary.SessionView.Operation;
                primary.UpdateLayout();
                primary.SessionView.DetailsVisible.Should().BeTrue(viewer.Status);
                var reader = primary.SessionView.GetVisualDescendants().OfType<DetailContentView>().Single();
                reader.FindControl<CheckBox>("SourceToggle")!.IsChecked = true;
                reader.FindControl<TextBox>("ContentReader")!.Text.Should().Be(answer);
                reader.FindControl<TextBlock>("DetailTitle")!.Text.Should().StartWith("Saved assistant answer");
                reader.FindControl<TextBlock>("ProvenanceLabel")!.Text.Should().Be(ConversationResponse.OnDeviceAnswerNotice);
                reader.GetVisualDescendants().OfType<TextBlock>().Where(block => block.IsEffectivelyVisible)
                    .Should().NotContain(block => block.Text != null && block.Text.Contains(exact.TaskId.Value.ToString("D"), StringComparison.Ordinal));
                reader.FindControl<Button>("CopySource")!.IsEffectivelyVisible.Should().BeFalse();
                reader.FindControl<Button>("CopySource")!.IsEnabled.Should().BeFalse();
                reader.FindControl<CheckBox>("DisclosureConfirmation")!.IsVisible.Should().BeFalse();
                reader.FindControl<TextBox>("SearchInput")!.Text = "immutable ending";
                reader.FindControl<Button>("FirstMatch")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var back = primary.SessionView.FindControl<Button>("BackToConversation")!;
                back.IsEnabled.Should().BeTrue();
                back.Content.Should().Be("Back to notice");
                back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                primary.FocusManager!.GetFocusedElement().Should().BeSameAs(ReadResult());
                viewer.SelectedLocalEvent.Should().Be(notice);
                viewer.SelectedSessionRecord!.Authority.SessionId.Should().Be(exact.SessionId);
                viewer.SelectedWorkRecord.Should().BeSameAs(selectedWork);
                viewer.ConversationMessages.Should().BeEmpty("reading a result does not populate or guess a conversation page");
                viewer.ComposerBody.Should().Be("independent unsent input");
                f.Storage.Count("host_tasks").Should().Be(tasks);
                f.Storage.Count("security_audit_events").Should().Be(audits);
                clipboard.Writes.Should().Be(0);
                (await f.Storage.Store.ReadRetentionAsync(exact.SessionId, f.Token)).Should().Be(before);
                (await f.Storage.Store.ReadWorkAsync(exact.SessionId, f.Access.ControlRevision, new(), f.Token))
                    .Tasks.Single(item => item.Task.Request == exact).CurrentSource.Should().BeFalse();

                f.Storage.Mutate("DELETE FROM conversation_messages WHERE request_id='" + exact.RequestId.Value.ToString("D") + "';");
                await details.RevalidateConversationDetailsAsync();
                reader.FindControl<TextBox>("ContentReader")!.Text.Should().BeEmpty();
                primary.SessionView.DetailsVisible.Should().BeFalse("old source failure cannot disclose a cached body or follow a newer task");
            }
            finally
            {
                viewer.ComposerBody = string.Empty;
                primary.Close();
            }
        });
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("private")]
    [InlineData("call")]
    [InlineData("missing")]
    [InlineData("unknown")]
    [InlineData("unavailable")]
    [InlineData("question")]
    [InlineData("done")]
    [InlineData("closed")]
    [InlineData("system")]
    public async Task ExactResultFailsClosedWithoutBodyEffectsOrRetargeting(string fault)
    {
        using var f = new Fixture();
        await f.Initialize();
        var outcome = fault is "question" ? (ModelTurnOutcome?)null : fault is "unknown" ? ModelTurnOutcome.Unknown
            : fault is "unavailable" ? ModelTurnOutcome.Unavailable : ModelTurnOutcome.Succeeded;
        var request = await f.Submit(outcome);
        if (fault is "question") { await f.Clarify(request); }
        await using var broker = f.Broker();
        var opened = 0;
        var viewer = f.Viewer(broker, (_, _, _, _) => { opened++; return Task.FromResult("opened"); });
        viewer.SetRoutineQuietSurfaceOpen(true);
        await viewer.RefreshAsync();
        await viewer.SelectAsync(viewer.Sessions.Single());
        await viewer.RefreshWorkAsync();
        var notice = viewer.LocalEvents.Single();
        viewer.SelectLocalEvent(notice);
        viewer.CanReadExactNoticeResult.Should().Be(fault is not "question");
        if (fault is "expired") { f.Storage.Time.Now = notice.Event.ExpiresAt; }
        if (fault is "private") { f.Access.CanInspect = false; f.Access.ControlRevision++; }
        if (fault is "call") { f.Access.CanControl = false; f.Access.ControlRevision++; }
        if (fault is "missing") { f.Storage.Mutate("DELETE FROM conversation_messages;"); }
        if (fault is "done")
        {
            await WindowsSqliteSessionWorkspaceTests.Service(f.Storage, f.Access)
                .ChangeLifecycleAsync(request.SessionId, new(1), false, RequestOrigin.LocalUi, f.Token);
        }
        if (fault is "closed") { viewer.SetRoutineQuietSurfaceOpen(false); }
        var tasks = f.Storage.Count("host_tasks");
        var audits = f.Storage.Count("security_audit_events");
        using (var root = HostActivity.BeginRoot(
            new(new(Guid.NewGuid()), request.SessionId, new(Guid.NewGuid()), fault is "system" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi),
            HostActivityLayer.Desktop, HostOperation.Presentation))
        { await viewer.ReadExactNoticeResultAsync(() => true); }
        opened.Should().Be(0);
        if (fault is "unknown" or "unavailable")
        {
            viewer.Status.Should().Be("Sessions could not be read. The cause is unknown. No current list is confirmed. Refresh the session list before choosing another operation.");
        }
        viewer.Detail.Should().NotContain("private answer marker");
        f.Storage.Count("host_tasks").Should().Be(tasks);
        f.Storage.Count("security_audit_events").Should().Be(audits);
        viewer.Close();
    }

    [Theory]
    [InlineData("source")]
    [InlineData("selection")]
    [InlineData("call")]
    [InlineData("window")]
    [InlineData("cancel")]
    public async Task LateReaderCallbacksMustResolveFreshAndCannotPublishAfterRetirement(string fault)
    {
        using var f = new Fixture();
        await f.Initialize();
        var request = await f.Submit(ModelTurnOutcome.Succeeded);
        await using var broker = f.Broker();
        Func<bool>? live = null;
        Func<CancellationToken, Task<AdmittedDetailContent>>? resolve = null;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var viewer = f.Viewer(broker, async (_, current, read, _) =>
        {
            live = current;
            resolve = read;
            entered.SetResult();
            await release.Task;
            if (fault is "cancel") { throw new OperationCanceledException(); }
            return "late successful reader must not publish";
        });
        viewer.SetRoutineQuietSurfaceOpen(true);
        await viewer.RefreshAsync();
        await viewer.SelectAsync(viewer.Sessions.Single());
        await viewer.RefreshWorkAsync();
        viewer.SelectLocalEvent(viewer.LocalEvents.Single());
        var pending = viewer.ReadExactNoticeResultAsync(() => true);
        await entered.Task;
        if (fault is "source") { f.Storage.Mutate("DELETE FROM conversation_messages;"); }
        if (fault is "selection") { viewer.SelectLocalEvent(null); }
        if (fault is "call") { f.Access.ControlRevision++; f.Access.CanControl = false; }
        if (fault is "window") { viewer.Close(); }
        if (fault is not "cancel")
        {
            using var root = HostActivity.BeginRoot(request, HostActivityLayer.Desktop, HostOperation.Storage);
            await resolve!.Invoking(read => read(f.Token)).Should().ThrowAsync<Exception>();
        }
        if (fault is "selection" or "call" or "window") { live!().Should().BeFalse(); }
        release.SetResult();
        await pending;
        viewer.Status.Should().NotContain("late successful reader");
        viewer.Close();
    }

    private sealed class ResultClipboard : IDetailClipboard
    {
        internal int Writes { get; private set; }
        public Task WriteAsync(IDetailView view, string source, string? htmlFragment, string? markdownSource) { Writes++; return Task.CompletedTask; }
    }
}
