using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Infrastructure;
using Kora.Controls;
using Kora.Core.Configuration;
using Kora.Core.Presentation;
using Kora.Definitions.Skills;
using Kora.NativeUxFixture;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class BoundedSurfaceAccessibilityTests
{
    [Fact]
    public async Task ReducedMotionCheckboxIsNamedSavesConfirmedStateAndResetsOnlyMotion()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var window = new SettingsWindow(fixture.Main);
            try
            {
                window.Show();
                window.UpdateLayout();
                var checkbox = window.GetVisualDescendants().OfType<CheckBox>()
                    .Single(control => string.Equals(
                        ControlAutomationPeer.CreatePeerForElement(control)!.GetName(), "Reduced motion", StringComparison.Ordinal));
                checkbox.IsChecked.Should().BeFalse();
                fixture.Main.ThemeMode = ApplicationThemeMode.Dark;
                await fixture.Main.AppearanceUpdate;
                checkbox.IsChecked = true;
                await fixture.Main.AppearanceUpdate;
                fixture.Main.IsReducedMotionEnabled.Should().BeTrue();
                checkbox.IsChecked.Should().BeTrue();
                await fixture.Main.ResetReducedMotionCommand.ExecuteAsync();
                checkbox.IsChecked.Should().BeFalse();
                fixture.Main.IsReducedMotionEnabled.Should().BeFalse();
                fixture.Main.ThemeMode.Should().Be(ApplicationThemeMode.Dark);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Assistant_name_editor_has_a_stable_label_and_authoritative_help_after_save_and_reset()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var window = new SettingsWindow(fixture.Main);
            try
            {
                window.Show();
                window.ShowVoiceRecovery();
                window.UpdateLayout();
                var editor = window.GetVisualDescendants().OfType<TextBox>()
                    .Single(control => string.Equals(control.Text, "Kora", StringComparison.Ordinal));
                var peer = ControlAutomationPeer.CreatePeerForElement(editor)!;
                peer.GetName().Should().Be("Assistant name");
                peer.GetHelpText().Should().Be(fixture.Main.AssistantNameConfigurationDescription);

                await fixture.Main.SetAssistantNameAsync("Nova Ray");
                window.UpdateLayout();
                editor.Text.Should().Be("Nova Ray");
                peer.GetName().Should().Be("Assistant name");
                peer.GetHelpText().Should().Be(fixture.Main.AssistantNameConfigurationDescription)
                    .And.Contain("Nova Ray");

                await fixture.Main.ResetAssistantNameCommand.ExecuteAsync();
                window.UpdateLayout();
                editor.Text.Should().Be("Kora");
                peer.GetName().Should().Be("Assistant name");
                peer.GetHelpText().Should().Be(fixture.Main.AssistantNameConfigurationDescription);
                fixture.Main.IsVoiceEnabled.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Light_navigation_uses_secondary_text_without_changing_dark_navigation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var window = new SettingsWindow(fixture.Main) { RequestedThemeVariant = ThemeVariant.Dark };
            try
            {
                window.Show();
                window.UpdateLayout();
                var tabs = window.FindControl<Kora.Controls.SettingsBrowser>("SettingsTabs")!;
                var inactive = tabs.GetVisualDescendants().OfType<TreeViewItem>().First(item => !item.IsSelected);
                var presentation = new Avalonia.Application();
                NativeUxFixtureHost.LoadPresentation(presentation);
                var resources = presentation.Resources;
                presentation.Resources = new ResourceDictionary();
                window.Resources.MergedDictionaries.Add(resources);
                window.UpdateLayout();
                window.TryGetResource("KoraMutedForegroundBrush", ThemeVariant.Dark, out var darkMuted).Should().BeTrue();
                inactive.Foreground.Should().BeSameAs(darkMuted);

                window.RequestedThemeVariant = ThemeVariant.Light;
                window.UpdateLayout();
                window.TryGetResource("KoraMutedForegroundBrush", ThemeVariant.Light, out var muted).Should().BeTrue();
                inactive.Foreground.Should().BeSameAs(muted);
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData("5", "Response timeout in seconds")]
    [InlineData("10", "Presence timeout in seconds")]
    public async Task Timeout_labels_resolve_on_spinner_editor_and_step_buttons(string value, string label)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var window = new SettingsWindow(fixture.Main);
            window.ShowSection(Kora.Application.Presentation.SettingsSection.Appearance);
            try
            {
                window.Show();
                window.UpdateLayout();
                var spinner = window.GetVisualDescendants().OfType<NumericUpDown>()
                    .Single(control => string.Equals(control.Text, value, StringComparison.Ordinal));
                ControlAutomationPeer.CreatePeerForElement(spinner)!.GetName().Should().Be(label);
                var editor = spinner.GetVisualDescendants().OfType<TextBox>().Single();
                ControlAutomationPeer.CreatePeerForElement(editor)!.GetName().Should().Be(label);
                var buttons = spinner.GetVisualDescendants().OfType<Button>().ToArray();
                buttons.Should().HaveCount(2);
                buttons.Select(button => ControlAutomationPeer.CreatePeerForElement(button)!.GetName())
                    .Should().BeEquivalentTo($"Increase {label}", $"Decrease {label}");
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Appearance_tab_cycle_reaches_all_inputs_and_returns_through_the_selected_tab(bool reverse)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var window = new SettingsWindow(fixture.Main);
            window.ShowSection(Kora.Application.Presentation.SettingsSection.Appearance);
            try
            {
                window.Show();
                window.Activate();
                window.UpdateLayout();
                var tab = window.FindControl<Kora.Controls.SettingsBrowser>("SettingsTabs")!.SelectedItem!;
                var first = ((Control)tab.Content!).GetVisualDescendants().OfType<ComboBox>().First();
                var cycle = ReadCycle(window, first, reverse);
                cycle.Select(control => ControlAutomationPeer.CreatePeerForElement(control)!.GetName())
                    .Should().BeEquivalentTo(
                        "Search settings", "Appearance", "Reading text size percentage", "Reduced motion", "Show animated presence", "Application theme",
                        "Response visibility", "Response timeout in seconds", "Keep responses on top", "Conversation side", "Animation mode", "Presence timeout in seconds",
                        "Presence size in pixels", "Dot size percent", "Dot density percent", "Movement speed percent",
                        "Scale presence with speech playback", "Speech scale amount percent",
                        "Application theme actions", "Reading text size actions", "Reduced motion actions", "Response visibility actions",
                        "Response timeout actions", "Keep responses on top actions", "Conversation side actions", "Show presence actions", "Animation mode actions",
                        "Presence timeout actions", "Presence size actions", "Dot size actions", "Dot density actions",
                        "Movement speed actions", "Speech sizing actions", "Speech scale amount actions");
                cycle.Should().ContainSingle(control => control is TreeViewItem);
                ReadCycle(window, first, reverse).Should().Equal(cycle);
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AppearanceTabCycleIncludesOnlyEligibleUndoActions(bool reverse)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var window = new SettingsWindow(fixture.Main);
            window.ShowSection(Kora.Application.Presentation.SettingsSection.Appearance);
            try
            {
                window.Show();
                window.Activate();
                window.UpdateLayout();
                var tab = window.FindControl<Kora.Controls.SettingsBrowser>("SettingsTabs")!.SelectedItem!;
                var first = ((Control)tab.Content!).GetVisualDescendants().OfType<ComboBox>().First();
                var baseline = ReadCycle(window, first, reverse);
                var review = window.FindControl<Button>("ReviewSettingsUndo")!;
                var confirm = window.FindControl<Button>("ConfirmSettingsUndo")!;
                var cancel = window.FindControl<Button>("CancelSettingsUndo")!;
                baseline.Should().NotContain(review).And.NotContain(confirm).And.NotContain(cancel);

                void AssertCycle(params Button[] actions)
                {
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    ReadCycle(window, first, reverse).Should().BeEquivalentTo(baseline.Concat(actions));
                }

                fixture.Main.ThemeMode = ApplicationThemeMode.Dark;
                await fixture.Main.AppearanceUpdate;
                AssertCycle(review);

                await ((AsyncCommand)review.Command!).ExecuteAsync();
                AssertCycle(review, confirm, cancel);

                await ((AsyncCommand)cancel.Command!).ExecuteAsync();
                AssertCycle(review);

                await ((AsyncCommand)review.Command!).ExecuteAsync();
                await ((AsyncCommand)confirm.Command!).ExecuteAsync();
                AssertCycle();
                fixture.Main.CanReviewSettingsUndo.Should().BeFalse();
                fixture.Main.CanConfirmSettingsUndo.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(Key.Space, PhysicalKey.Space, " ")]
    [InlineData(Key.Enter, PhysicalKey.Enter, null)]
    public async Task AppearanceResetMenuOpensWithKeyboardAndResetsOnlyItsField(
        Key key, PhysicalKey physicalKey, string? keySymbol)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            fixture.Main.ThemeMode = ApplicationThemeMode.Dark;
            fixture.Main.PresenceSizePixels = 480;
            await fixture.Main.AppearanceUpdate;
            var window = new SettingsWindow(fixture.Main);
            window.ShowSection(Kora.Application.Presentation.SettingsSection.Appearance);
            try
            {
                window.Show();
                window.Activate();
                window.UpdateLayout();
                var actions = window.GetVisualDescendants().OfType<SettingActionsButton>()
                    .Where(action => action.IsEffectivelyVisible).ToArray();
                actions.Should().HaveCount(18);
                actions.Select(action => action.SettingName).Should().Equal(
                    "Start Kora at Windows user logon", "Normal manual startup presentation",
                    "Application theme", "Reading text size", "Reduced motion", "Response visibility", "Response timeout",
                    "Keep responses on top", "Conversation side", "Show presence", "Animation mode", "Presence timeout",
                    "Presence size", "Dot size", "Dot density", "Movement speed", "Speech sizing", "Speech scale amount");
                foreach (var action in actions)
                {
                    action.Content.Should().BeOfType<Avalonia.Controls.Shapes.Path>();
                    action.HorizontalAlignment.Should().Be(HorizontalAlignment.Right);
                    action.VerticalAlignment.Should().Be(VerticalAlignment.Top);
                    action.Bounds.Top.Should().BeApproximately(0, 0.1);
                    action.Bounds.Right.Should().BeApproximately(((Grid)action.Parent!).Bounds.Width, 0.1);
                    action.ResetCommand.Should().NotBeNull();
                    var menu = (MenuFlyout)action.Flyout!;
                    var item = menu.Items.OfType<MenuItem>().Single(option => option.Header is "Reset setting");
                    item.Header.Should().Be("Reset setting");
                    item.Command.Should().BeSameAs(action.ResetCommand);
                    ControlAutomationPeer.CreatePeerForElement(action)!.GetName().Should().Be($"{action.SettingName} actions");
                    ControlAutomationPeer.CreatePeerForElement(item)!.GetName().Should().Be($"Reset {action.SettingName} to its default");
                }

                var theme = actions.Single(action => string.Equals(action.SettingName, "Application theme", StringComparison.Ordinal));
                theme.Focus().Should().BeTrue();
                window.KeyPress(key, RawInputModifiers.None, physicalKey, keySymbol);
                window.KeyRelease(key, RawInputModifiers.None, physicalKey, keySymbol);
                window.UpdateLayout();
                var flyout = (MenuFlyout)theme.Flyout!;
                flyout.IsOpen.Should().BeTrue();
                fixture.Main.ThemeMode.Should().Be(ApplicationThemeMode.Dark);
                fixture.Main.PresenceSizePixels.Should().Be(480);
                flyout.Hide();
                await ((AsyncCommand)flyout.Items.OfType<MenuItem>().Single(option => option.Header is "Reset setting").Command!).ExecuteAsync();
                fixture.Main.ThemeMode.Should().Be(ApplicationThemeMode.System);
                fixture.Main.PresenceSizePixels.Should().Be(480);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Package_header_arrow_selection_retains_a_complete_cycle_for_the_new_read_only_file()
    {
        await HeadlessSession.RunAsync(() =>
        {
            var window = new SkillPackagesWindow(EmbeddedSkillCatalogue.Load(),
                new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance));
            try
            {
                window.Show();
                window.Activate();
                window.UpdateLayout();
                var tabs = window.FindControl<TabControl>("SourceTabs")!;
                var first = (TabItem)tabs.SelectedItem!;
                first.Focus().Should().BeTrue();
                window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                tabs.SelectedIndex.Should().Be(1);
                window.UpdateLayout();
                var selected = (TabItem)tabs.SelectedItem!;
                window.FocusManager!.GetFocusedElement().Should().BeSameAs(selected);
                var selector = window.FindControl<ComboBox>("PackageSelector")!;
                var reader = ((Control)selected.Content!).GetVisualDescendants().OfType<TextBox>().Single();
                var query = window.FindControl<TextBox>("PackageQuery")!;
                var filter = window.FindControl<ComboBox>("PackageFilter")!;
                var search = window.FindControl<Button>("SearchPackages")!;
                var clear = window.FindControl<Button>("ClearPackageSearch")!;
                var order = window.FindControl<ComboBox>("PackageOrder")!;
                var close = window.FindControl<Button>("CloseInspection")!;
                ReadCycle(window, selector, reverse: false).Select(Describe)
                    .Should().Equal(new Control[] { selected, reader, close, query, filter, search, clear, order, selector }.Select(Describe));
                ReadCycle(window, selector, reverse: true).Select(Describe)
                    .Should().Equal(new Control[] { order, clear, search, filter, query, close, reader, selected, selector }.Select(Describe));
                reader.IsReadOnly.Should().BeTrue();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Detail_escape_keeps_the_guide_alive_for_repeated_opening_and_other_bounded_windows()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var renderer = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance);
            var views = new List<DetailWindow>();
            using var details = new DetailWindowController(fixture.Documents, () => fixture.Access.Open,
                renderer, new RejectingClipboard(), (state, result, copy) =>
                {
                    var view = new DetailWindow(state, result, copy);
                    views.Add(view);
                    return view;
                }, NullLogger<DetailWindowController>.Instance);
            var guide = new DocumentationWindow(fixture.Documents, fixture.Main, details);
            var settings = new SettingsWindow(fixture.Main);
            var packages = new SkillPackagesWindow(EmbeddedSkillCatalogue.Load(), renderer);
            try
            {
                guide.Show();
                for (var index = 0; index < 3; index++)
                {
                    guide.Activate();
                    guide.FindControl<Button>("OpenDetails")!.Focus().Should().BeTrue();
                    guide.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                    var detail = views[index];
                    detail.IsVisible.Should().BeTrue();
                    detail.Owner.Should().BeSameAs(guide);
                    detail.Activate();
                    detail.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                    detail.IsVisible.Should().BeFalse();
                    detail.FindControl<TextBlock>("ProvenanceLabel")!.Text.Should().BeNullOrEmpty();
                    guide.IsVisible.Should().BeTrue();
                    guide.DataContext.Should().BeSameAs(fixture.Main);
                    settings.Show();
                    packages.Show();
                    guide.IsVisible.Should().BeTrue();
                    settings.Hide();
                    packages.Hide();
                }
            }
            finally
            {
                packages.Close();
                settings.Close();
                guide.Close();
            }
        });
    }

    private sealed class RejectingClipboard : IDetailClipboard
    {
        public Task WriteAsync(IDetailView owner, string source, string? htmlFragment) =>
            throw new InvalidOperationException("Clipboard operations are not authorized by this accessibility test.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Package_tab_cycle_includes_selector_selected_file_and_read_only_source(bool reverse)
    {
        await HeadlessSession.RunAsync(() =>
        {
            var window = new SkillPackagesWindow(EmbeddedSkillCatalogue.Load(),
                new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance));
            try
            {
                window.Show();
                window.Activate();
                window.UpdateLayout();
                var selector = window.FindControl<ComboBox>("PackageSelector")!;
                var tab = (TabItem)window.FindControl<TabControl>("SourceTabs")!.SelectedItem!;
                var source = ((Control)tab.Content!).GetVisualDescendants().OfType<TextBox>().Single();
                var query = window.FindControl<TextBox>("PackageQuery")!;
                var filter = window.FindControl<ComboBox>("PackageFilter")!;
                var search = window.FindControl<Button>("SearchPackages")!;
                var clear = window.FindControl<Button>("ClearPackageSearch")!;
                var order = window.FindControl<ComboBox>("PackageOrder")!;
                var close = window.FindControl<Button>("CloseInspection")!;
                var expected = reverse ? new Control[] { order, clear, search, filter, query, close, source, tab, selector }
                    : [tab, source, close, query, filter, search, clear, order, selector];
                ReadCycle(window, selector, reverse).Select(Describe).Should().Equal(expected.Select(Describe));
                ReadCycle(window, selector, reverse).Select(Describe).Should().Equal(expected.Select(Describe));
                source.IsReadOnly.Should().BeTrue();
            }
            finally { window.Close(); }
        });
    }

    private static List<Control> ReadCycle(Window window, Control first, bool reverse)
    {
        first.Focus().Should().BeTrue();
        var cycle = new List<Control>();
        var previous = first;
        for (var index = 0; index < 40; index++)
        {
            window.KeyPress(Key.Tab, reverse ? RawInputModifiers.Shift : RawInputModifiers.None, PhysicalKey.Tab, "Tab");
            var focused = window.FocusManager!.GetFocusedElement();
            focused.Should().BeAssignableTo<Control>();
            var control = (Control)focused!;
            ReferenceEquals(control, previous).Should().BeFalse("Tab must move, including at the selected content boundary: "
                + string.Join(" -> ", control.GetVisualAncestors().Prepend(control).OfType<Control>()
                    .Select(parent => $"{parent.GetType().Name}#{parent.Name}:{KeyboardNavigation.GetTabNavigation(parent)}"
                        + $"/index={parent.TabIndex}/stop={parent.IsTabStop}"
                        + $"/active={KeyboardNavigation.GetTabOnceActiveElement(parent)}"))
                + "; tab tree: " + string.Join(", ", window.GetVisualDescendants().OfType<Control>()
                    .Where(item => item is TabItem or Avalonia.Controls.Presenters.ItemsPresenter)
                    .Select(item => $"{Describe(item)}:{KeyboardNavigation.GetTabNavigation(item)}/index={item.TabIndex}/stop={item.IsTabStop}")));
            cycle.Add(control);
            if (ReferenceEquals(control, first)) { return cycle; }
            cycle.Should().OnlyHaveUniqueItems("focus must not loop within a nested reader instead of returning to the selector");
            previous = control;
        }
        throw new InvalidOperationException("The bounded window did not complete its Tab cycle within 40 steps.");
    }

    private static string Describe(Control control) =>
        $"{control.GetType().Name}#{control.Name}:{ControlAutomationPeer.CreatePeerForElement(control)?.GetName()}";
}
