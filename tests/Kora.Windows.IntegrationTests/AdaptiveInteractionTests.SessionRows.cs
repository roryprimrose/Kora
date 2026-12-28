using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Presentation;

using Shape = Avalonia.Controls.Shapes.Shape;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task SessionRowKeepsOneLeadingIndicatorAndUnseenWeightIndependentOfSelection(bool dark) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            var window = f.Window!;
            window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            window.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Kora/"))
            { Source = new Uri("avares://Kora/Assets/ThemeResources.axaml") });
            var row = SelectedRow(f);
            var session = f.Conversation.Authority.SessionId;
            var title = row.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Classes.Contains("session-title"));
            var reason = row.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Classes.Contains("session-reason"));
            var start = title.TranslatePoint(default, row)!.Value.X;
            var peer = ControlAutomationPeer.CreatePeerForElement(row)!;
            var height = row.Bounds.Height;
            Check("row-quiet", "KoraMutedForegroundBrush", FontWeight.Normal).Bounds.Width.Should().Be(4);

            f.Model.MarkAttention(session, SessionAttentionReason.Failed);
            Check("row-failure", "KoraErrorBrush", FontWeight.Normal);
            f.Model.MarkAttention(session, SessionAttentionReason.Question);
            Check("row-answer", "KoraWarningBrush", FontWeight.Normal);
            peer.GetName().Should().Contain("Needs an answer");
            f.Model.MarkAttention(session, SessionAttentionReason.Approval);
            Check("row-permission", "KoraWarningBrush", FontWeight.Normal);
            peer.GetName().Should().Contain("Needs permission");
            reason.Text.Should().Be("Needs permission");
            row.IsSelected.Should().BeTrue();

            // Exercise the rendered combinations independently of the storage/viewport state machine.
            row.Tag = new SessionRowState(SessionRowKind.Permission, "Needs permission", true, "First topic, Unseen output, Needs permission");
            Check("row-permission", "KoraWarningBrush", FontWeight.Bold);
            peer.GetName().Should().Contain("Unseen output").And.Contain("Needs permission");
            row.Tag = new SessionRowState(SessionRowKind.Unseen, string.Empty, true, "First topic, Unseen output");
            Check("row-unseen", "KoraSessionUpdateBrush", FontWeight.Bold).Bounds.Width.Should().Be(8);
            row.Bounds.Height.Should().Be(height);
            row.Tag = new SessionRowState(SessionRowKind.Missed, "Missed reply", true, "First topic, Unseen output, Missed reply");
            Check("row-missed", "KoraSessionUpdateBrush", FontWeight.Bold);
            row.Tag = new SessionRowState(SessionRowKind.Notification, "Notification", false, "First topic, Notification");
            Check("row-notification", "KoraSessionUpdateBrush", FontWeight.Normal);
            reason.Text.Should().Be("Notification");
            f.Admission.Calls.Should().Be(0);

            Shape Check(string expected, string color, FontWeight weight)
            {
                RenderRow(window);
                var glyph = row.GetVisualDescendants().OfType<Shape>().Single(shape =>
                    shape.IsEffectivelyVisible && shape.GetVisualAncestors().OfType<Panel>().Any(panel => panel.Classes.Contains("session-indicator")));
                glyph.Classes.Should().Contain(expected);
                ComposerColor(glyph.Stroke ?? glyph.Fill).Should().Be(ComposerResourceColor(window, color));
                (glyph.TranslatePoint(default, row)!.Value.X + glyph.Bounds.Width).Should().BeLessThan(start);
                title.TranslatePoint(default, row)!.Value.X.Should().Be(start);
                title.FontWeight.Should().Be(weight);
                return glyph;
            }
        });

    [Fact]
    public Task SessionRowWorkingIndicatorRemainsReadableWithoutMotionAndReleasesItsSubscription() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            var window = f.Window!;
            var motion = new SearchMotion();
            window.SessionView.BindSidebarMotion(window, f.Native.Main, motion);
            var row = SelectedRow(f);
            row.Tag = new SessionRowState(SessionRowKind.Working, "Working…", false, "First topic, Working…");
            var spinner = row.GetVisualDescendants().OfType<Shape>().Single(shape => shape.Classes.Contains("row-spinner"));
            AssertWorking(animated: true);
            motion.Set(MotionPreference.ReducedMotion);
            AssertWorking(animated: false);
            motion.Set(MotionPreference.AnimationsEnabled);
            AssertWorking(animated: true);
            window.ShowHostedView(WorkbenchActivity.Settings, new Border());
            motion.Subscribed.Should().BeFalse();
            f.Admission.Calls.Should().Be(0);

            void AssertWorking(bool animated)
            {
                RenderRow(window);
                spinner.IsEffectivelyVisible.Should().BeTrue();
                var rotation = spinner.RenderTransform as RotateTransform
                    ?? (spinner.RenderTransform as TransformGroup)?.Children.OfType<RotateTransform>().SingleOrDefault();
                (rotation?.IsAnimating(RotateTransform.AngleProperty) == true).Should().Be(animated);
                row.GetVisualDescendants().OfType<TextBlock>().Should()
                    .ContainSingle(text => text.IsEffectivelyVisible && text.Text == "Working…");
                ControlAutomationPeer.CreatePeerForElement(row)!.GetName().Should().Be("First topic, Working…");
            }
        });

    private static ListBoxItem SelectedRow(Fixture f)
    {
        var window = f.Window!;
        var list = window.SessionView.SessionListFor(f.Conversation);
        var selected = f.Model.SelectedListSession!;
        list.ScrollIntoView(selected);
        RenderRow(window);
        return list.ContainerFromItem(selected).Should().BeOfType<ListBoxItem>().Which;
    }

    private static void RenderRow(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame();
        frame.Should().NotBeNull();
    }
}
