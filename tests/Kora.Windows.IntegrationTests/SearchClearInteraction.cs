using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

internal static class SearchClearInteraction
{
    internal static void Click(Window window, TextBox input, Size emptySize, string label)
    {
        void Render()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            using var frame = window.CaptureRenderedFrame();
            frame.Should().NotBeNull();
            input.Bounds.Size.Should().Be(emptySize);
        }
        Render();
        var clear = input.InnerRightContent.Should().BeOfType<Button>().Which;
        clear.IsEffectivelyVisible.Should().BeTrue();
        ControlAutomationPeer.CreatePeerForElement(clear)!.GetName().Should().Be(label);
        var point = clear.TranslatePoint(new Point(12, 12), window)!.Value;
        window.MouseMove(point);
        Render();
        clear.IsPointerOver.Should().BeTrue();
        clear.Bounds.Size.Should().Be(new Size(24, 24));
        var viewport = input.GetVisualDescendants().OfType<ScrollViewer>()
            .Single(viewer => ReferenceEquals(viewer.TemplatedParent, input));
        viewport.TranslatePoint(new Point(viewport.Bounds.Width, 0), input)!.Value.X.Should()
            .BeLessThanOrEqualTo(clear.TranslatePoint(default, input)!.Value.X);
        var glyph = clear.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();
        glyph.Bounds.Size.Should().Be(new Size(12, 12));
        glyph.Stroke.Should().NotBeNull();
        var hitArea = clear.GetVisualChildren().OfType<Grid>().Single();
        hitArea.Background.Should().Be(Brushes.Transparent);
        clear.Focus(NavigationMethod.Tab).Should().BeTrue();
        Render();
        var ring = clear.GetVisualDescendants().OfType<Border>().Single();
        ring.IsEffectivelyVisible.Should().BeTrue();
        ring.BorderBrush.Should().NotBeNull();
        var inset = ring.TranslatePoint(default, input)!.Value;
        inset.Y.Should().BeGreaterThan(input.BorderThickness.Top);
        (inset.Y + ring.Bounds.Height).Should().BeLessThan(input.Bounds.Height - input.BorderThickness.Bottom);
        (inset.X + ring.Bounds.Width).Should().BeLessThan(input.Bounds.Width - input.BorderThickness.Right);
        window.MouseDown(point, MouseButton.Left);
        Render();
        clear.IsPressed.Should().BeTrue();
        hitArea.Background.Should().Be(Brushes.Transparent);
        window.MouseUp(point, MouseButton.Left);
        Render();
        input.Text.Should().BeEmpty();
        input.IsFocused.Should().BeTrue();
        clear.IsVisible.Should().BeFalse();
    }
}
