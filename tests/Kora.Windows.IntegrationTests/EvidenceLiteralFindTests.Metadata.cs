using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;

using AwesomeAssertions;

using Kora.Core.Diagnostics;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class EvidenceLiteralFindTests
{
    private static readonly string[] SearchChoices = ["ScopeChoice", "TimePeriod", "AuditResult", "Level"];

    [Theory]
    [InlineData("edit", "success")]
    [InlineData("edit", "failure")]
    [InlineData("edit", "cancel")]
    [InlineData("clear", "success")]
    [InlineData("clear", "failure")]
    [InlineData("clear", "cancel")]
    [InlineData("escape", "success")]
    [InlineData("escape", "failure")]
    [InlineData("escape", "cancel")]
    [InlineData("privacy", "success")]
    [InlineData("privacy", "failure")]
    [InlineData("privacy", "cancel")]
    public async Task NativeParentChoiceRetirementSuppressesLateRowsSelectionDetailAndCursor(string retirement, string completion)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var reader = new Reader();
            var access = new Access();
            var viewer = Viewer(reader, access);
            var window = new EvidenceWindow(viewer);
            window.Show();
            try
            {
                viewer.ParentKind = EvidenceViewModel.TraceParentKindChoices[1];
                await viewer.SearchAsync();
                reader.Queries.Single().TraceParentKind.Should().Be(TraceParentKind.ObservedRoot);
                viewer.Select(viewer.Records[0]);
                Match(viewer);
                var held = new TaskCompletionSource<EvidenceReadBatch>(TaskCreationOptions.RunContinuationsAsynchronously);
                reader.Read = () => new(held.Task);
                var pending = viewer.NextAsync();
                switch (retirement)
                {
                    case "edit": viewer.ParentKind = EvidenceViewModel.TraceParentKindChoices[2]; break;
                    case "clear": Click(window, "RestoreFilters"); break;
                    case "escape": PressKey(window, Key.Escape); break;
                    case "privacy": access.CanInspect = false; viewer.EnsureFindAdmission().Should().BeFalse(); break;
                    default: throw new ArgumentException("Unknown retirement.", nameof(retirement));
                }
                reader.Queries.Should().HaveCount(2);
                if (string.Equals(completion, "success", StringComparison.Ordinal)) { held.SetResult(reader.Batch()); }
                else if (string.Equals(completion, "cancel", StringComparison.Ordinal)) { held.SetException(new OperationCanceledException()); }
                else { held.SetException(new IOException("Retired source failure.")); }
                await pending;
                viewer.Records.Should().BeEmpty();
                viewer.Segments.Should().BeEmpty();
                viewer.ResultText.Should().BeEmpty();
                viewer.CanReadTrace.Should().BeFalse();
                viewer.CanNext.Should().BeFalse();
                Retired(viewer);
                if (string.Equals(retirement, "edit", StringComparison.Ordinal))
                {
                    viewer.ParentKind.Value.Should().Be(TraceParentKind.ObservedChild);
                }
                if (retirement is "clear") { viewer.ParentKind.Value.Should().Be(TraceParentKind.Any); }
                if (retirement is "escape")
                {
                    window.IsVisible.Should().BeFalse();
                    window.View.DataContext.Should().BeNull();
                    viewer.ParentKind.Value.Should().Be(TraceParentKind.Any);
                }
                reader.Queries.Should().HaveCount(2);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task OnlySimpleFiltersAndFindAreEditableWhileContextFiltersRemainInternalAndClearable()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var reader = new Reader();
            var viewer = Viewer(reader);
            var window = new EvidenceWindow(viewer);
            window.Show();
            try
            {
                viewer.ResetSearch(EvidenceSource.AuthorityAudit);
                window.UpdateLayout();
                window.View.GetLogicalDescendants().OfType<TextBox>().Select(field => field.Name)
                    .Should().BeEquivalentTo(["ScopeSearch", "SearchText", "LiteralQuery"]);
                window.View.GetLogicalDescendants().OfType<ComboBox>().Select(field => field.Name)
                    .Should().BeEquivalentTo(SearchChoices);
                window.FindControl<Button>("OpenTools").Should().BeNull();
                foreach (var name in SearchChoices)
                {
                    viewer.ResetSearch(name is "Level" ? EvidenceSource.Log : EvidenceSource.AuthorityAudit);
                    window.UpdateLayout();
                    var control = window.FindControl<ComboBox>(name)!;
                    control.IsEffectivelyVisible.Should().BeTrue();
                    control.IsEnabled.Should().BeTrue();
                    control.Focusable.Should().BeTrue();
                    control.Focus().Should().BeTrue();
                    control.Bounds.Width.Should().BeGreaterThan(0);
                    ControlAutomationPeer.CreatePeerForElement(control)!.GetName().Should().NotBeNullOrWhiteSpace();
                    var initial = control.SelectedIndex;
                    PressKey(control, Key.Down);
                    control.SelectedIndex.Should().Be(initial + 1);
                }
                reader.Queries.Should().BeEmpty();
                Click(window, "RestoreFilters");
                viewer.TraceSourceFilter = "Kora.Core";
                viewer.ActivityNameFilter = "request";
                viewer.TraceVersionAvailability = TraceSourceVersionAvailability.Exact;
                viewer.TraceSourceVersionFilter = "1";
                viewer.ActivityKind = EvidenceViewModel.ActivityKindChoices[1];
                viewer.TraceFlags = EvidenceViewModel.TraceFlagsChoices[1];
                viewer.ParentKind = EvidenceViewModel.TraceParentKindChoices[1];
                await viewer.SearchAsync();
                viewer.Select(viewer.Records[0]);
                Match(viewer);
                viewer.ParentSpanFilter = "0123456789abcdef";
                Retired(viewer);
                viewer.Records.Should().BeEmpty();
                viewer.CanNext.Should().BeFalse();
                viewer.Outcome = EvidenceViewModel.OutcomeChoices[1];
                viewer.ContentAvailability = EvidenceContentAvailability.Present;
                reader.Queries.Should().ContainSingle();
                viewer.EventNameFilter = "Event.Name";
                viewer.ExceptionTypeFilter = "System.IOException";
                viewer.FromAuditSequenceFilter = "1";
                viewer.UntilAuditSequenceFilter = "9223372036854775807";
                await viewer.SearchAsync();
                var query = reader.Queries[^1];
                query.ParentSpanId.Should().Be("0123456789abcdef");
                query.TraceParentKind.Should().Be(TraceParentKind.ObservedRoot);
                query.Outcome.Should().Be(HostOperationOutcome.Completed);
                query.ContentAvailability.Should().Be(EvidenceContentAvailability.Present);
                query.EventName.Should().Be("Event.Name");
                query.ExceptionType.Should().Be("System.IOException");
                query.FromAuditSequence.Should().Be(1);
                query.UntilAuditSequence.Should().Be(long.MaxValue);
                query.TraceSource.Should().Be("Kora.Core");
                query.TraceSourceVersion.Should().Be("1");
                query.TraceSourceVersionAvailability.Should().Be(TraceSourceVersionAvailability.Exact);
                query.ActivityName.Should().Be("request");
                query.ActivityKind.Should().Be(System.Diagnostics.ActivityKind.Internal);
                query.TraceFlags.Should().Be(System.Diagnostics.ActivityTraceFlags.None);
                Click(window, "RestoreFilters");
                reader.Queries.Should().HaveCount(2);
                await viewer.SearchAsync();
                reader.Queries[^1].ParentSpanId.Should().BeNull();
                reader.Queries[^1].TraceParentKind.Should().Be(TraceParentKind.Any);
                reader.Queries[^1].Outcome.Should().BeNull();
                reader.Queries[^1].ContentAvailability.Should().Be(EvidenceContentAvailability.Any);
                reader.Queries[^1].EventName.Should().BeNull();
                reader.Queries[^1].ExceptionType.Should().BeNull();
                reader.Queries[^1].FromAuditSequence.Should().BeNull();
                reader.Queries[^1].UntilAuditSequence.Should().BeNull();
                reader.Queries[^1].TraceSource.Should().BeNull();
                reader.Queries[^1].TraceSourceVersion.Should().BeNull();
                reader.Queries[^1].TraceSourceVersionAvailability.Should().Be(TraceSourceVersionAvailability.Any);
                reader.Queries[^1].ActivityName.Should().BeNull();
                reader.Queries[^1].ActivityKind.Should().BeNull();
                reader.Queries[^1].TraceFlags.Should().BeNull();
            }
            finally { window.Close(); }
        });
    }
}
