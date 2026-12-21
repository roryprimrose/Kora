using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Controls;

using Microsoft.Extensions.Logging.Abstractions;

using ShapePath = Avalonia.Controls.Shapes.Path;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Fact]
    public async Task Expanded_panes_follow_their_active_rail_icon_and_leave_compact_chat_unbranded()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            window.Resources["KoraAccentBrush"] = new SolidColorBrush(Colors.Gold);
            window.Resources["KoraAccentForegroundBrush"] = new SolidColorBrush(Colors.Navy);
            AssertPane("Sessions", "SessionsActivity");
            var hosted = new Border();
            foreach (var (activity, title, rail) in new[]
            {
                (WorkbenchActivity.SessionManagement, "Session management", "SessionsActivity"),
                (WorkbenchActivity.NewRequest, "New request", "SessionsActivity"),
                (WorkbenchActivity.Attachments, "Attachments", "SessionsActivity"),
                (WorkbenchActivity.Settings, "Settings", "SettingsActivity"),
                (WorkbenchActivity.Permissions, "Permissions", "PermissionsActivity"),
                (WorkbenchActivity.Customizations, "Customizations", "CustomizationsActivity"),
                (WorkbenchActivity.SharedSkills, "Shared skills", "CustomizationsActivity"),
                (WorkbenchActivity.SkillEditor, "Skill editor", "CustomizationsActivity"),
                (WorkbenchActivity.AgentEditor, "Agent profile", "CustomizationsActivity"),
                (WorkbenchActivity.ObservationEditor, "Observation workflow", "CustomizationsActivity"),
            })
            {
                window.ShowHostedView(activity, hosted);
                AssertPane(title, rail);
            }

            using var evidence = new EvidenceWindowController(f.Native.Main, f.Native.Evidence, f.Native.Access,
                NullLogger<EvidenceViewModel>.Instance, f.Native.Access);
            evidence.BindWorkbench(() => window, view => window.ShowHostedView(
                view.DataContext is EvidenceViewModel { IsLogs: true } ? WorkbenchActivity.Logs : WorkbenchActivity.Audit, view));
            window.BindEvidenceNavigation(evidence.Open, evidence.OpenLogs);
            Click("AuditActivity");
            await evidence.OpeningOperation;
            AssertPane("Audit", "AuditActivity");
            Click("LogsActivity");
            await evidence.OpeningOperation;
            AssertPane("Logs", "LogsActivity");

            using var help = new DocumentationWindowController(new Guide(), f.Native.Main,
                NullLogger<DocumentationWindowController>.Instance);
            help.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Help, view));
            Click("HelpActivity");
            AssertPane("Documentation", "HelpActivity");
            window.Width = 380;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var guide = (DocumentationView)window.PresentedHostedView!;
            guide.GuideHeader.GetVisualDescendants().OfType<Button>().Should().BeEmpty();
            guide.GuideHeader.Bounds.Height.Should().BeApproximately(72, 1);
            guide.FindControl<StackPanel>("DocumentPanel")!.Bounds.Width.Should().BePositive();
            guide.FindControl<TextBox>("DocumentationFilter")!.Bounds.Width.Should().BePositive();

            Click("SessionsActivity");
            await f.Sessions.InteractionOperation;
            Click("CollapseWorkbench");
            Dispatcher.UIThread.RunJobs();
            window.IsExpanded.Should().BeFalse();
            VisibleHeaders().Should().BeEmpty();
            window.FindControl<Image>("CaptionIcon")!.IsEffectivelyVisible.Should().BeTrue();

            void Click(string name) => window.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            IEnumerable<WorkbenchPaneHeader> VisibleHeaders() => window.GetVisualDescendants()
                .OfType<WorkbenchPaneHeader>().Where(header => header.IsEffectivelyVisible);

            void AssertPane(string title, string rail)
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                using var frame = window.CaptureRenderedFrame();
                frame.Should().NotBeNull();
                var header = VisibleHeaders().Single();
                header.Bounds.Height.Should().BeApproximately(72, 1);
                header.FindControl<TextBlock>("PaneTitle")!.Text.Should().Be(title);
                header.FindControl<TextBlock>("PaneSubtitle")!.Text.Should().NotBeNullOrWhiteSpace();
                header.FindControl<TextBlock>("Initial")!.IsEffectivelyVisible.Should().BeFalse();
                var badge = header.FindControl<Border>("Badge")!;
                badge.Background.Should().BeOfType<SolidColorBrush>().Which.Color.Should().Be(Colors.Gold);
                var button = window.FindControl<Button>(rail)!;
                button.Classes.Should().Contain("active");
                var paths = badge.GetVisualDescendants().OfType<ShapePath>().Where(path => path.Data is not null).ToArray();
                var originals = button.GetVisualDescendants().OfType<ShapePath>().ToArray();
                paths.Should().HaveSameCount(originals).And.NotBeEmpty();
                if (string.Equals(rail, "SettingsActivity", StringComparison.Ordinal))
                {
                    badge.Bounds.Size.Should().Be(new Size(34, 34));
                    button.Bounds.Size.Should().Be(new Size(48, 48));
                    var cog = originals.Should().ContainSingle().Which;
                    cog.Data.Should().BeSameAs(WorkbenchIcons.Settings);
                    cog.Stroke.Should().BeSameAs(button.Foreground);
                    foreach (var icon in new[] { cog, paths.Single() })
                    {
                        icon.Bounds.Size.Should().Be(new Size(24, 24));
                        icon.Fill.Should().BeNull();
                        icon.StrokeThickness.Should().Be(1.5);
                        icon.StrokeJoin.Should().Be(PenLineJoin.Round);
                        icon.StrokeLineCap.Should().Be(PenLineCap.Round);
                    }
                }
                for (var index = 0; index < paths.Length; index++)
                {
                    paths[index].Data.Should().BeSameAs(originals[index].Data);
                    paths[index].Stroke.Should().BeOfType<SolidColorBrush>().Which.Color.Should().Be(Colors.Navy);
                    paths[index].Bounds.Width.Should().BePositive();
                }
                window.GetVisualDescendants().OfType<TextBlock>()
                    .Where(text => text.Classes.Contains("standalone-heading") && text.IsEffectivelyVisible)
                    .Should().BeEmpty();
            }
        });
    }
}
