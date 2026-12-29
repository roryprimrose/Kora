using System.Diagnostics;

using Avalonia.Controls;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class EvidenceRequestNavigationUiTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public Task Application_logs_keep_the_clicked_audit_separate_from_the_step_and_back_page(bool mismatch, bool viaOperation) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = Storage.WindowsDailyEvidenceReaderTests.Listen();
            var host = HostRequest.Create(RequestOrigin.LocalUi);
            var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                ActivityTraceFlags.Recorded, "Kora.Application", "1", "policy.evaluate", ActivityKind.Internal);
            var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval,
                "conversation.credential-rejected", SecurityAuditOutcome.Denied, SecurityAuditInitiator.TypedCommand,
                host.TaskId.Value.ToString("D"), reasonCode: "credential-like-content");
            var origin = new EvidenceRecord(new(EvidenceSource.AuthorityAudit, new(audit.CorrelationId)), DateTimeOffset.UtcNow,
                null, EvidenceSegmentStatus.Present, host, null, audit.CorrelationId, null, null, audit.Category.ToString(),
                null, audit.ActionId, new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), audit, null, [],
                AuditSequence: 2, AuthorityProvenance: new(HostInteractionSchema.Version,
                    "security_audit_events", 2, new string('c', 64), trace.TraceId, trace.SpanId, new(1), new(1),
                    null, null, null, null, null, []));
            var previous = new SecurityAuditEvent(Guid.NewGuid(), audit.Category, "session.rename",
                SecurityAuditOutcome.Succeeded, audit.Initiator, audit.TargetId);
            var other = origin with
            {
                Reference = new(EvidenceSource.AuthorityAudit, new(previous.CorrelationId)), Audit = previous,
                CorrelationId = previous.CorrelationId, Text = previous.ActionId, AuditSequence = 1,
                AuthorityProvenance = origin.AuthorityProvenance! with { Sequence = 1, SpanId = new string('d', 16) },
            };
            var step = new EvidenceRecord(new(EvidenceSource.Span, new(Guid.NewGuid())), origin.CommittedUtc, null,
                EvidenceSegmentStatus.Present, host, trace, mismatch ? previous.CorrelationId : audit.CorrelationId,
                null, null, trace.Source, null, trace.Name, origin.Properties, null, HostOperationOutcome.Completed, []);
            var reader = new Reader(origin, step) { First = [other, origin] };
            var revision = 1L;
            var model = new EvidenceViewModel(Storage.WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.AuthorityAudit, accessRevision: () => revision);
            var window = new EvidenceWindow(model) { Width = 575, Height = 680 };
            window.Show();
            try
            {
                await model.SearchAsync();
                var list = window.FindControl<ListBox>("Records")!;
                list.SelectedItem = other;
                if (viaOperation) { await model.ReadTraceAsync(); }
                RowLink(window, origin, "Application logs").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.View.RecordActionOperation;
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                reader.Queries[0].Source.Should().Be(EvidenceSource.AuthorityAudit);
                reader.Queries[^1].Should().BeEquivalentTo(new { Source = EvidenceSource.All, host.SessionId, trace.TraceId, trace.SpanId });
                model.Records.Should().ContainSingle().Which.Should().BeSameAs(step);
                window.FindControl<TextBlock>("VisibleRecords")!.Text.Should().Be("Showing 1 of 1 loaded records.");
                var context = window.FindControl<Controls.NamedTextBlock>("LinkedContext")!;
                context.IsEffectivelyVisible.Should().BeTrue();
                context.Text.Should().StartWith("Selected audit: ").And.Contain("blocked").And.Contain("sign-in details")
                    .And.NotContain("credential-like-content").And.NotContain("renamed").And.NotContain(audit.ActionId);
                ControlAutomationPeer.CreatePeerForElement(context)!.GetName().Should().Contain(context.Text!);
                var row = list.ContainerFromItem(step)!.GetVisualDescendants().OfType<TextBlock>()
                    .Single(text => string.Equals(text.Name, "RecordStatement", StringComparison.Ordinal));
                row.Text.Should().NotContain("Policy").And.NotContain("policy.evaluate").And.NotContain("sign-in details");
                if (mismatch)
                {
                    row.Text.Should().NotContain("denial");
                    model.ActivityStatus.Should().Be("No additional details for the selected audit.");
                }
                else { row.Text.Should().Be("Kora recorded the denial."); }
                list.SelectedItem = step;
                model.SelectionDetails.Should().Be(row.Text);
                model.CanReadRequest.Should().BeFalse();
                ActivityDisplay.CopyDetails(step, model.RecordStatement(step)).Should().Contain(step.Reference.Id.Value.ToString("D"))
                    .And.NotContain(audit.CorrelationId.ToString("D")).And.NotContain("Selected audit").And.NotContain("sign-in details");
                if (mismatch)
                {
                    revision++;
                    model.EnsurePresentationAdmission().Should().BeFalse();
                    model.Records.Should().BeEmpty();
                    model.CanBackToResults.Should().BeFalse();
                }
                else
                {
                    window.FindControl<Button>("Back")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    list.SelectedItem.Should().BeSameAs(viaOperation ? other : origin);
                }
                model.Relationship.Should().BeEmpty();
                model.RecordStatement(step).Should().NotContain("denial");
                reader.Queries.Should().HaveCount(viaOperation ? 3 : 2);
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task Diagnostic_audit_and_recording_step_remain_two_distinct_results() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = Storage.WindowsDailyEvidenceReaderTests.Listen();
            var host = HostRequest.Create(RequestOrigin.LocalUi);
            var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                ActivityTraceFlags.Recorded, "Kora.Application", "1", "policy.evaluate", ActivityKind.Internal);
            var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ConfigurationWrite,
                "configuration.speech-input-profile", SecurityAuditOutcome.Failed, SecurityAuditInitiator.LocalUser,
                "preferences.device-local", reasonCode: "profile-review-unconfirmed");
            var origin = new EvidenceRecord(new(EvidenceSource.Audit, new(Guid.NewGuid())), DateTimeOffset.UtcNow, null,
                EvidenceSegmentStatus.Present, host, trace, audit.CorrelationId, null, "Warning",
                "Kora.Application.Auditing.LoggerSecurityAuditLog", 151, null,
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), audit, null, []);
            var step = origin with
            {
                Reference = new(EvidenceSource.Span, new(Guid.NewGuid())), Audit = null, Level = null,
                Category = trace.Source, EventId = null, Text = trace.Name, Outcome = HostOperationOutcome.Completed,
            };
            var reader = new Reader(origin, step) { Related = [step, origin] };
            var model = new EvidenceViewModel(Storage.WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Audit);
            var window = new EvidenceWindow(model);
            window.Show();
            try
            {
                await model.SearchAsync();
                RowLink(window, origin, "Application logs").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.View.RecordActionOperation;
                window.UpdateLayout();
                window.FindControl<TextBlock>("VisibleRecords")!.Text.Should().Be("Showing 2 of 2 loaded records.");
                model.Records.Should().Equal(step, origin);
                model.IsStartingRecord(origin).Should().BeTrue();
                model.Relationship.Should().Contain("speech input change failed").And.NotContain("Selected audit:");
                var list = window.FindControl<ListBox>("Records")!;
                list.SelectedItem = step;
                model.SelectionDetails.Should().Contain("failed speech input change").And.Contain("logging step");
                list.SelectedItem = origin;
                model.SelectionDetails.Should().Contain("couldn't confirm the review");
                reader.Queries.Should().HaveCount(2);
            }
            finally { window.Close(); }
        });

    [Theory]
    [InlineData(false, 1280)]
    [InlineData(true, 1280)]
    [InlineData(false, 490)]
    [InlineData(true, 490)]
    [InlineData(false, 310)]
    [InlineData(true, 310)]
    public async Task Activity_filters_align_wrap_and_keep_refresh_reset_and_clear_distinct(bool dark, int width)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = Storage.WindowsDailyEvidenceReaderTests.Listen();
            var host = HostRequest.Create(RequestOrigin.LocalUi);
            var log = new EvidenceRecord(new(EvidenceSource.Log, new(Guid.NewGuid())), DateTimeOffset.UtcNow, null,
                EvidenceSegmentStatus.Present, host, null, null, null, "Information", "Test", 1, "Test record",
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), null, null, []);
            var reader = new Reader(log, log);
            var canInspect = true;
            var model = new EvidenceViewModel(Storage.WindowsDailyEvidenceReaderTests.Service(reader), () => canInspect,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
            var window = new EvidenceWindow(model) { Width = width, Height = 900,
                RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
            window.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Kora/"))
            { Source = new Uri("avares://Kora/Assets/ThemeResources.axaml") });
            window.Show();
            try
            {
                await model.SearchAsync();
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                var root = window.FindControl<Grid>("EvidenceLayoutRoot")!;
                var search = window.FindControl<TextBox>("SearchText")!;
                var clear = window.FindControl<Button>("ResetFilters")!;
                var refresh = window.FindControl<Button>("Search")!;
                var reset = window.FindControl<Button>("RestoreFilters")!;
                clear.IsVisible.Should().BeFalse();
                var fields = new Control[]
                {
                    search, window.FindControl<Avalonia.Controls.Primitives.ToggleButton>("ScopeChoice")!,
                    window.FindControl<ComboBox>("TimePeriod")!, window.FindControl<ComboBox>("Level")!,
                };
                foreach (var field in fields)
                {
                    field.Bounds.Height.Should().Be(24);
                    var point = field.TranslatePoint(default, root)!.Value;
                    point.X.Should().BeGreaterThanOrEqualTo(0);
                    (point.X + field.Bounds.Width).Should().BeLessThanOrEqualTo(root.Bounds.Width + 1);
                }
                fields[1].Bounds.Width.Should().Be(180);
                var scope = fields[1].TranslatePoint(default, root)!.Value;
                var when = fields[2].TranslatePoint(default, root)!.Value;
                var minimum = fields[3].TranslatePoint(default, root)!.Value;
                var message = search.TranslatePoint(default, root)!.Value;
                if (width == 1280)
                {
                    when.Y.Should().Be(scope.Y);
                    minimum.Y.Should().Be(scope.Y);
                    message.Y.Should().Be(scope.Y);
                    window.FindControl<Button>("Search")!.TranslatePoint(new Point(0, 32), root)!.Value.Y.Should().Be(scope.Y + 24);
                    window.FindControl<Button>("RestoreFilters")!.TranslatePoint(new Point(0, 32), root)!.Value.Y.Should().Be(scope.Y + 24);
                }
                else { message.Y.Should().BeGreaterThan(scope.Y); }
                var searchRow = window.FindControl<Grid>("SearchRow")!;
                foreach (var (button, label) in new[] { (refresh, "Refresh saved activity"), (reset, "Reset filters") })
                {
                    ControlAutomationPeer.CreatePeerForElement(button)!.GetName().Should().Be(label);
                    ToolTip.GetTip(button).Should().Be(label);
                    button.Bounds.Width.Should().BeGreaterThanOrEqualTo(32);
                    button.Bounds.Height.Should().BeGreaterThanOrEqualTo(32);
                    var origin = button.TranslatePoint(default, searchRow)!.Value;
                    origin.X.Should().BeGreaterThanOrEqualTo(0);
                    origin.Y.Should().BeGreaterThanOrEqualTo(0);
                    (origin.X + button.Bounds.Width).Should().BeLessThanOrEqualTo(searchRow.Bounds.Width);
                    (origin.Y + button.Bounds.Height).Should().BeLessThanOrEqualTo(searchRow.Bounds.Height);
                    button.Content.Should().BeOfType<Avalonia.Controls.Shapes.Path>().Which.Bounds.Size.Should().Be(new Size(16, 16));
                }
                var refreshEnd = refresh.TranslatePoint(new Point(refresh.Bounds.Width, 0), searchRow)!.Value;
                var resetStart = reset.TranslatePoint(default, searchRow)!.Value;
                (resetStart.X - refreshEnd.X).Should().BeGreaterThanOrEqualTo(8);
                (TopLevel.GetTopLevel(window.FindControl<TextBox>("ScopeSearch")!)?.IsVisible).Should().NotBeTrue();
                AutomationProperties.GetName(search).Should().Be("Search logs");
                model.Period = "Last 24 hours";
                model.Severity = EvidenceSeverity.Warning;
                model.SafeText = "Exact filter";
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                clear.IsEffectivelyVisible.Should().BeTrue();
                clear.Bounds.Size.Should().Be(new Size(24, 24));
                var glyph = clear.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();
                glyph.Bounds.Size.Should().Be(new Size(12, 12));
                ControlAutomationPeer.CreatePeerForElement(clear)!.GetName().Should().Be("Clear search text");
                ToolTip.GetTip(clear).Should().Be("Clear search text");
                var before = reader.Queries.Count;
                refresh.Focus(NavigationMethod.Tab).Should().BeTrue();
                PressEnter();
                reader.Queries.Should().HaveCount(++before);
                reader.Queries[^1].Text.Should().Be("Exact filter");
                reader.Queries[^1].Severity.Should().Be(EvidenceSeverity.Warning);
                model.Period.Should().Be("Last 24 hours");
                clear.Focus(NavigationMethod.Tab).Should().BeTrue();
                PressEnter();
                model.SafeText.Should().BeEmpty();
                reader.Queries.Should().HaveCount(before, "clearing an input is not a new read");
                model.Period.Should().Be("Last 24 hours");
                model.Severity.Should().Be(EvidenceSeverity.Warning);
                search.IsFocused.Should().BeTrue();
                clear.IsVisible.Should().BeFalse();
                refresh.Focus(NavigationMethod.Tab).Should().BeTrue();
                window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                reset.IsFocused.Should().BeTrue();
                PressEnter();
                model.Period.Should().Be("Last hour");
                model.Severity.Should().Be(EvidenceSeverity.Information);
                reader.Queries.Should().HaveCount(before, "reset does not immediately start a read");
                search.IsFocused.Should().BeTrue();

                model.ResetSearch(EvidenceSource.AuthorityAudit);
                window.UpdateLayout();
                AutomationProperties.GetName(search).Should().Be("Search audit");
                window.FindControl<ComboBox>("AuditResult")!.Bounds.Height.Should().Be(24);
                model.Period = "Last hour";
                model.AuditOutcome = SecurityAuditOutcome.Denied;
                reset.Focus(NavigationMethod.Tab).Should().BeTrue();
                PressEnter();
                model.Source.Should().Be(EvidenceSource.AuthorityAudit);
                model.Period.Should().Be("Last 24 hours");
                model.AuditOutcome.Should().BeNull();

                canInspect = false;
                model.RefreshPresentationAdmission();
                refresh.IsEffectivelyEnabled.Should().BeFalse();
                reset.IsEffectivelyEnabled.Should().BeFalse();
                refresh.Focus(NavigationMethod.Tab).Should().BeFalse();
                reset.Focus(NavigationMethod.Tab).Should().BeFalse();
                reader.Queries.Should().HaveCount(before);

                void PressEnter()
                {
                    window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                    window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                }
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pending_link_exposes_back_and_cancel_and_restores_native_selection_and_focus_immediately(bool cancel)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = Storage.WindowsDailyEvidenceReaderTests.Listen();
            var host = HostRequest.Create(RequestOrigin.LocalUi);
            var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                ActivityTraceFlags.Recorded, "Kora.Application", "1", "session.request", ActivityKind.Internal);
            var log = new EvidenceRecord(new(EvidenceSource.Log, new(Guid.NewGuid())), DateTimeOffset.UtcNow, null,
                EvidenceSegmentStatus.Present, host, trace, null, null, "Error", "Connection", 1, "Connection refused",
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), null, null, []);
            var reader = new Reader(log, log) { Held = new(TaskCreationOptions.RunContinuationsAsynchronously) };
            var model = new EvidenceViewModel(Storage.WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
            var window = new EvidenceWindow(model) { Width = 490 };
            window.Show();
            try
            {
                await model.SearchAsync();
                var page = model.Records;
                var list = window.FindControl<ListBox>("Records")!;
                window.UpdateLayout();
                RowLink(window, log, "Application logs").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var pending = window.View.RecordActionOperation;
                var joined = model.ReadCompletion;
                window.UpdateLayout();
                var back = window.FindControl<Button>("Back")!;
                var stop = window.FindControl<Button>("CancelSearch")!;
                back.IsEnabled.Should().BeTrue();
                stop.IsEffectivelyVisible.Should().BeTrue();
                stop.IsEnabled.Should().BeTrue();
                var status = window.FindControl<TextBlock>("SearchStatus")!;
                status.IsEffectivelyVisible.Should().BeTrue();
                status.Text.Should().Contain("Checking saved activity").And.Contain("cancel");
                ControlAutomationPeer.CreatePeerForElement(status)!.GetName().Should().Be(status.Text);
                ControlAutomationPeer.CreatePeerForElement(status)!.IsOffscreen().Should().BeFalse();
                model.HasPage.Should().BeFalse();
                model.Records.Should().BeEmpty();
                var action = cancel ? stop : back;
                action.Focus().Should().BeTrue();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                reader.HeldToken.IsCancellationRequested.Should().BeTrue();
                pending.IsCompleted.Should().BeFalse();
                joined.IsCompleted.Should().BeFalse();
                model.Records.Should().BeSameAs(page);
                list.SelectedItem.Should().BeSameAs(log);
                list.IsKeyboardFocusWithin.Should().BeTrue();
                reader.Queries.Should().HaveCount(2);
                stop.IsVisible.Should().BeFalse();
                status.Text.Should().Be(model.ActivityStatus);
                reader.Held.SetResult(new(new(0, 0, 0, 0), [], null, false, false));
                await pending;
                joined.IsCompletedSuccessfully.Should().BeTrue();
                model.Records.Should().BeSameAs(page);
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(false, 310)]
    [InlineData(true, 310)]
    [InlineData(false, 768)]
    [InlineData(true, 768)]
    [InlineData(false, 1280)]
    [InlineData(true, 1280)]
    public async Task Related_audits_show_each_receipt_outcome_first_without_grouping_distinct_attempts(bool dark, int width)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = Storage.WindowsDailyEvidenceReaderTests.Listen();
            var host = HostRequest.Create(RequestOrigin.LocalUi);
            var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                ActivityTraceFlags.Recorded, "Kora.Application", "1", "session.request", ActivityKind.Internal);
            var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval,
                "session.provider-profile", SecurityAuditOutcome.Requested, SecurityAuditInitiator.TypedCommand,
                host.TaskId.Value.ToString("D"));
            var origin = new EvidenceRecord(new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())), DateTimeOffset.UtcNow, null,
                EvidenceSegmentStatus.Present, host, trace, audit.CorrelationId, null, null, null, null, null,
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), audit, null, [], AuditSequence: 1);
            var otherAudit = new SecurityAuditEvent(Guid.NewGuid(), audit.Category, audit.ActionId, SecurityAuditOutcome.Requested,
                audit.Initiator, audit.TargetId, reasonCode: "provider.unavailable");
            var completedAudit = new SecurityAuditEvent(Guid.NewGuid(), audit.Category, audit.ActionId, SecurityAuditOutcome.Succeeded,
                audit.Initiator, audit.TargetId);
            var otherRequest = origin with
            {
                Reference = new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())), AuditSequence = 2,
                Audit = otherAudit, CorrelationId = otherAudit.CorrelationId,
            };
            var completed = origin with
            {
                Reference = new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())), AuditSequence = 3,
                Audit = completedAudit, CorrelationId = completedAudit.CorrelationId,
            };
            var reader = new Reader(origin, origin) { First = [origin, otherRequest], Related = [origin, otherRequest, completed] };
            var model = new EvidenceViewModel(Storage.WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.AuthorityAudit);
            var window = new EvidenceWindow(model) { Width = width, Height = 900,
                RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
            window.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Kora/"))
            { Source = new Uri("avares://Kora/Assets/ThemeResources.axaml") });
            window.Show();
            try
            {
                await model.SearchAsync();
                var list = window.FindControl<ListBox>("Records")!;
                list.SelectedItem = origin;
                window.UpdateLayout();
                var originRow = (ListBoxItem)list.ContainerFromItem(origin)!;
                originRow.GetVisualDescendants().OfType<Button>().Single(button =>
                    string.Equals(button.Name, "RecordMenu", StringComparison.Ordinal))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                originRow.ContextMenu!.Items.OfType<MenuItem>().Single(item =>
                    string.Equals(item.Header as string, "View events for this operation", StringComparison.Ordinal))
                    .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await window.View.RecordActionOperation;
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                model.Records.Should().HaveCount(3);
                model.Records.Select(record => record.Audit!.CorrelationId).Should().OnlyHaveUniqueItems();
                model.DestinationTitle.Should().Be("Events for this operation");
                model.DestinationDescription.Should().Contain("without the previous search filters")
                    .And.Contain("not a parent-and-child view");
                model.Relationship.Should().Be("A typed command requested a change to a conversation's AI settings.").And.NotContain("Trace");
                model.SelectedRecord.Should().BeSameAs(origin);
                list.SelectedItem.Should().BeSameAs(origin);
                model.SelectedAudit!.Result.Should().Be("Requested");
                window.FindControl<Expander>("RawData").Should().BeNull();
                list.ContainerFromItem(origin)!.GetVisualDescendants().OfType<Expander>().Should().BeEmpty();
                list.ContainerFromItem(origin)!.GetVisualDescendants().OfType<TextBlock>().Single(text => string.Equals(text.Name, "RecordStatement", StringComparison.Ordinal)).Text.Should()
                    .Be("A typed command requested a change to a conversation's AI settings.");
                window.GetVisualDescendants().OfType<TextBlock>().Should().NotContain(text =>
                    text.IsEffectivelyVisible && text.Text != null && (text.Text.Contains("No reason", StringComparison.Ordinal)
                        || text.Text.Contains("Recorded action:", StringComparison.Ordinal)
                        || string.Equals(text.Text, "Selected event", StringComparison.Ordinal)));
                foreach (var record in model.Records)
                {
                    var container = list.ContainerFromItem(record)!;
                    var result = container.GetVisualDescendants().OfType<TextBlock>()
                        .Single(text => string.Equals(text.Name, "RecordStatement", StringComparison.Ordinal));
                    result.Text.Should().Be(ActivityDisplay.Statement(record));
                    result.IsEffectivelyVisible.Should().BeTrue();
                    result.Bounds.Width.Should().BeGreaterThan(0);
                    var point = result.TranslatePoint(default, container)!.Value;
                    point.X.Should().BeGreaterThanOrEqualTo(0);
                    (point.X + result.Bounds.Width).Should().BeLessThanOrEqualTo(container.Bounds.Width + 1);
                    result.TextLayout.Width.Should().BeLessThanOrEqualTo(result.Bounds.Width + 0.5);
                    result.TextLayout.Height.Should().BeLessThanOrEqualTo(result.Bounds.Height + 0.5);
                    var time = container.GetVisualDescendants().OfType<TextBlock>()
                        .Single(text => string.Equals(text.Name, "RecordTime", StringComparison.Ordinal));
                    time.Text.Should().Be(LocalTimeDisplay.Format(record.CommittedUtc));
                    time.IsEffectivelyVisible.Should().BeTrue();
                    var timePoint = time.TranslatePoint(default, container)!.Value;
                    (timePoint.X + time.Bounds.Width).Should().BeLessThanOrEqualTo(container.Bounds.Width + 1);
                    container.GetVisualDescendants().OfType<TextBlock>().Should().NotContain(text =>
                        string.Equals(text.Name, "RecordAction", StringComparison.Ordinal));
                    container.GetVisualDescendants().OfType<TextBlock>().Count(text => string.Equals(text.Text, "Starting record", StringComparison.Ordinal))
                        .Should().Be(record == origin ? 1 : 0);
                }
                list.SelectedItem = otherRequest;
                window.UpdateLayout();
                model.SelectedAudit!.Result.Should().Be("Requested");
                model.SelectedAudit.Sections.Single(section => string.Equals(section.Heading, "Reason", StringComparison.Ordinal)).Text
                    .Should().Contain("AI service was unavailable");
                model.IsStartingRecord(otherRequest).Should().BeFalse();
                model.IsStartingRecord(origin).Should().BeTrue();
                model.SelectedRecord.Should().BeSameAs(otherRequest);
                window.FindControl<Button>("Back")!.Focus().Should().BeTrue();
                reader.Queries.Should().HaveCount(2);
                reader.Queries.Last().Source.Should().Be(EvidenceSource.AuthorityAudit);
                reader.Queries.Last().SessionId.Should().Be(host.SessionId);
                reader.Queries.Last().TraceId.Should().Be(trace.TraceId);
            }
            finally { window.Close(); }
        });
    }

    [WindowsFact]
    public async Task Linked_diagnostics_keep_the_origin_and_restore_the_exact_search_page_selection_and_focus_without_a_read()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = Storage.WindowsDailyEvidenceReaderTests.Listen();
            var host = HostRequest.Create(RequestOrigin.LocalUi);
            var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                ActivityTraceFlags.Recorded, "Kora.Application", "1", "session.request", ActivityKind.Internal);
            var now = DateTimeOffset.UnixEpoch.AddDays(20000);
            var log = new EvidenceRecord(new(EvidenceSource.Log, new(Guid.NewGuid())), now, null,
                EvidenceSegmentStatus.Present, host, trace, null, null, "Error", "Connection", 1, "Connection refused",
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), null, null, [], EventName: "Connect");
            var other = log with
            {
                Reference = new(EvidenceSource.Log, new(Guid.NewGuid())), Text = "Connection delayed",
                Host = HostRequest.Create(RequestOrigin.LocalUi), EventName = "Earlier",
            };
            var reader = new Reader(log, log with { Reference = new(EvidenceSource.Span, new(Guid.NewGuid())) })
            { Additional = other };
            long control = 1;
            var model = new EvidenceViewModel(Storage.WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log, accessRevision: () => control)
            { Severity = EvidenceSeverity.Error, SafeText = "Connection" };
            var window = new EvidenceWindow(model) { Width = 490 };
            window.Show();
            try
            {
                var list = window.FindControl<ListBox>("Records")!;
                var search = window.FindControl<StackPanel>("SearchArea")!;
                var back = window.FindControl<Button>("Back")!;
                await model.SearchAsync();
                await model.NextAsync();
                var page = model.Records;
                page.Should().HaveCount(2);
                list.SelectedItem = other;
                window.UpdateLayout();
                model.SelectionDetails.Should().Contain("Connection delayed");
                var originalLink = RowLink(window, log, "Application logs");
                originalLink.GetVisualAncestors().OfType<StackPanel>().First().Opacity.Should().Be(0,
                    "secondary record actions are contextual");
                list.SelectedItem = log;
                window.UpdateLayout();
                originalLink.GetVisualAncestors().OfType<StackPanel>().First().Opacity.Should().Be(1,
                    "selection exposes keyboard-accessible actions");
                originalLink.Focus().Should().BeTrue();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                reader.Queries.Last().SessionId.Should().Be(host.SessionId);
                search.IsVisible.Should().BeFalse();
                model.DestinationTitle.Should().Be("Application logs");
                model.Relationship.Should().Be("Connection refused");
                back.IsFocused.Should().BeTrue();
                model.Records.Single().Reference.Source.Should().Be(EvidenceSource.Span);
                window.View.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Left, KeyModifiers = KeyModifiers.Alt });
                CheckReturn(3);
                originalLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                reader.Queries.Should().HaveCount(3, "a retired row must not follow the restored page");
                reader.FailRead = true;
                RowLink(window, log, "Application logs").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                model.HasPage.Should().BeFalse();
                model.ActivityStatus.Should().Contain("Back to results").And.NotContain("private");
                Click("Back");
                CheckReturn(4);
                reader.FailRead = false;
                RowLink(window, log, "Application logs").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                control++;
                Click("Back");
                model.Records.Should().BeEmpty();
                model.IsLinked.Should().BeFalse();
                model.Relationship.Should().BeEmpty();

                void CheckReturn(int reads)
                {
                    reader.Queries.Should().HaveCount(reads);
                    model.Records.Should().BeSameAs(page);
                    list.SelectedItem.Should().BeSameAs(log);
                    list.IsKeyboardFocusWithin.Should().BeTrue();
                    search.IsVisible.Should().BeTrue();
                    window.FindControl<TabControl>("HistoryTabs").Should().BeNull();
                    model.SelectionDetails.Should().Contain("Connection refused").And.NotContain("Connect:");
                    model.SafeText.Should().Be("Connection");
                    model.Severity.Should().Be(EvidenceSeverity.Error);
                    model.Source.Should().Be(EvidenceSource.Log);
                    model.CanNext.Should().BeTrue();
                }
            }
            finally { window.Close(); }

            void Click(string name) => window.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
    }

    [WindowsFact]
    public async Task Native_selection_reads_request_outcome_and_opens_its_exact_causal_segment()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            };
            ActivitySource.AddActivityListener(listener);
            var host = HostRequest.Create(RequestOrigin.LocalUi);
            var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                ActivityTraceFlags.Recorded, "Kora.Application", "1.0.0", "session.request", ActivityKind.Internal);
            var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ApplicationExecution,
                "host.query.version", SecurityAuditOutcome.Failed, SecurityAuditInitiator.LocalUser,
                "application.current", reasonCode: "provider.unavailable");
            var reference = new EvidenceReference(EvidenceSource.Span, new(Guid.NewGuid()));
            var segment = new EvidenceSegment(trace.TraceId, trace.SpanId, EvidenceSegmentStatus.Present, reference);
            var auditRecord = new EvidenceRecord(new(EvidenceSource.Audit, new(Guid.NewGuid())), null, null,
                EvidenceSegmentStatus.Present, host, trace, audit.CorrelationId, null, null, null, null, null,
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), audit, null, [segment]);
            var span = auditRecord with { Reference = reference, Audit = null };
            var reader = new Reader(auditRecord, span);
            var model = new EvidenceViewModel(new(reader, new Access(), TimeProvider.System,
                NullLogger<DurableEvidenceQuery>.Instance), () => true, NullLogger<EvidenceViewModel>.Instance)
            { Source = EvidenceSource.Audit };
            var window = new EvidenceWindow(model);
            window.Show();
            try
            {
                await model.SearchAsync();
                window.FindControl<ListBox>("Records")!.SelectedItem = model.Records.Single();
                model.RequestSummary.Should().Contain("failed").And.NotContain("provider.unavailable");
                window.UpdateLayout();
                var row = window.FindControl<ListBox>("Records")!.ContainerFromItem(auditRecord)!;
                row.Focus();
                window.KeyPress(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
                var request = row.ContextMenu!.Items.OfType<MenuItem>().Single(item =>
                    string.Equals(item.Header as string, "Matching request records", StringComparison.Ordinal));
                request.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await window.View.RecordActionOperation;
                model.Records.Should().ContainSingle();
                model.DestinationDescription.Should().Contain("not the full history");
                model.RequestSummary.Should().NotContain("Saved final outcomes");
                window.FindControl<ListBox>("Records")!.SelectedItem = model.Records.Single();
                RowLink(window, auditRecord, "Application logs").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                model.Records.Should().ContainSingle().Which.Should().Be(span);
                window.FindControl<ListBox>("Records")!.SelectedItem = model.Records.Single();
                model.CanReadRequest.Should().BeFalse();
                model.RequestSummary.Should().Contain("diagnostic correlation only, not an authoritative audit outcome");
                window.FindControl<ListBox>("Records")!.ContainerFromItem(span)!.GetVisualDescendants()
                    .OfType<HyperlinkButton>().Should().NotContain(link =>
                        (link.Content as string)!.StartsWith("Linked record", StringComparison.Ordinal));
                await model.NavigateAsync(segment);
                model.Records.Should().ContainSingle().Which.Should().Be(span);
                reader.Queries.Should().HaveCount(4);
                reader.Queries[1].RequestId.Should().Be(host.RequestId);
                reader.Queries[2].SessionId.Should().Be(host.SessionId);
                reader.Queries[3].Record.Should().Be(reference);
                reader.Queries[3].SessionId.Should().Be(host.SessionId);
            }
            finally { window.Close(); }
            model.Records.Should().BeEmpty();
            model.CanReadRequest.Should().BeFalse();

        });
    }

    private static Button RowLink(EvidenceWindow window, EvidenceRecord record, string label)
    {
        window.UpdateLayout();
        var row = window.FindControl<ListBox>("Records")!.ContainerFromItem(record)!;
        var link = row.GetVisualDescendants().OfType<Button>().Single(item =>
            string.Equals(AutomationProperties.GetName(item), "View " + label.ToLowerInvariant(), StringComparison.Ordinal));
        link.DataContext.Should().BeSameAs(record);
        return link;
    }

    private sealed class Access : IEvidenceQueryAccess { public bool CanInspect => true; }
    private sealed class Reader(EvidenceRecord audit, EvidenceRecord span) : IEvidenceReader
    {
        internal EvidenceRecord? Additional { get; init; }
        internal bool FailRead { get; set; }
        internal TaskCompletionSource<EvidenceReadBatch>? Held { get; init; }
        internal CancellationToken HeldToken { get; private set; }
        internal IReadOnlyList<EvidenceRecord>? Related { get; init; }
        internal IReadOnlyList<EvidenceRecord>? First { get; init; }
        internal List<EvidenceQuery> Queries { get; } = [];
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            if (FailRead) { throw new IOException("private"); }
            if (query.Source == EvidenceSource.All && Held is not null)
            { HeldToken = cancellationToken; return new(Held.Task); }
            if (query.TraceId is not null && Related is not null)
            {
                return ValueTask.FromResult(new EvidenceReadBatch(new(0, 0, 0, 0),
                    Related.Select((record, index) => new EvidenceCandidate(
                        new(index + 1, record.Reference.Source, record.Reference.Id.Value.ToString("D"), -1), record)).ToArray(),
                    null, false, false));
            }
            if (query.Source == EvidenceSource.AuthorityAudit && First is not null)
            {
                return ValueTask.FromResult(new EvidenceReadBatch(new(0, 0, 0, 0),
                    First.Select((record, index) => new EvidenceCandidate(
                        new(index + 1, record.Reference.Source, record.Reference.Id.Value.ToString("D"), -1), record)).ToArray(),
                    null, false, false));
            }
            if (Additional is { } extra && query.Source == EvidenceSource.Log)
            {
                var rows = checkpoint is null ? new[] { extra } : [extra, audit];
                return ValueTask.FromResult(new EvidenceReadBatch(new(5, 0, 0, 0),
                    rows.Select((record, index) => new EvidenceCandidate(
                        new(index + 1, EvidenceSource.Log, record.Reference.Id.Value.ToString("D"), -1), record)).ToArray(),
                    null, true, false));
            }
            var record = query.Source == EvidenceSource.All ? span : audit;
            return ValueTask.FromResult(new EvidenceReadBatch(new(0, 0, 0, 0),
                [new(new(0, record.Reference.Source, record.Reference.Id.Value.ToString("D"), -1), record)],
                null, false, false));
        }
    }
}
