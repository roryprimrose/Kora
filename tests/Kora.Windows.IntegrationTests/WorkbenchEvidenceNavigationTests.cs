using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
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
        ["SessionsActivity", "AutomationsActivity", "CustomizationsActivity", "PermissionsActivity", "AuditActivity",
            "SettingsActivity", "LogsActivity", "HelpActivity"];

    [Fact]
    public Task Rail_anchors_both_groups_and_keeps_every_destination_in_visual_tab_order_when_short() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true);
            await native.InitializeAsync();
            using var responses = new ResponseWindowController(native.Main, NullLogger<ResponseWindowController>.Instance);
            var owner = responses.PrepareWorkbenchOwner();
            owner.BindPermissionNavigation(() => owner.ShowHostedView(WorkbenchActivity.Permissions, new Border()));
            owner.BindAutomationNavigation(() => owner.ShowHostedView(WorkbenchActivity.Automations, new Border()));
            owner.BindCustomizationNavigation(() => owner.ShowHostedView(WorkbenchActivity.Customizations, new Border()));
            owner.BindEvidenceNavigation(() => owner.ShowHostedView(WorkbenchActivity.Audit, new Border()),
                () => owner.ShowHostedView(WorkbenchActivity.Logs, new Border()));
            owner.ShowHostedView(WorkbenchActivity.Attachments, new Border());
            var rail = owner.FindControl<Border>("WorkbenchActivities")!;
            var buttons = RailButtons.Select(name => owner.FindControl<Button>(name)!).ToArray();
            try
            {
                var gap = CheckGroups(600);
                CheckGroups(820).Should().BeGreaterThan(gap);
                Resize(300);
                rail.Bounds.Height.Should().BeLessThan(buttons.Sum(button => button.Bounds.Height));
                buttons[0].Focus(NavigationMethod.Tab).Should().BeTrue();
                foreach (var button in buttons)
                {
                    if (button != buttons[0]) { Press(Key.Tab, RawInputModifiers.None); }
                    AssertReachable(button);
                }
                foreach (var button in buttons.Reverse().Skip(1))
                {
                    Press(Key.Tab, RawInputModifiers.Shift);
                    AssertReachable(button);
                }
                Press(Key.Tab, RawInputModifiers.None);
                Press(Key.Space, RawInputModifiers.None);
                owner.ActiveActivity.Should().Be(WorkbenchActivity.Automations);
                buttons[1].Classes.Should().Contain("active");
            }
            finally { owner.Close(); }

            double Top(Button button) => button.TranslatePoint(default, rail)!.Value.Y;
            double Bottom(Button button) => Top(button) + button.Bounds.Height;

            void Resize(double height)
            {
                owner.Height = height;
                Dispatcher.UIThread.RunJobs();
                owner.UpdateLayout();
                using var frame = owner.CaptureRenderedFrame();
                frame.Should().NotBeNull();
            }

            double CheckGroups(double height)
            {
                Resize(height);
                buttons.OrderBy(Top).Select(button => button.Name).Should().Equal(RailButtons);
                Top(buttons[0]).Should().BeApproximately(4, 1);
                Bottom(buttons[^1]).Should().BeApproximately(rail.Bounds.Height - 4, 1);
                for (var index = 1; index < buttons.Length; index++)
                {
                    if (index != 5) { Top(buttons[index]).Should().BeApproximately(Bottom(buttons[index - 1]), 1); }
                }
                var space = Top(buttons[5]) - Bottom(buttons[4]);
                space.Should().BePositive();
                return space;
            }

            void Press(Key key, RawInputModifiers modifiers)
            {
                owner.KeyPress(key, modifiers, PhysicalKey.None, null);
                owner.KeyRelease(key, modifiers, PhysicalKey.None, null);
                Dispatcher.UIThread.RunJobs();
                owner.UpdateLayout();
            }

            void AssertReachable(Button button)
            {
                owner.FocusManager!.GetFocusedElement().Should().BeSameAs(button, button.Name!);
                AutomationProperties.GetName(button).Should().NotBeNullOrWhiteSpace();
                Top(button).Should().BeGreaterThanOrEqualTo(0, button.Name!);
                Bottom(button).Should().BeLessThanOrEqualTo(rail.Bounds.Height, button.Name!);
                var hit = owner.InputHitTest(button.TranslatePoint(new Rect(button.Bounds.Size).Center, owner)!.Value) as Visual;
                (ReferenceEquals(hit, button) || hit?.GetVisualAncestors().Contains(button) == true).Should().BeTrue(button.Name!);
            }
        });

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
                    (WorkbenchActivity.Automations, "AutomationsActivity"),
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
