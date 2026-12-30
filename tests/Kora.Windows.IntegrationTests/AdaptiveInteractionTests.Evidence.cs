using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Presentation;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    private static readonly string[] ActivitySearchControls = ["TimePeriod", "SearchText", "Search", "ResetFilters"];

    [Fact]
    public async Task Activity_search_renders_indeterminate_progress_only_while_the_current_read_is_pending()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            var reader = new PendingActivityReader();
            var motion = new SearchMotion();
            using var evidence = new EvidenceWindowController(f.Native.Main,
                new DurableEvidenceQuery(reader, f.Native.Access, f.Native.Time, NullLogger<DurableEvidenceQuery>.Instance),
                f.Native.Access, NullLogger<EvidenceViewModel>.Instance, f.Native.Access, motionSource: motion);
            evidence.Bind();
            evidence.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Audit, view));
            window.BindEvidenceNavigation(evidence.Open);
            evidence.Open();
            var view = (EvidenceView)window.PresentedHostedView!;
            var model = (EvidenceViewModel)view.DataContext!;
            var progress = view.FindControl<ProgressBar>("SearchProgress")!;
            var status = view.FindControl<TextBlock>("SearchStatus")!;
            AutomationProperties.GetLiveSetting(status).Should().Be(AutomationLiveSetting.Polite);
            var audit = evidence.OpeningOperation;
            AssertPending(audit);
            motion.Set(MotionPreference.ReducedMotion);
            Dispatcher.UIThread.RunJobs();
            progress.IsIndeterminate.Should().BeFalse();
            progress.IsVisible.Should().BeFalse();
            status.Text.Should().BeEmpty();
            ControlAutomationPeer.CreatePeerForElement(status)!.GetName().Should().Contain("Searching");
            motion.Set(MotionPreference.AnimationsEnabled);
            Dispatcher.UIThread.RunJobs();
            AssertPending(audit);
            reader.Read.SetException(new IOException("synthetic"));
            await audit;
            AssertIdle();
            status.Text.Should().Contain("failed");

            evidence.OpenLogs();
            window.Width = 490;
            var logs = evidence.OpeningOperation;
            AssertPending(logs);
            reader.Read.SetResult(reader.Page());
            await logs;
            AssertIdle();
            model.CanNext.Should().BeTrue();
            var next = model.NextAsync();
            AssertPending(next);
            reader.Read.SetResult(reader.Page());
            await next;
            AssertIdle();
            model.Select(model.Records.Single());
            var linked = model.ReadTraceAsync();
            AssertPending(linked);
            reader.Read.SetCanceled(TestContext.Current.CancellationToken);
            await linked;
            AssertIdle();
            model.HasPage.Should().BeFalse();

            var retired = model.SearchAsync();
            AssertPending(retired);
            window.FindControl<Button>("SessionsActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Sessions.InteractionOperation;
            Dispatcher.UIThread.RunJobs();
            AssertIdle();
            retired.IsCompleted.Should().BeFalse("cancellation still joins the reader");
            reader.Read.SetResult(reader.Page());
            await retired;
            model.HasPage.Should().BeFalse();
            AssertIdle();

            void AssertIdle()
            {
                model.IsSearching.Should().BeFalse();
                progress.IsVisible.Should().BeFalse();
                progress.IsIndeterminate.Should().BeFalse();
                motion.Subscribed.Should().BeFalse();
            }

            void AssertPending(Task operation)
            {
                window.UpdateLayout();
                using var frame = window.CaptureRenderedFrame();
                frame.Should().NotBeNull();
                operation.IsCompleted.Should().BeFalse();
                model.IsSearching.Should().BeTrue();
                status.IsEffectivelyVisible.Should().BeTrue();
                status.Text.Should().BeEmpty();
                ControlAutomationPeer.CreatePeerForElement(status)!.GetName().Should()
                    .Contain("Searching saved activity on this device.");
                ControlAutomationPeer.CreatePeerForElement(status)!.IsOffscreen().Should().BeFalse();
                status.Bounds.Height.Should().BePositive();
                var cancel = view.FindControl<Button>("CancelSearch")!;
                cancel.IsEffectivelyVisible.Should().BeTrue();
                status.Bounds.Height.Should().BeLessThanOrEqualTo(cancel.Bounds.Height + 1,
                    "the accessible status must not reserve a wrapped visible progress line");
                progress.IsEffectivelyVisible.Should().BeTrue();
                progress.IsIndeterminate.Should().BeTrue();
                progress.Bounds.Width.Should().BePositive();
                progress.Bounds.Height.Should().BePositive();
                motion.Subscribed.Should().BeTrue();
                var transforms = progress.GetVisualDescendants().Select(part => part.RenderTransform)
                    .OfType<TransformGroup>().SelectMany(group => group.Children).OfType<TranslateTransform>();
                transforms.Any(transform => transform.IsAnimating(TranslateTransform.XProperty))
                    .Should().BeTrue("the rendered indeterminate bar must be animated, not a static icon");
            }
        });
    }

    [Fact]
    public async Task Cancelled_link_restores_the_page_immediately_but_shutdown_joins_the_retired_reader()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            var reader = new PendingActivityReader();
            var motion = new SearchMotion();
            motion.Set(MotionPreference.ReducedMotion);
            using var evidence = new EvidenceWindowController(f.Native.Main,
                new DurableEvidenceQuery(reader, f.Native.Access, f.Native.Time, NullLogger<DurableEvidenceQuery>.Instance),
                f.Native.Access, NullLogger<EvidenceViewModel>.Instance, f.Native.Access, motionSource: motion);
            evidence.Bind();
            evidence.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Logs, view));
            evidence.OpenLogs();
            reader.Read.SetResult(reader.Page());
            await evidence.OpeningOperation;
            window.UpdateLayout();
            var view = (EvidenceView)window.PresentedHostedView!;
            var model = (EvidenceViewModel)view.DataContext!;
            var original = model.Records;
            view.GetVisualDescendants().OfType<Button>().Single(button => button.Name is "RecordLogs")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            using var frame = window.CaptureRenderedFrame();
            frame.Should().NotBeNull();
            view.FindControl<ProgressBar>("SearchProgress")!.IsVisible.Should().BeFalse();
            var status = view.FindControl<TextBlock>("SearchStatus")!;
            status.Text.Should().Contain("Checking saved activity");
            ControlAutomationPeer.CreatePeerForElement(status)!.IsOffscreen().Should().BeFalse();
            view.FindControl<Button>("CancelSearch")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            model.Records.Should().BeSameAs(original);
            var shutdown = evidence.PrepareShutdownAsync();
            shutdown.IsCompleted.Should().BeFalse();
            evidence.CaptureShutdownEligibility()().Should().BeFalse();
            reader.Read.SetResult(reader.Page());
            await shutdown.WaitAsync(TestContext.Current.CancellationToken);
            evidence.CaptureShutdownEligibility()().Should().BeTrue();
            model.HasPage.Should().BeFalse();
        });
    }

    private sealed class PendingActivityReader : IEvidenceReader
    {
        internal TaskCompletionSource<EvidenceReadBatch> Read { get; private set; } = null!;

        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Read = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return new(Read.Task);
        }

        internal EvidenceReadBatch Page()
        {
            var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                System.Diagnostics.ActivityTraceFlags.Recorded, "Kora.Application", "1", "session.request",
                System.Diagnostics.ActivityKind.Internal);
            var record = new EvidenceRecord(new(EvidenceSource.Log, new(Guid.NewGuid())), DateTimeOffset.UnixEpoch,
                null, EvidenceSegmentStatus.Present, HostRequest.Create(RequestOrigin.LocalUi), trace, null, null, "Error", "Test", 1,
                "Synthetic activity", new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), null, null, []);
            return new(new(2, 0, 0, 0), [new(new(1, EvidenceSource.Log, record.Reference.Id.Value.ToString("D"), -1), record)],
                null, true, false);
        }
    }

    private sealed class SearchMotion : IMotionPreferenceSource
    {
        private Action? notify;
        private MotionPreference preference = MotionPreference.AnimationsEnabled;
        internal bool Subscribed => notify is not null;
        public MotionPreference Read() => preference;
        public IDisposable Subscribe(Action changed)
        {
            notify = changed;
            return new Subscription(() => notify = null);
        }
        internal void Set(MotionPreference value)
        {
            preference = value;
            notify?.Invoke();
        }
        private sealed class Subscription(Action unsubscribe) : IDisposable
        {
            public void Dispose() => unsubscribe();
        }
    }

    [Fact]
    public async Task Audit_view_reads_real_bounded_records_in_the_shell_and_releases_private_results_when_hidden()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            var window = f.Window!;
            f.Model.ComposerBody = "keep while reading audit";
            using var evidence = new EvidenceWindowController(f.Native.Main, f.Native.Evidence, f.Native.Access,
                NullLogger<EvidenceViewModel>.Instance, f.Native.Access);
            evidence.Bind();
            evidence.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Audit, view));
            window.BindEvidenceNavigation(evidence.Open, evidence.OpenLogs);
            var opens = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<EvidenceWindow>((_, _) => opens++);
            window.FindControl<Button>("AuditActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await evidence.OpeningOperation;
            var view = (EvidenceView)window.FindControl<ContentControl>("HostedViewContent")!.Content!;
            var model = (EvidenceViewModel)view.DataContext!;
            view.FindControl<Button>("CloseView").Should().BeNull();
            window.FindControl<Button>("CloseWorkbench")!.IsEffectivelyVisible.Should().BeTrue();
            model.CanQuery.Should().BeTrue();
            model.Source.Should().Be(EvidenceSource.AuthorityAudit);
            model.HasPage.Should().BeTrue();
            view.FindControl<TabControl>("HistoryTabs").Should().BeNull();
            view.FindControl<Expander>("RawData").Should().BeNull();
            view.FindControl<Button>("Technical").Should().BeNull();
            view.FindControl<Button>("ExportPage").Should().BeNull();
            model.DestinationDescription.Should().Contain("decisions");
            var input = view.FindControl<TextBox>("SearchText")!;
            var search = view.FindControl<Button>("Search")!;
            var actions = view.FindControl<StackPanel>("SearchActions")!;
            var area = view.FindControl<StackPanel>("SearchArea")!;
            var clear = view.FindControl<Button>("ResetFilters")!;
            clear.IsVisible.Should().BeFalse("an empty message filter has no clear icon");
            AutomationProperties.GetName(clear).Should().Be("Clear search text");
            input.InnerRightContent.Should().BeSameAs(clear);
            void CheckSearchWidth()
            {
                if (string.IsNullOrEmpty(input.Text)) { input.Text = "Synthetic filter"; }
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var x = input.TranslatePoint(default, area)!.Value.X;
                var button = actions.TranslatePoint(default, area)!.Value;
                var inputBottom = input.TranslatePoint(new Point(0, input.Bounds.Height), area)!.Value.Y;
                var right = button.X + actions.Bounds.Width;
                var clearX = clear.TranslatePoint(default, input)!.Value.X;
                clearX.Should().BeGreaterThan(input.Bounds.Width / 2);
                (clearX + clear.Bounds.Width).Should().BeLessThanOrEqualTo(input.Bounds.Width);
                var text = input.GetVisualDescendants().OfType<TextPresenter>().Single();
                (text.TranslatePoint(default, input)!.Value.X + text.Bounds.Width).Should().BeLessThanOrEqualTo(clearX + 1);
                input.GetVisualDescendants().OfType<Button>().Where(item => item.IsEffectivelyVisible)
                    .Should().ContainSingle().Which.Should().BeSameAs(clear);
                right.Should().BeLessThanOrEqualTo(area.Bounds.Width + 1);
                if (button.Y >= inputBottom)
                {
                    x.Should().BeApproximately(0, 1);
                    input.Bounds.Width.Should().BeApproximately(area.Bounds.Width, 1);
                    return;
                }
                (button.X - (x + input.Bounds.Width)).Should().BeApproximately(10, 1);
                right.Should().BeApproximately(area.Bounds.Width, 1);
            }
            window.Width = 920;
            CheckSearchWidth();
            var initialRow = area.Bounds.Width;
            var initialWidth = input.Bounds.Width;
            Grid.GetRow(view.FindControl<StackPanel>("SearchInput")!).Should().Be(1);
            window.Width = 1250;
            CheckSearchWidth();
            area.Bounds.Width.Should().BeGreaterThan(initialRow);
            Grid.GetRow(view.FindControl<StackPanel>("SearchInput")!).Should().Be(0);
            input.Bounds.Width.Should().BeLessThan(initialWidth, "wide layouts share a row with labelled filters");
            window.Width = 460;
            CheckSearchWidth();
            window.Width = 720;
            CheckSearchWidth();
            foreach (var name in ActivitySearchControls)
            {
                var control = view.FindControl<Control>(name)!;
                control.Focus().Should().BeTrue();
                var origin = control.TranslatePoint(default, view)!.Value;
                origin.X.Should().BeGreaterThanOrEqualTo(0);
                (origin.X + control.Bounds.Width).Should().BeLessThanOrEqualTo(view.Bounds.Width);
            }
            view.FindControl<ScrollViewer>("ExactFilters").Should().BeNull();
            view.FindControl<TextBox>("TraceId").Should().BeNull();
            evidence.OpenLogs();
            await evidence.OpeningOperation;
            model.Source.Should().Be(EvidenceSource.Log);
            CheckSearchWidth();
            window.Width = 460;
            CheckSearchWidth();
            input.Bounds.Width.Should().BeApproximately(area.Bounds.Width, 1);
            window.Width = 1250;
            CheckSearchWidth();
            model.Severity = EvidenceSeverity.Information;
            model.SessionFilter = f.Conversation.Authority.SessionId.Value.ToString("D");
            clear.Focus().Should().BeTrue();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            input.IsFocused.Should().BeTrue();
            model.Severity.Should().Be(EvidenceSeverity.Information);
            model.SessionFilter.Should().Be(f.Conversation.Authority.SessionId.Value.ToString("D"));
            model.HasPage.Should().BeFalse();
            model.Severity = EvidenceSeverity.Warning;
            input.Text = "some text";
            CheckSearchWidth();
            evidence.Open();
            await evidence.OpeningOperation;
            model.Source.Should().Be(EvidenceSource.AuthorityAudit);
            model.SafeText.Should().BeEmpty();
            model.Severity.Should().BeNull();
            model.SessionFilter.Should().BeEmpty();
            model.HasPage.Should().BeTrue();
            await model.SearchAsync();
            window.UpdateLayout();
            view.FindControl<StackPanel>("TechnicalDetails").Should().BeNull();
            view.FindControl<Button>("ExportPage").Should().BeNull();
            view.FindControl<Expander>("RawData").Should().BeNull();
            view.FindControl<TextBlock>("EvidenceBody").Should().BeNull();
            view.FindControl<TextBox>("LiteralQuery").Should().BeNull();
            view.FindControl<Button>("OpenTools").Should().BeNull();
            view.FindControl<Button>("LeaveTools").Should().BeNull();
            model.LoadedPageStatus.Should().NotBeNull("the explicit query must publish its actual bounded page outcome");
            window.ActiveActivity.Should().Be(WorkbenchActivity.Audit);
            opens.Should().Be(0);
            window.FindControl<Button>("SessionsActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Sessions.InteractionOperation;
            Dispatcher.UIThread.RunJobs();
            window.ActiveActivity.Should().Be(WorkbenchActivity.Sessions);
            window.IsExpanded.Should().BeTrue();
            window.PresentedHostedView.Should().BeNull();
            model.Records.Should().BeEmpty();
            model.LoadedPageStatus.Should().BeNull();
            model.CanQuery.Should().BeFalse();
            window.FindControl<Button>("AuditActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await evidence.OpeningOperation;
            window.ActiveActivity.Should().Be(WorkbenchActivity.Audit);
            window.PresentedHostedView.Should().BeSameAs(view);
            model.CanQuery.Should().BeTrue();
            model.HasPage.Should().BeTrue();
            view.FindControl<Expander>("RawData").Should().BeNull();
            opens.Should().Be(0);
            window.ShowSessions(false, activate: false);
            view.FindControl<TextBlock>("EvidenceBody").Should().BeNull();
            model.LoadedPageStatus.Should().BeNull();
            model.Records.Should().BeEmpty();
            model.CanQuery.Should().BeFalse();
            model.Status.Should().Contain("cleared").And.Contain("view");
            f.Model.ComposerBody.Should().Be("keep while reading audit");
            f.Admission.Calls.Should().Be(0);
        });
    }
}
