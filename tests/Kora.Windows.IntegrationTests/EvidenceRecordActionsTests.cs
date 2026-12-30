using System.Diagnostics;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class EvidenceRecordActionsTests
{
    [Theory]
    [InlineData(390, "ellipsis-pointer", true)]
    [InlineData(1000, "ellipsis-keyboard", false)]
    public Task EllipsisMenusAlignWithTheirButtonAndStayOnScreenWithoutRetargeting(int width, string gesture, bool audit) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var source = audit ? EvidenceSource.AuthorityAudit : EvidenceSource.Log;
            var records = Enumerable.Range(0, 2).Select(index => Record($"Event {index}") with
            {
                Reference = new(source, new(Guid.NewGuid())),
                Audit = audit ? Audit(SecurityAuditOutcome.Succeeded) : null,
            }).ToArray();
            var target = records[^1];
            var reader = new Reader(records);
            var model = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: source);
            var window = new EvidenceWindow(model) { Width = width, Height = 520 };
            window.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Kora/"))
            { Source = new Uri("avares://Kora/Assets/ThemeResources.axaml") });
            window.RequestedThemeVariant = audit ? ThemeVariant.Dark : ThemeVariant.Light;
            window.Show();
            var overlayPopups = HeadlessTestApp.Options.OverlayPopups;
            try
            {
                HeadlessTestApp.Options.OverlayPopups = true;
                await model.SearchAsync();
                var list = window.FindControl<ListBox>("Records")!;
                list.SelectedItem = records[0];
                list.ScrollIntoView(target);
                window.UpdateLayout();
                var row = list.ContainerFromItem(target)!;
                var button = row.GetVisualDescendants().OfType<Button>().Single(control =>
                    string.Equals(control.Name, "RecordMenu", StringComparison.Ordinal));
                var screen = window.Screens.ScreenFromVisual(window)!;
                window.Position = new(screen.WorkingArea.X + 20, screen.WorkingArea.Y + 20);
                OpenAndCheck(atEdge: false, separatePopup: false);
                HeadlessTestApp.Options.OverlayPopups = false;
                OpenAndCheck(atEdge: false, separatePopup: true);
                var anchorBottom = button.PointToScreen(new(button.Bounds.Width, button.Bounds.Height));
                window.Position = new(screen.WorkingArea.Right - (int)Math.Ceiling(window.Bounds.Width * window.RenderScaling),
                    window.Position.Y + screen.WorkingArea.Bottom - anchorBottom.Y - 4);
                OpenAndCheck(atEdge: true, separatePopup: true);
                reader.Calls.Should().Be(1);

                void OpenAndCheck(bool atEdge, bool separatePopup)
                {
                    Open(window, row, gesture);
                    var menu = row.ContextMenu!;
                    menu.IsOpen.Should().BeTrue();
                    menu.UpdateLayout();
                    var popup = TopLevel.GetTopLevel(menu)!;
                    if (separatePopup)
                    { popup.Should().NotBeSameAs(window, "screen-edge positioning needs a separate popup, not the headless overlay"); }
                    else { popup.Should().BeSameAs(window); }
                    using var frame = popup.CaptureRenderedFrame();
                    frame.Should().NotBeNull();
                    var top = menu.PointToScreen(default);
                    var bottom = menu.PointToScreen(new(menu.Bounds.Width, menu.Bounds.Height));
                    var anchor = button.PointToScreen(new(button.Bounds.Width, button.Bounds.Height));
                    Math.Abs(bottom.X - anchor.X).Should().BeLessThanOrEqualTo(2,
                        "the popup's right edge follows the actual trailing button, not the row's left edge");
                    if (!atEdge) { top.Y.Should().BeGreaterThanOrEqualTo(anchor.Y - 1); }
                    top.X.Should().BeGreaterThanOrEqualTo(screen.WorkingArea.X);
                    top.Y.Should().BeGreaterThanOrEqualTo(screen.WorkingArea.Y);
                    bottom.X.Should().BeLessThanOrEqualTo(screen.WorkingArea.Right);
                    bottom.Y.Should().BeLessThanOrEqualTo(screen.WorkingArea.Bottom);
                    list.SelectedItem.Should().BeSameAs(records[0]);
                    menu.Close();
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    menu.IsOpen.Should().BeFalse();
                    // Separate headless popups do not emulate OS owner reactivation after closing.
                    if (!separatePopup && string.Equals(gesture, "ellipsis-keyboard", StringComparison.Ordinal))
                    { button.IsKeyboardFocusWithin.Should().BeTrue(); }
                }
            }
            finally
            {
                HeadlessTestApp.Options.OverlayPopups = overlayPopups;
                window.Close();
            }
        });

    [Fact]
    public Task AuditLogsKeyboardRouteIsTheRowMenuAndReadsTheInvokedRow() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                ActivityTraceFlags.Recorded, "Kora.Application", "1", "session.request", ActivityKind.Internal);
            var first = Record("Other event") with
            {
                Reference = new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())),
                Audit = Audit(SecurityAuditOutcome.Succeeded),
            };
            var target = Record("Invoked event") with
            {
                Reference = new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())),
                Audit = Audit(SecurityAuditOutcome.Succeeded),
                Trace = trace,
            };
            var reader = new Reader([first, target]);
            var model = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.AuthorityAudit);
            var window = new EvidenceWindow(model) { Width = 390, Height = 520 };
            window.Show();
            try
            {
                await model.SearchAsync();
                var list = window.FindControl<ListBox>("Records")!;
                list.SelectedItem = first;
                window.UpdateLayout();
                var firstRow = list.ContainerFromItem(first)!;
                firstRow.GetVisualDescendants().OfType<Button>().Should()
                    .NotContain(button => string.Equals(button.Name, "RecordLogs", StringComparison.Ordinal));
                Open(window, firstRow, "shift-f10");
                firstRow.ContextMenu!.Items.OfType<MenuItem>().Select(item => item.Header).Should()
                    .Contain("Copy details...").And.NotContain("View application logs");
                firstRow.ContextMenu.Close();

                var row = list.ContainerFromItem(target)!;
                var logs = row.GetVisualDescendants().OfType<Button>().Single(button =>
                    string.Equals(AutomationProperties.GetName(button), "View application logs", StringComparison.Ordinal));
                row.Focus(NavigationMethod.Tab).Should().BeTrue();
                window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                logs.IsFocused.Should().BeFalse("Tab leaves the record list, so the icon is a pointer shortcut and the row menu is the keyboard route");

                Open(window, row, "shift-f10");
                var menu = row.ContextMenu!;
                var items = menu.Items.OfType<MenuItem>().ToList();
                items.Where(item => Equals(item.Header, "View application logs")).Should().ContainSingle();
                var logsItem = items.Single(item => Equals(item.Header, "View application logs"));
                reader.Calls.Should().Be(1, "opening the row menu does not read additional records");
                list.SelectedItem.Should().BeSameAs(first, "opening the menu does not select the row");
                for (var presses = 0; !logsItem.IsSelected && presses <= items.Count; presses++)
                {
                    window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                    window.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                }
                logsItem.IsSelected.Should().BeTrue("arrow keys move through the open row menu to the logs item");
                menu.IsOpen.Should().BeTrue();
                reader.Calls.Should().Be(1, "moving through the menu does not run any item");
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                await window.View.RecordActionOperation;

                reader.Calls.Should().Be(2);
                reader.LastQuery.Should().BeEquivalentTo(new { Source = EvidenceSource.All, target.Host!.SessionId, trace.TraceId, trace.SpanId });
                model.DestinationTitle.Should().Be("Application logs");
                window.FindControl<Button>("Back")!.IsFocused.Should().BeTrue();
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task RecordRowsAnnounceAConciseSafeNameInsteadOfTheSerializedRecord() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var denied = Record("Denied change") with { Audit = Audit(SecurityAuditOutcome.Denied) };
            var warning = Record("Disk check finished") with { Level = "Warning" };
            var repeat = warning with { Reference = new(EvidenceSource.Log, new(Guid.NewGuid())),
                CommittedUtc = warning.CommittedUtc!.Value.AddHours(-2) };
            var records = new[] { denied, warning, repeat };
            var serialized = records.Select(record => record.ToString()).ToArray();
            var reader = new Reader(records);
            var model = Model(reader);
            var window = new EvidenceWindow(model) { Width = 1000, Height = 900 };
            window.Show();
            try
            {
                await model.SearchAsync();
                window.UpdateLayout();
                var list = window.FindControl<ListBox>("Records")!;
                var names = new List<string>();
                foreach (var record in records)
                {
                    var row = (ListBoxItem)list.ContainerFromItem(record)!;
                    var peer = ControlAutomationPeer.CreatePeerForElement(row)!;
                    var name = peer.GetName();
                    name.Should().Be(ActivityDisplay.RowName(record, model.RecordStatement(record), starting: false));
                    name.Should().Contain(ActivityDisplay.Result(record)).And.Contain(ActivityDisplay.Time(record))
                        .And.NotContain(nameof(EvidenceRecord)).And.NotContain("{").And.NotContain("\n")
                        .And.NotContain(record.Reference.Id.Value.ToString("D"))
                        .And.NotContain(record.Host!.SessionId.Value.ToString("D"));
                    name.Length.Should().BeLessThan(160, "the row name is a short summary, not the serialized record");
                    row.GetVisualDescendants().Where(control => string.Equals(
                        AutomationProperties.GetName(control), name, StringComparison.Ordinal))
                        .Should().BeEmpty("the summary is announced once, on the row");
                    names.Add(name);

                    row.ClearValue(AutomationProperties.NameProperty);
                    peer.GetName().Should().Contain(nameof(EvidenceRecord), "without a row name the peer falls back to the serialized record");
                    AutomationProperties.SetName(row, name);

                    peer.GetProvider<ISelectionItemProvider>()!.Select();
                    list.SelectedItem.Should().BeSameAs(record, "the named row keeps its accessible selection action");
                }
                names.Should().OnlyHaveUniqueItems("rows with the same statement remain distinguishable by time");
                names[0].Should().StartWith("A change to a conversation's AI settings was not allowed. Denied. ");

                var repeatRow = list.ContainerFromItem(repeat)!;
                Open(window, repeatRow, "shift-f10");
                repeatRow.ContextMenu!.Items.OfType<MenuItem>().Select(item => item.Header).Should().Contain("Copy details...");
                repeatRow.ContextMenu.Close();
                records.Select(record => record.ToString()).Should().Equal(serialized, "presentation never changes the recorded evidence");
                reader.Calls.Should().Be(1, "naming rows performs no additional reads");
            }
            finally { window.Close(); }
        });

    [Theory]
    [InlineData("pointer")]
    [InlineData("shift-f10")]
    [InlineData("apps")]
    [InlineData("ellipsis-pointer")]
    [InlineData("ellipsis-keyboard")]
    public Task TheInvokedRowOwnsTheCopyReviewWithoutChangingSelectionOrCopyingBeforeConfirmation(string gesture) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var first = Record("First event");
            var target = Record("Second event") with
            {
                Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
                {
                    ["Password"] = new(EvidenceValueKind.Text, "private-secret"),
                    ["Recovery"] = new(EvidenceValueKind.Text, "untrusted recovery"),
                    ["SecurityAudit"] = new(EvidenceValueKind.Boolean, "true"),
                },
                Scopes = [new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
                { ["Path"] = new(EvidenceValueKind.Text, "private-path") }],
                RelatedSegments = [new(new string('a', 32), new string('b', 16), EvidenceSegmentStatus.Present,
                    new(EvidenceSource.Span, new(Guid.NewGuid())))],
            };
            var writes = new List<string>();
            var reader = new Reader([first, target]);
            var model = Model(reader);
            var window = new EvidenceWindow(model, writeRecordDetails: text => { writes.Add(text); return Task.CompletedTask; });
            window.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Kora/"))
            { Source = new Uri("avares://Kora/Assets/ThemeResources.axaml") });
            window.Show();
            try
            {
                await model.SearchAsync();
                var list = window.FindControl<ListBox>("Records")!;
                list.SelectedItem = first;
                window.UpdateLayout();
                var row = list.ContainerFromItem(target)!;
                row.GetVisualDescendants().OfType<HyperlinkButton>().Should().NotContain(link =>
                    (link.Content as string)!.StartsWith("Linked record", StringComparison.Ordinal));
                Open(window, row, gesture);
                list.SelectedItem.Should().BeSameAs(first);
                var menu = row.ContextMenu!;
                menu.Items.OfType<MenuItem>().Should().NotContain(item =>
                    (item.Header as string)!.StartsWith("Linked record", StringComparison.Ordinal));
                menu.IsOpen.Should().BeTrue();
                menu.Items.OfType<MenuItem>().Single(item => string.Equals(item.Header as string, "Copy details...", StringComparison.Ordinal))
                    .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await window.View.RecordActionOperation;
                window.FindControl<Border>("RecordCopyReview")!.IsVisible.Should().BeTrue();
                window.FindControl<TextBlock>("RecordCopyStatement")!.Text.Should().Be("Second event");
                writes.Should().BeEmpty();
                list.SelectedItem.Should().BeSameAs(first);
                window.FindControl<Button>("ConfirmRecordCopy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.View.RecordActionOperation;
                writes.Should().ContainSingle();
                writes[0].Should().Contain("Statement: Second event").And.Contain("Category: Unknown").And.NotContain("Category: Test")
                    .And.Contain("Source: Diagnostic log").And.NotContain("Committed interaction audit").And.NotContain("SecurityAudit")
                    .And.Contain("Result: Information").And.Contain("Related to: Session activity")
                    .And.Contain("Record ID: " + target.Reference.Id.Value.ToString("D"))
                    .And.NotContain("First event").And.NotContain("private-secret").And.NotContain("untrusted recovery")
                    .And.NotContain("private-path").And.NotContain("Password");
                window.FindControl<TextBlock>("RecordActionStatus")!.Text.Should().Contain("copied");
                window.FindControl<Button>("ConfirmRecordCopy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.View.RecordActionOperation;
                writes.Should().ContainSingle("confirmation is single-use");
                reader.Calls.Should().Be(1, "copying uses only the exact admitted row");
                var shortcut = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.C, KeyModifiers = KeyModifiers.Control };
                window.View.RaiseEvent(shortcut);
                shortcut.Handled.Should().BeTrue("generic clipboard shortcuts remain blocked");
            }
            finally { window.Close(); }
        });

    [Theory]
    [InlineData("filter")]
    [InlineData("privacy")]
    [InlineData("revision")]
    [InlineData("hide")]
    [InlineData("cancel")]
    public Task CopyReviewCannotDiscloseARetiredOrCancelledRow(string retirement) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var record = Record("Private event");
            var reader = new Reader([record]);
            var admitted = true;
            long revision = 1;
            var model = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => admitted,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log, accessRevision: () => revision);
            var writes = 0;
            var window = new EvidenceWindow(model, writeRecordDetails: _ => { writes++; return Task.CompletedTask; });
            window.Show();
            try
            {
                await model.SearchAsync();
                window.UpdateLayout();
                var row = window.FindControl<ListBox>("Records")!.ContainerFromItem(record)!;
                Open(window, row, "shift-f10");
                row.ContextMenu!.Items.OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await window.View.RecordActionOperation;
                switch (retirement)
                {
                    case "filter": model.SafeText = "changed"; break;
                    case "privacy": admitted = false; model.EnsurePresentationAdmission(); break;
                    case "revision": revision++; model.EnsurePresentationAdmission(); break;
                    case "hide": window.Hide(); break;
                    case "cancel": window.FindControl<Button>("CancelRecordCopy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); break;
                }
                window.FindControl<Border>("RecordCopyReview")!.IsVisible.Should().BeFalse();
                window.FindControl<TextBlock>("RecordCopyStatement")!.Text.Should().BeNullOrEmpty();
                window.FindControl<Button>("ConfirmRecordCopy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.View.RecordActionOperation;
                writes.Should().Be(0);
                reader.Calls.Should().Be(1);
            }
            finally { window.Close(); }
        });

    [WindowsFact]
    public Task AFailedTransferIsVisibleAndDoesNotClaimSuccessOrRetry() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var record = Record("A record");
            var model = Model(new([record]));
            var writes = 0;
            var window = new EvidenceWindow(model, writeRecordDetails: _ => { writes++; throw new IOException("clipboard busy"); });
            window.Show();
            try
            {
                await model.SearchAsync();
                window.UpdateLayout();
                var row = window.FindControl<ListBox>("Records")!.ContainerFromItem(record)!;
                Open(window, row, "apps");
                row.ContextMenu!.Items.OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await window.View.RecordActionOperation;
                window.FindControl<Button>("ConfirmRecordCopy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.View.RecordActionOperation;
                writes.Should().Be(1);
                window.FindControl<TextBlock>("RecordActionStatus")!.Text.Should()
                    .Contain("No successful copy is confirmed").And.NotContain("details copied");
                window.FindControl<Border>("RecordCopyReview")!.IsVisible.Should().BeFalse();
            }
            finally { window.Close(); }
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AuditCopyUsesSafeTypedReferencesAndReportsOnlyConfirmedTransferCompletion(bool revokeDuringTransfer) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var record = Record("Unused diagnostic template") with
            {
                Audit = Audit(SecurityAuditOutcome.Succeeded),
                ContentOmitted = true,
                AuditSequence = 23,
                AuthorityProvenance = new(1, "authority_audit", 1, new string('a', 64),
                    new string('b', 32), new string('c', 16), new(4), new(2), null, null, null, null, null, []),
            };
            var admitted = true;
            var reader = new Reader([record]);
            var model = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => admitted,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
            var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            string? transferred = null;
            var window = new EvidenceWindow(model, writeRecordDetails: text => { transferred = text; return completed.Task; });
            window.Show();
            try
            {
                await model.SearchAsync();
                window.UpdateLayout();
                var row = window.FindControl<ListBox>("Records")!.ContainerFromItem(record)!;
                Open(window, row, "shift-f10");
                row.ContextMenu!.Items.OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await window.View.RecordActionOperation;
                window.FindControl<Button>("ConfirmRecordCopy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var operation = window.View.RecordActionOperation;
                operation.IsCompleted.Should().BeFalse();
                transferred.Should().Contain("Category: Settings change").And.Contain("Result: Succeeded")
                    .And.Contain("Action: session.provider-profile").And.Contain("Commit sequence: 23")
                    .And.Contain("Intent revision: 4").And.Contain("Session generation: 2")
                    .And.Contain("Trace ID: " + new string('b', 32)).And.Contain("Some content did not fit")
                    .And.NotContain("Unused diagnostic template");
                window.FindControl<TextBlock>("RecordActionStatus")!.Text.Should().BeNullOrEmpty();
                if (revokeDuringTransfer) { admitted = false; model.EnsurePresentationAdmission(); }
                completed.SetResult();
                await operation;
                window.FindControl<TextBlock>("RecordActionStatus")!.Text.Should().Contain(revokeDuringTransfer
                    ? "access to the record changed" : "Record details copied");
                reader.Calls.Should().Be(1);
            }
            finally { completed.TrySetResult(); window.Close(); }
        });

    [Theory]
    [InlineData(false, 390)]
    [InlineData(true, 390)]
    [InlineData(false, 1000)]
    [InlineData(true, 1000)]
    public Task RowsExposeCategoryContextAndActualResultWithPersistentThemeAwareBorders(bool dark, int width) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var records = new[]
            {
                Record("The application could not finish this operation. This important explanation remains readable when the window is narrow, without truncating the statement or moving its contextual actions.") with { Host = null, Level = "Error" },
                Record("Session warning") with { Level = "Warning", Category = "Kora.SessionsViewModel" },
                Record("Requested") with { Audit = Audit(SecurityAuditOutcome.Requested) },
                Record("Succeeded") with { Audit = Audit(SecurityAuditOutcome.Succeeded) },
                Record("Unknown") with { Audit = Audit(SecurityAuditOutcome.Unknown) },
                Record("Denied") with { Audit = Audit(SecurityAuditOutcome.Denied) },
            };
            var model = Model(new(records));
            var window = new EvidenceWindow(model) { Width = width, Height = 1100,
                RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
            window.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Kora/"))
            { Source = new Uri("avares://Kora/Assets/ThemeResources.axaml") });
            window.Show();
            try
            {
                await model.SearchAsync();
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                var list = window.FindControl<ListBox>("Records")!;
                var restingPositions = records.Select(record => list.ContainerFromItem(record)!.GetVisualDescendants()
                    .OfType<TextBlock>().Single(text => string.Equals(text.Name, "RecordStatement", StringComparison.Ordinal))
                    .TranslatePoint(default, list)!.Value.X).ToArray();
                restingPositions.Distinct().Should().ContainSingle("the list is flat, not a hierarchy");
                foreach (var record in records)
                {
                    var row = list.ContainerFromItem(record)!;
                    var border = row.GetVisualDescendants().OfType<Border>().Single(control =>
                        string.Equals(control.Name, "RecordResultBorder", StringComparison.Ordinal));
                    var brush = border.BorderBrush;
                    brush.Should().BeAssignableTo<ISolidColorBrush>();
                    border.BorderThickness.Should().Be(new Thickness(3, 0, 0, 0));
                    var icon = row.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(control =>
                        string.Equals(control.Name, "RecordContextIcon", StringComparison.Ordinal));
                    AutomationProperties.GetName(icon).Should().Be(record.Host is null ? "Application activity" : "Session activity");
                    icon.Bounds.Size.Should().Be(new Size(16, 16));
                    var iconLeft = icon.TranslatePoint(default, list)!.Value.X;
                    var resultLeft = border.TranslatePoint(default, list)!.Value.X;
                    var labels = row.GetVisualDescendants().OfType<TextBlock>().ToArray();
                    var category = labels.SingleOrDefault(text => string.Equals(text.Name, "RecordCategory", StringComparison.Ordinal));
                    if (record.Audit is not null) { category!.Text.Should().Be("Settings change"); }
                    else if (record.Category is "Kora.SessionsViewModel") { category!.Text.Should().Be("Conversations"); }
                    else { category.Should().BeNull("an unknown logger must not masquerade as an application category"); }
                    labels.Single(text => string.Equals(text.Name, "RecordResult", StringComparison.Ordinal)).Text.Should()
                        .Be(record.Audit?.Outcome == SecurityAuditOutcome.Unknown ? "Unconfirmed" : record.Audit?.Outcome.ToString() ?? record.Level);
                    row.GetVisualDescendants().OfType<Expander>().Should().BeEmpty();
                    list.SelectedItem = record;
                    row.Focus(NavigationMethod.Tab);
                    window.UpdateLayout();
                    border.BorderBrush.Should().BeSameAs(brush, "selection and focus do not replace the result border");
                    icon.TranslatePoint(default, list)!.Value.X.Should().Be(iconLeft);
                    border.TranslatePoint(default, list)!.Value.X.Should().Be(resultLeft);
                    var statement = labels.Single(text => string.Equals(text.Name, "RecordStatement", StringComparison.Ordinal));
                    var actions = row.GetVisualDescendants().OfType<StackPanel>().Single(panel => string.Equals(panel.Name, "RecordActions", StringComparison.Ordinal));
                    var statementBounds = statement.Bounds;
                    actions.Opacity.Should().Be(1);
                    var buttons = actions.Children.OfType<Button>().ToArray();
                    buttons.Length.Should().Be(model.OffersDiagnostics(record) ? 2 : 1);
                    buttons.Should().OnlyContain(button => button.Bounds.Width == 28 && button.Bounds.Height == 28);
                    var logs = buttons.SingleOrDefault(button => string.Equals(button.Name, "RecordLogs", StringComparison.Ordinal));
                    if (logs is not null)
                    {
                        AutomationProperties.GetName(logs).Should().Be("View application logs");
                        ToolTip.GetTip(logs).Should().Be("View application logs");
                        logs.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single().Data.Should()
                            .BeSameAs(Kora.Controls.WorkbenchIcons.Logs);
                    }
                    var menu = buttons.Single(button => string.Equals(button.Name, "RecordMenu", StringComparison.Ordinal));
                    menu.Focus(NavigationMethod.Tab).Should().BeTrue();
                    window.UpdateLayout();
                    statement.Bounds.Should().Be(statementBounds, "keyboard focus never moves or resizes the statement");
                    actions.Opacity.Should().Be(1);
                    statement.TranslatePoint(new Point(statement.Bounds.Width, 0), row)!.Value.X.Should()
                        .BeLessThan(actions.TranslatePoint(default, row)!.Value.X, "actions have a reserved trailing column");
                    statement.TextTrimming.Should().Be(TextTrimming.None);
                    row.GetVisualDescendants().OfType<HyperlinkButton>().Should().BeEmpty("routine navigation is in the row menu");
                    statement.TranslatePoint(default, list)!.Value.X.Should().Be(restingPositions[0],
                        "selecting and focusing a row must not indent it");
                    statement.TextLayout.Width.Should().BeLessThanOrEqualTo(statement.Bounds.Width + 0.5);
                }
                var requested = list.ContainerFromItem(records[2])!.GetVisualDescendants().OfType<Border>()
                    .Single(control => string.Equals(control.Name, "RecordResultBorder", StringComparison.Ordinal));
                var succeeded = list.ContainerFromItem(records[3])!.GetVisualDescendants().OfType<Border>()
                    .Single(control => string.Equals(control.Name, "RecordResultBorder", StringComparison.Ordinal));
                ((ISolidColorBrush)requested.BorderBrush!).Color.Should().NotBe(((ISolidColorBrush)succeeded.BorderBrush!).Color);
                var target = list.ContainerFromItem(records[1])!;
                var targetActions = target.GetVisualDescendants().OfType<StackPanel>().Single(panel => string.Equals(panel.Name, "RecordActions", StringComparison.Ordinal));
                var targetStatement = target.GetVisualDescendants().OfType<TextBlock>().Single(text => string.Equals(text.Name, "RecordStatement", StringComparison.Ordinal));
                list.SelectedItem = null;
                window.FindControl<TextBox>("SearchText")!.Focus(NavigationMethod.Tab).Should().BeTrue();
                window.MouseMove(new Point(2, 2));
                window.UpdateLayout();
                var restingBounds = targetStatement.Bounds;
                targetActions.Opacity.Should().Be(0);
                targetActions.IsHitTestVisible.Should().BeFalse();
                window.MouseMove(targetStatement.TranslatePoint(new Point(12, 12), window)!.Value);
                using (window.CaptureRenderedFrame()) { }
                targetActions.Opacity.Should().Be(1);
                targetActions.IsHitTestVisible.Should().BeTrue();
                targetStatement.Bounds.Should().Be(restingBounds, "hover does not add a third navigation line or shift text");
                var wrapped = list.ContainerFromItem(records[0])!.GetVisualDescendants().OfType<TextBlock>()
                    .Single(text => string.Equals(text.Name, "RecordStatement", StringComparison.Ordinal));
                if (width < 500) { wrapped.TextLayout.Height.Should().BeGreaterThan(wrapped.FontSize * 2); }
            }
            finally { window.Close(); }
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task LogBandsFollowTheLevelAndAuditBandsStillFollowTheResult(bool dark) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var log = Record("The action was recorded.");
            var failed = log with { Outcome = HostOperationOutcome.Failed };
            var completed = log with { Outcome = HostOperationOutcome.Completed };
            var cases = new (EvidenceRecord Record, string Level, string? Result, string Brush)[]
            {
                (failed, "Information", "Failed", "KoraAccentBrush"),
                (completed with { Level = "Critical" }, "Critical", "Completed", "KoraErrorBrush"),
                (completed with { Level = "Error" }, "Error", "Completed", "KoraErrorBrush"),
                (completed with { Level = "Warning" }, "Warning", "Completed", "KoraWarningBrush"),
                (failed with { Level = "Debug" }, "Debug", "Failed", "KoraMutedForegroundBrush"),
                (log with { Level = "Trace" }, "Trace", null, "KoraMutedForegroundBrush"),
                (failed with { Level = null }, "Level not recorded", "Failed", "KoraMutedForegroundBrush"),
                (log with { Level = null }, "Level not recorded", null, "KoraMutedForegroundBrush"),
            };
            var rows = cases.Select(test => test.Record with { Reference = new(EvidenceSource.Log, new(Guid.NewGuid())) }).ToArray();
            var audit = completed with
            {
                Reference = new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())),
                Level = "Warning",
                Audit = Audit(SecurityAuditOutcome.Denied),
            };
            var reader = new Reader([.. rows, audit]);
            var model = Model(reader);
            model.Severity = null;
            var theme = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            var window = new EvidenceWindow(model) { Width = 390, Height = 1100, RequestedThemeVariant = theme };
            window.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Kora/"))
            { Source = new Uri("avares://Kora/Assets/ThemeResources.axaml") });
            window.Show();
            try
            {
                await model.SearchAsync();
                window.UpdateLayout();
                for (var i = 0; i < rows.Length; i++)
                {
                    var (record, level, result, brush) = cases[i];
                    ActivityDisplay.Result(record).Should().Be(result ?? level, "the existing result text is kept unless it repeats the level");
                    AssertRow(rows[i], result is null ? [level] : [level, result], brush);
                }
                reader.Calls.Should().Be(1);

                model.ResetSearch(EvidenceSource.AuthorityAudit);
                await model.SearchAsync();
                window.UpdateLayout();
                AssertRow(audit, ["Denied"], "KoraErrorBrush");
                reader.Calls.Should().Be(2);
            }
            finally { window.Close(); }

            void AssertRow(EvidenceRecord record, string[] labels, string brush)
            {
                var row = window.FindControl<ListBox>("Records")!.ContainerFromItem(record)!;
                var band = row.GetVisualDescendants().OfType<Border>()
                    .Single(control => string.Equals(control.Name, "RecordResultBorder", StringComparison.Ordinal));
                band.BorderThickness.Left.Should().Be(3);
                window.TryFindResource(brush, theme, out var expected).Should().BeTrue();
                band.BorderBrush.Should().BeSameAs(expected);
                var visible = row.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).ToArray();
                visible.Single(text => string.Equals(text.Name, "RecordResult", StringComparison.Ordinal)).Text.Should()
                    .Be(ActivityDisplay.Result(record), "the recorded result display is unchanged");
                visible.Where(text => text.Name is "RecordLevel" or "RecordResult")
                    .Select(text => text.Text).Should().Equal(labels);
                var statement = visible.Single(text => string.Equals(text.Name, "RecordStatement", StringComparison.Ordinal)).Text!.TrimEnd('.');
                var time = visible.Single(text => string.Equals(text.Name, "RecordTime", StringComparison.Ordinal)).Text!;
                ControlAutomationPeer.CreatePeerForElement(row)!.GetName().Should()
                    .Be(string.Join(". ", [statement, .. labels, time]) + ".");
            }
        });

    private static SecurityAuditEvent Audit(SecurityAuditOutcome outcome) =>
        new(Guid.NewGuid(), SecurityAuditCategory.ConfigurationWrite, "session.provider-profile", outcome,
            SecurityAuditInitiator.System, Guid.NewGuid().ToString("D"));

    private static EvidenceRecord Record(string text) => new(new(EvidenceSource.Log, new(Guid.NewGuid())),
        DateTimeOffset.UtcNow, null, EvidenceSegmentStatus.Present, HostRequest.Create(RequestOrigin.LocalUi),
        null, null, null, "Information", "Test", 1, text,
        new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), null, null, []);

    private static EvidenceViewModel Model(Reader reader) => new(WindowsDailyEvidenceReaderTests.Service(reader),
        () => true, NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);

    private static void Open(EvidenceWindow window, Control row, string gesture)
    {
        window.UpdateLayout();
        using (window.CaptureRenderedFrame()) { }
        if (gesture.StartsWith("ellipsis-", StringComparison.Ordinal))
        {
            row.Focus(NavigationMethod.Tab).Should().BeTrue();
            var button = row.GetVisualDescendants().OfType<Button>().Single(item => string.Equals(item.Name, "RecordMenu", StringComparison.Ordinal));
            if (string.Equals(gesture, "ellipsis-keyboard", StringComparison.Ordinal))
            {
                button.Focus(NavigationMethod.Tab).Should().BeTrue();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            }
            else
            {
                var point = button.TranslatePoint(new Point(14, 14), window)!.Value;
                window.MouseMove(point);
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
            }
        }
        else if (string.Equals(gesture, "pointer", StringComparison.Ordinal))
        {
            var statement = row.GetVisualDescendants().OfType<TextBlock>().Single(text =>
                string.Equals(text.Name, "RecordStatement", StringComparison.Ordinal));
            var point = statement.TranslatePoint(new Point(4, 4), window)!.Value;
            window.MouseMove(point);
            window.MouseDown(point, MouseButton.Right);
            window.MouseUp(point, MouseButton.Right);
        }
        else
        {
            row.Focus(NavigationMethod.Tab).Should().BeTrue();
            if (string.Equals(gesture, "apps", StringComparison.Ordinal))
            {
                window.KeyPress(Key.Apps, RawInputModifiers.None, PhysicalKey.ContextMenu, null);
                window.KeyRelease(Key.Apps, RawInputModifiers.None, PhysicalKey.ContextMenu, null);
            }
            else
            {
                window.KeyPress(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
                window.KeyRelease(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
            }
        }
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private sealed class Reader(IReadOnlyList<EvidenceRecord> records) : IEvidenceReader
    {
        internal int Calls { get; private set; }
        internal EvidenceQuery? LastQuery { get; private set; }
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls++;
            LastQuery = query;
            var candidates = records.Select((record, index) => new EvidenceCandidate(
                new(index + 1, record.Reference.Source, record.Reference.Id.Value.ToString("D"), -1), record)).ToArray();
            return ValueTask.FromResult(new EvidenceReadBatch(new(0, 0, 0, 0), candidates,
                candidates.LastOrDefault()?.Position, false, false));
        }
    }
}
