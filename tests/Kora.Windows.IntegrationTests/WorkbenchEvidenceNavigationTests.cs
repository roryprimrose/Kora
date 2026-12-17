using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Core.Diagnostics;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class WorkbenchEvidenceNavigationTests
{
    private static readonly string[] RailButtons =
        ["SessionsActivity", "SettingsActivity", "HelpActivity", "PermissionsActivity",
            "AuditActivity", "LogsActivity", "CustomizationsActivity"];

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task Rail_destinations_open_direct_panes_and_highlight_only_the_active_full_button(bool dark, bool highContrast) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true);
            await native.InitializeAsync();
            var reader = new Reader();
            var query = new DurableEvidenceQuery(reader, native.Access, TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance);
            using var responses = new ResponseWindowController(native.Main, NullLogger<ResponseWindowController>.Instance);
            using var evidence = new EvidenceWindowController(native.Main, query, native.Access,
                NullLogger<EvidenceViewModel>.Instance, native.Access);
            var owner = responses.PrepareWorkbenchOwner();
            owner.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            if (highContrast)
            {
                owner.Resources["KoraAccentBrush"] = new SolidColorBrush(Colors.Yellow);
                owner.Resources["KoraForegroundBrush"] = new SolidColorBrush(Colors.White);
                owner.Resources["KoraWindowBackgroundBrush"] = new SolidColorBrush(Colors.Black);
            }
            evidence.BindWorkbench(() => owner, view => owner.ShowHostedView(
                view.DataContext is EvidenceViewModel { IsLogs: true } ? WorkbenchActivity.Logs : WorkbenchActivity.Audit, view));
            owner.BindEvidenceNavigation(evidence.Open, evidence.OpenLogs);
            native.Main.CommandText = "unsent original text";
            try
            {
                Click("AuditActivity");
                await evidence.OpeningOperation;
                var audit = owner.PresentedHostedView.Should().BeOfType<EvidenceView>().Which;
                audit.FindControl<TabControl>("HistoryTabs").Should().BeNull();
                ((EvidenceViewModel)audit.DataContext!).DestinationTitle.Should().Be("Audit");
                reader.Queries.Should().ContainSingle();
                reader.Queries[0].Source.Should().Be(EvidenceSource.AuthorityAudit);
                AssertSelection("AuditActivity");
                Click("LogsActivity");
                await evidence.OpeningOperation;
                owner.PresentedHostedView.Should().BeSameAs(audit);
                ((EvidenceViewModel)audit.DataContext!).DestinationTitle.Should().Be("Logs");
                reader.Queries.Should().HaveCount(2);
                reader.Queries[1].Source.Should().Be(EvidenceSource.Log);
                reader.Queries[1].Severity.Should().Be(EvidenceSeverity.Information);
                AssertSelection("LogsActivity");
                foreach (var pair in new[]
                {
                    (WorkbenchActivity.Sessions, "SessionsActivity"),
                    (WorkbenchActivity.Settings, "SettingsActivity"),
                    (WorkbenchActivity.Help, "HelpActivity"),
                    (WorkbenchActivity.Permissions, "PermissionsActivity"),
                    (WorkbenchActivity.Customizations, "CustomizationsActivity"),
                })
                {
                    owner.ShowHostedView(pair.Item1, new Border());
                    AssertSelection(pair.Item2);
                }
                native.Main.CommandText.Should().Be("unsent original text");
            }
            finally { owner.Close(); }

            void Click(string name) => owner.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            void AssertSelection(string name)
            {
                Dispatcher.UIThread.RunJobs();
                owner.UpdateLayout();
                foreach (var railName in RailButtons)
                {
                    var button = owner.FindControl<Button>(railName)!;
                    button.ApplyTemplate();
                    var selected = string.Equals(button.Name, name, StringComparison.Ordinal);
                    button.Classes.Contains("active").Should().Be(selected);
                    var parts = button.GetVisualDescendants().OfType<Border>().ToArray();
                    parts.Select(border => border.Name).Should().Contain("PART_SelectionBackground", railName);
                    var background = parts.Single(border => string.Equals(border.Name, "PART_SelectionBackground", StringComparison.Ordinal));
                    var edge = parts.Single(border => string.Equals(border.Name, "PART_ActiveIndicator", StringComparison.Ordinal));
                    background.IsVisible.Should().Be(selected);
                    edge.IsVisible.Should().Be(selected);
                    if (selected)
                    {
                        background.Bounds.Width.Should().BeApproximately(button.Bounds.Width, 1);
                        background.Bounds.Height.Should().BeApproximately(button.Bounds.Height, 1);
                        background.Opacity.Should().Be(0.24);
                        background.Background.Should().NotBe(Brushes.Transparent);
                        if (highContrast) { background.Background.Should().BeOfType<SolidColorBrush>().Which.Color.Should().Be(Colors.Yellow); }
                    }
                }
            }
        });

    private sealed class Reader : IEvidenceReader
    {
        internal List<EvidenceQuery> Queries { get; } = [];
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            Kora.Core.Hosting.HostRequest requester, DateTimeOffset now, CancellationToken token)
        {
            Queries.Add(query);
            return ValueTask.FromResult(new EvidenceReadBatch(new(0, 0, 0, 0), [], null, false, false));
        }
    }
}
