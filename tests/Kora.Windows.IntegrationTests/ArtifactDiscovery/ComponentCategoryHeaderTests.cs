using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Controls;

namespace Kora.Windows.IntegrationTests.ArtifactDiscovery;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class ComponentCategoryHeaderTests
{
    [Fact]
    public Task CollapsedUserGroupKeepsCreationManagementAndWarningIndependent() =>
        HeadlessSession.RunAsync(() =>
        {
            var actions = new List<(string? Id, bool Issues)>();
            var group = ComponentCategories.Group(ComponentCategory.User, 0, new StackPanel(),
                [new("New instruction in User...", () => actions.Add(("Create", false)))],
                new(false, 1, (button, issues) => actions.Add((AutomationProperties.GetAutomationId(button), issues))));
            var list = new StackPanel { Classes = { "component-list" }, Children = { group } };
            list.Styles.Add(new StyleInclude(new Uri("avares://Kora/")) { Source = new Uri("avares://Kora/Controls/ContentGroupStyles.axaml") });
            var window = new Window { Content = list, Width = 340, Height = 150 };
            try
            {
                window.Show();
                window.UpdateLayout();
                var buttons = group.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible).ToArray();
                var toggle = buttons.OfType<ToggleButton>().Single();
                var add = buttons.Single(button => button.Classes.Contains("content-group-add"));
                var manage = buttons.Single(button => button.Classes.Contains("content-group-manage"));
                var warning = buttons.Single(button => button.Classes.Contains("content-group-warning"));
                AutomationProperties.GetName(toggle).Should().Be("User (0)");
                AutomationProperties.GetName(manage).Should().Be("Manage folders");
                AutomationProperties.GetName(warning).Should().Be("1 folder unavailable");
                var badge = toggle.GetVisualDescendants().OfType<Border>().Single(border => border.Classes.Contains("count-badge"));
                ((TextBlock)badge.Child!).Text.Should().Be("0");
                static double Right(Control item, Control parent) => item.TranslatePoint(new(item.Bounds.Width, 0), parent)!.Value.X;
                Right(badge, list).Should().BeLessThanOrEqualTo(warning.TranslatePoint(default, list)!.Value.X);
                Right(warning, list).Should().BeLessThanOrEqualTo(manage.TranslatePoint(default, list)!.Value.X);
                Right(manage, list).Should().BeLessThanOrEqualTo(add.TranslatePoint(default, list)!.Value.X);
                Right(add, list).Should().Be(list.Bounds.Width);

                void Invoke(Button button)
                {
                    button.Focus(NavigationMethod.Tab).Should().BeTrue();
                    window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                    window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                }
                Invoke(add);
                Invoke(manage);
                Invoke(warning);
                group.IsExpanded.Should().BeFalse();
                actions.Should().Equal(("Create", false), ("UserManageLocations", false), ("UserLocationIssues", true));
                actions.Clear();
                var menu = group.ContextMenu!.Items.OfType<MenuItem>().ToArray();
                menu.Select(item => item.Header).Should().Equal("New instruction in User...", "Manage folders", "Review unavailable User folders");
                foreach (var item in menu) { item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); }
                actions.Should().Equal(("Create", false), ("UserManageLocations", false), ("UserLocationIssues", true));
                Invoke(toggle);
                group.IsExpanded.Should().BeTrue();
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task OnlyUserCanManageFilesAndFixedLocationsOfferRecoveryWithoutCreation() =>
        HeadlessSession.RunAsync(() =>
        {
            var requests = new List<(string? Id, bool Issues)>();
            var locations = new ComponentCategoryLocations(true, 2,
                (button, issues) => requests.Add((AutomationProperties.GetAutomationId(button), issues)));
            var bundled = ComponentCategories.Group(ComponentCategory.BuiltIn, 0, new StackPanel(), [], locations);
            bundled.ContextMenu.Should().BeNull();
            var fixedGroup = ComponentCategories.Group(ComponentCategory.Kora, 0, new StackPanel(), [], locations);
            var user = ComponentCategories.Group(ComponentCategory.User, 0, new StackPanel(), [], locations with { UnavailableCount = 0 });
            var fixedAction = ((Grid)fixedGroup.Header!).Children.OfType<Button>().Single(button => button is not ToggleButton);
            AutomationProperties.GetName(fixedAction).Should().Be("2 files unavailable");
            ((TextBlock)fixedAction.Content!).Text.Should().Be("2 files unavailable");
            var userAction = ((Grid)user.Header!).Children.OfType<Button>().Single(button => button is not ToggleButton);
            AutomationProperties.GetName(userAction).Should().Be("Manage configuration files");
            var warning = fixedGroup.ContextMenu!.Items.OfType<MenuItem>().Single();
            warning.Header.Should().Be("Review unavailable Kora files");
            warning.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var manage = user.ContextMenu!.Items.OfType<MenuItem>().Single();
            manage.Header.Should().Be("Manage configuration files");
            manage.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            requests.Should().Equal(("KoraLocationIssues", true), ("UserManageLocations", false));
        });
}
