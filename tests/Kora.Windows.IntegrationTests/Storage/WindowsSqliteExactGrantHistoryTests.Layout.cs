using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Interaction;
using Kora.Windows.IntegrationTests.Audio;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed partial class WindowsSqliteExactGrantHistoryTests
{
    [WindowsFact]
    public async Task PermissionGrantsContentWrapsToTheViewportAndScrollsHorizontallyOnlyBelowItsMinimumWidth()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await using var control = Control(f);
        await HeadlessSession.RunAsync(() =>
        {
            using var state = new ExactGrantsViewModel(f.Store, control, new Access(), static () => true,
                NullLogger<ExactGrantsViewModel>.Instance);
            var window = new ExactGrantsWindow(state) { Width = 1050, Height = 900 };
            var narrow = new Window { Width = 500, Height = 900 };
            using var narrowView = new ExactGrantsView(narrow, static () => true, state);
            narrow.Content = narrowView;
            try
            {
                window.Show();
                window.UpdateLayout();
                var root = window.FindControl<Grid>("PermissionLayoutRoot")!;
                var viewport = root.GetVisualAncestors().OfType<ScrollViewer>().First();
                viewport.Extent.Width.Should().BeLessThanOrEqualTo(viewport.Viewport.Width + 0.5, "a normal window must not need horizontal scrolling");
                foreach (var input in root.GetVisualDescendants().OfType<Control>()
                    .Where(item => item is TextBox or ComboBox or Button && item.IsEffectivelyVisible && item.Bounds.Width > 0))
                {
                    var right = input.TranslatePoint(new Point(input.Bounds.Width, 0), viewport)!.Value.X;
                    right.Should().BeLessThanOrEqualTo(viewport.Viewport.Width + 0.5,
                        $"{Avalonia.Automation.AutomationProperties.GetName(input)} must wrap inside the window instead of running off its edge");
                }

                narrow.Show();
                narrow.UpdateLayout();
                var narrowViewport = narrowView.FindControl<Grid>("PermissionLayoutRoot")!.GetVisualAncestors().OfType<ScrollViewer>().First();
                narrowViewport.Extent.Width.Should().BeGreaterThan(narrowViewport.Viewport.Width, "below the minimum width the content stays reachable by scrolling");
            }
            finally
            {
                window.Close();
                narrow.Close();
            }
            return Task.CompletedTask;
        });
    }
}
