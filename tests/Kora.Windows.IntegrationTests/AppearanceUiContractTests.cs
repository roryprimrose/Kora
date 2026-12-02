using System.Xml.Linq;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Controls;
using Kora.NativeUxFixture;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class AppearanceUiContractTests
{
    [Fact]
    public async Task FractionalCaptureSecondsPreserveCanonicalDecimalInputInCommaDecimalCultures()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var originalCulture = CultureInfo.CurrentCulture;
            using var fixture = new NativeUxFixtureSession(Path.GetFullPath("."), syntheticVoice: true);
            await fixture.InitializeAsync();
            var window = new Window { Width = 1000, Height = 900 };
            using var view = new SettingsView(fixture.Main, window);
            window.Content = view;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                window.Show();
                view.FindControl<SettingsBrowser>("SettingsTabs")!.ShowFilter("voice.trailing-silence");
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var seconds = view.GetLogicalDescendants().OfType<NumericUpDown>().Single(control =>
                    string.Equals(AutomationProperties.GetName(control), "Capture timing in seconds", StringComparison.Ordinal));
                var input = seconds.GetVisualDescendants().OfType<TextBox>().Single();
                input.Text = "1.25";
                Dispatcher.UIThread.RunJobs();
                seconds.Value.Should().Be(1.25m);
                fixture.Main.VoiceTimingSeconds.Should().Be("1.25");
                seconds.Value = 1.75m;
                Dispatcher.UIThread.RunJobs();
                input.Text.Should().Be("1.75");
                fixture.Main.VoiceTimingSeconds.Should().Be("1.75");
                fixture.Main.HasVoiceTimingReview.Should().BeFalse("editing remains inert until explicit review");
                fixture.Voice.StartCalls.Should().Be(0);
            }
            finally
            {
                window.Close();
                CultureInfo.CurrentCulture = originalCulture;
            }
        });
    }

    [Theory]
    [InlineData(900, false)]
    [InlineData(1200, true)]
    public async Task ResponseVisibilityGroupsAndDisablesSecondsWithoutDiscardingTheSavedTimeout(int width, bool dark)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetFullPath("."), syntheticVoice: true);
            await fixture.InitializeAsync();
            var window = new Window
            {
                Width = width, Height = 900,
                RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
            };
            using var view = new SettingsView(fixture.Main, window);
            window.Content = view;
            try
            {
                window.Show();
                var browser = view.FindControl<SettingsBrowser>("SettingsTabs")!;
                browser.ShowFilter("appearance.response-timeout");
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                browser.MatchCount.Should().Be(1);
                var card = view.GetLogicalDescendants().OfType<Border>().Single(control =>
                    SettingsSearch.GetId(control).Contains("appearance.response-timeout", StringComparison.Ordinal));
                var visibility = card.GetLogicalDescendants().OfType<ComboBox>().Single();
                var seconds = card.GetLogicalDescendants().OfType<NumericUpDown>().Single();
                visibility.SelectedItem.Should().Be(fixture.Main.SelectedResponseVisibility);
                seconds.IsEffectivelyEnabled.Should().BeTrue();
                seconds.Value.Should().Be(5);
                seconds.GetVisualDescendants().OfType<TextBox>().Single().Text.Should().Be("5");
                var spinner = seconds.GetVisualDescendants().OfType<ButtonSpinner>().Single();
                spinner.ShowButtonSpinner.Should().BeTrue();
                var increase = spinner.GetVisualDescendants().OfType<Button>().Single(button =>
                    string.Equals(button.Name, "PART_IncreaseButton", StringComparison.Ordinal));
                var decrease = spinner.GetVisualDescendants().OfType<Button>().Single(button =>
                    string.Equals(button.Name, "PART_DecreaseButton", StringComparison.Ordinal));
                increase.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await fixture.Main.AppearanceUpdate;
                Dispatcher.UIThread.RunJobs();
                seconds.Value.Should().Be(6);
                fixture.Main.ResponseTimeoutSeconds.Should().Be(6);
                decrease.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await fixture.Main.AppearanceUpdate;
                Dispatcher.UIThread.RunJobs();
                seconds.Value.Should().Be(5);
                fixture.Main.ResponseTimeoutSeconds.Should().Be(5);
                seconds.Bounds.Width.Should().Be(120);
                var listOrigin = visibility.TranslatePoint(default, window)!.Value;
                var secondsOrigin = seconds.TranslatePoint(default, window)!.Value;
                secondsOrigin.Y.Should().BeGreaterThan(listOrigin.Y + visibility.Bounds.Height);
                (secondsOrigin.X + seconds.Bounds.Width).Should().BeLessThan(window.ClientSize.Width);
                AutomationProperties.GetHelpText(seconds).Should().Contain("Seconds");

                (await fixture.Main.SetResponseAlwaysVisibleAsync(true)).Should().BeTrue();
                Dispatcher.UIThread.RunJobs();
                seconds.IsEffectivelyEnabled.Should().BeFalse();
                visibility.SelectedItem.Should().Be(fixture.Main.ResponseVisibilityOptions[0]);
                (await fixture.Main.SetResponseAlwaysVisibleAsync(false)).Should().BeTrue();
                Dispatcher.UIThread.RunJobs();
                seconds.IsEffectivelyEnabled.Should().BeTrue();
                seconds.Value.Should().Be(5);
                fixture.Voice.StartCalls.Should().Be(0);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void Settings_omits_general_storage_disclosure_without_leaving_an_empty_layout_row()
    {
        var document = XDocument.Load(Path.Combine(FindRepositoryRoot(), "src", "Kora", "SettingsView.axaml"));
        document.Descendants().Attributes().Should().NotContain(attribute =>
            string.Equals(attribute.Value, "{Binding LocalStorageDisclosure}", StringComparison.Ordinal));
        var layout = document.Root!.Elements().Single(element =>
            string.Equals(element.Name.LocalName, "Grid", StringComparison.Ordinal));
        layout.Attribute("RowDefinitions")!.Value.Should().Be("72,Auto,*");
        layout.Elements().Select(element => element.Name.LocalName)
            .Should().Equal("Border", "StackPanel", nameof(SettingsBrowser));
        var undo = layout.Elements().Single(element =>
            string.Equals(element.Name.LocalName, "StackPanel", StringComparison.Ordinal));
        undo.Attribute("Grid.Row")!.Value.Should().Be("1");
        undo.Elements().Single(element =>
            string.Equals(element.Attribute("Text")?.Value, "{Binding SettingsUndoDescription}", StringComparison.Ordinal))
            .Name.LocalName.Should().Be("TextBlock");
        var undoActions = undo.Elements().Single(element =>
            string.Equals(element.Name.LocalName, "StackPanel", StringComparison.Ordinal));
        undoActions.Elements().Where(element =>
            string.Equals(element.Name.LocalName, "Button", StringComparison.Ordinal))
            .Select(element => element.Attribute("Content")!.Value)
            .Should().Equal("Undo the last settings change", "Confirm settings undo", "Cancel settings undo");
        layout.Elements().Single(element =>
            string.Equals(element.Name.LocalName, nameof(SettingsBrowser), StringComparison.Ordinal))
            .Attribute("Grid.Row")!.Value.Should().Be("2");
    }

    [Fact]
    public void Settings_preview_notice_preserves_experimental_opt_in_and_non_production_warning()
    {
        var document = XDocument.Load(Path.Combine(FindRepositoryRoot(), "src", "Kora", "SettingsView.axaml"));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var warning = document.Descendants().Single(element =>
            string.Equals(element.Attribute(xaml + "Name")?.Value, "DevelopmentPreviewStatus", StringComparison.Ordinal));
        warning.Attribute("Text")!.Value.Should().Contain("DEVELOPMENT PREVIEW")
            .And.Contain("experimental").And.Contain("explicit opt-in").And.Contain("not ready for production use");
        warning.Attribute("IsVisible")!.Value.Should().Be("False");
        var setup = document.Descendants().Single(element =>
            string.Equals(element.Attribute(xaml + "Name")?.Value, "DevelopmentPreviewSetup", StringComparison.Ordinal));
        setup.Attribute("IsVisible")!.Value.Should().Be("False");
        setup.Attribute("Click")!.Value.Should().Be("OnDevelopmentPreviewSetup");
    }

    [Fact]
    public void Settings_copy_avoids_internal_implementation_terms()
    {
        var document = XDocument.Load(Path.Combine(FindRepositoryRoot(), "src", "Kora", "SettingsView.axaml"));
        var copy = string.Join("\n", document.Descendants().Attributes()
            .Where(attribute => attribute.Name.LocalName is "Text" or "Content" or "Header" or "SettingName" or "AutomationProperties.Name" or "AutomationProperties.HelpText")
            .Select(attribute => attribute.Value)
            .Where(value => !value.StartsWith('{')));

        foreach (var jargon in new[] { "SQLite", "Avalonia", "tuple", "admission", "qualification", "egress", "UTF-16", "PTT" })
        {
            copy.Should().NotContain(jargon);
        }
        copy.Should().Contain("Keep diagnostic records").And.Contain("new records only")
            .And.Contain("does not send data").And.Contain("not yet available");
    }

    private static readonly string[] MouseEvents =
    [
        "PointerMovedEvent",
        "PointerPressedEvent",
        "PointerReleasedEvent",
        "PointerWheelChangedEvent",
    ];

    [Fact]
    public void SettingsGroupAppearanceBeforePresence()
    {
        var root = FindRepositoryRoot();
        var document = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        var tab = document.Descendants().Where(element =>
            string.Equals(element.Name.LocalName, nameof(SettingsPage), StringComparison.Ordinal))
            .Single(element => string.Equals(element.Attribute("Header")?.Value, "Appearance", StringComparison.Ordinal));

        var headings = tab.Descendants(avalonia + "TextBlock")
            .Where(element => string.Equals(element.Attribute("FontSize")?.Value, "18", StringComparison.Ordinal)
                || string.Equals(element.Attribute("Classes")?.Value, "settings-title", StringComparison.Ordinal))
            .Select(element => AssistantNameXaml.Resolve(element.Attribute("Text")?.Value));

        headings.Should().Equal(
            "Start Kora at Windows user logon",
            "Normal manual startup presentation",
            "Appearance",
            "Application theme",
            "Reading text size",
            "Reduced motion",
            "Response visibility",
            "Keep responses on top",
            "Conversation side",
            "Presence",
            "Show presence",
            "Animation mode",
            "Presence timeout",
            "Presence size",
            "Dot size",
            "Dot density",
            "Movement speed",
            "Speech sizing",
            "Speech scale amount");
    }

    [Fact]
    public void Existing_direct_controls_bind_authoritative_domain_bounds_and_per_option_reset()
    {
        var root = FindRepositoryRoot();
        var document = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml"));
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ResponseTimeoutSeconds"] = "ResponseWindowSettings.MinimumTimeoutSeconds",
            ["PresenceTimeoutSeconds"] = "PresenceSettings.MinimumTimeoutSeconds",
            ["PresenceSizePixels"] = "PresenceSettings.MinimumSizePixels",
            ["PresenceDotSizePercent"] = "PresenceSettings.MinimumDotSizePercent",
            ["PresenceDotDensityPercent"] = "PresenceSettings.MinimumDotDensityPercent",
            ["PresenceMovementSpeedPercent"] = "PresenceSettings.MinimumMovementSpeedPercent",
            ["PresenceSpeechScaleAmountPercent"] = "PresenceSettings.MinimumSpeechScaleAmountPercent",
        };
        foreach (var item in expected)
        {
            var control = document.Descendants().Single(element => string.Equals(element.Attribute("Value")?.Value, "{Binding " + item.Key + "}", StringComparison.Ordinal));
            control.Attribute("Minimum")!.Value.Should().Contain(item.Value);
            control.Attribute("Maximum")!.Value.Should().Contain(item.Value.Replace("Minimum", "Maximum", StringComparison.Ordinal));
        }
        document.Descendants().Any(element => string.Equals(element.Attribute("Text")?.Value, "{Binding AppearanceSettingStatus}", StringComparison.Ordinal)).Should().BeTrue();
        document.Descendants().Any(element => string.Equals(element.Attribute("SelectedItem")?.Value, "{Binding SelectedAppearanceOption}", StringComparison.Ordinal)).Should().BeFalse();
        var composition = File.ReadAllText(Path.Combine(root, "src", "Kora", "Program.cs"));
        composition.Should().Contain("AddSingleton<AppearanceConfigurationService>()");
    }

    [Theory]
    [InlineData("Application theme", "ResetThemeCommand", "SelectedItem", "ThemeMode")]
    [InlineData("Reading text size", "ResetReaderTextScaleCommand", "Value", "ReaderTextScalePercent")]
    [InlineData("Reduced motion", "ResetReducedMotionCommand", "IsChecked", "IsReducedMotionEnabled")]
    [InlineData("Response visibility", "ResetResponseAlwaysVisibleCommand", "SelectedItem", "SelectedResponseVisibility")]
    [InlineData("Keep responses on top", "ResetResponseWindowTopmostCommand", "SelectedItem", "SelectedResponseTopmost")]
    [InlineData("Conversation side", "ResetConversationSideCommand", "SelectedItem", "SelectedConversationSide")]
    [InlineData("Response timeout", "ResetResponseTimeoutCommand", "Value", "ResponseTimeoutSeconds")]
    [InlineData("Show presence", "ResetPresenceDisplayCommand", "IsChecked", "IsPresenceDisplayEnabled")]
    [InlineData("Animation mode", "ResetPresenceRendererCommand", "SelectedItem", "SelectedPresenceRenderer")]
    [InlineData("Presence timeout", "ResetPresenceTimeoutCommand", "Value", "PresenceTimeoutSeconds")]
    [InlineData("Presence size", "ResetPresenceSizeCommand", "Value", "PresenceSizePixels")]
    [InlineData("Dot size", "ResetPresenceDotSizeCommand", "Value", "PresenceDotSizePercent")]
    [InlineData("Dot density", "ResetPresenceDotDensityCommand", "Value", "PresenceDotDensityPercent")]
    [InlineData("Movement speed", "ResetPresenceMovementSpeedCommand", "Value", "PresenceMovementSpeedPercent")]
    [InlineData("Speech sizing", "ResetPresenceSpeechScalingCommand", "IsChecked", "IsPresenceSpeechScalingEnabled")]
    [InlineData("Speech scale amount", "ResetPresenceSpeechScaleAmountCommand", "Value", "PresenceSpeechScaleAmountPercent")]
    public void EachSettingHasItsOwnResetMenu(string label, string command, string attribute, string binding)
    {
        var document = XDocument.Load(Path.Combine(FindRepositoryRoot(), "src", "Kora", "SettingsView.axaml"));
        var actions = document.Descendants().Single(element =>
            string.Equals(element.Name.LocalName, "SettingActionsButton", StringComparison.Ordinal)
            && string.Equals(element.Attribute("SettingName")?.Value, label, StringComparison.Ordinal));
        actions.Attribute("ResetCommand")!.Value.Should().Be("{Binding " + command + "}");
        actions.Parent!.Descendants().Single(element =>
            string.Equals(element.Attribute(attribute)?.Value, "{Binding " + binding + "}", StringComparison.Ordinal))
            .Should().NotBeNull();
    }

    [Fact]
    public void Presence_and_response_windows_restart_their_timeout_for_all_mouse_events()
    {
        var root = FindRepositoryRoot();
        var windows = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["MainWindow.axaml.cs"] = "SchedulePresenceTimeout();",
            ["ResponseWindow.axaml.cs"] = "RestartResponseTimeout();",
        };

        foreach (var window in windows)
        {
            var source = File.ReadAllText(Path.Combine(root, "src", "Kora", window.Key));
            foreach (var mouseEvent in MouseEvents)
            {
                source.Should().Contain(
                    $"AddHandler({mouseEvent}, OnMouseActivity, RoutingStrategies.Tunnel, handledEventsToo: true);");
            }

            source.Should().Contain("eventArgs.Pointer.Type == PointerType.Mouse")
                .And.Contain(window.Value);
        }
    }

    [Fact]
    public void Appearance_registry_controls_expose_screen_reader_accessible_names()
    {
        var root = FindRepositoryRoot();
        var document = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml"));
        foreach (var binding in new[]
        {
            "ThemeMode", "ReaderTextScalePercent", "IsPresenceDisplayEnabled",
            "ResponseTimeoutSeconds", "PresenceTimeoutSeconds", "PresenceSizePixels",
            "PresenceDotSizePercent", "PresenceDotDensityPercent", "PresenceMovementSpeedPercent",
            "IsPresenceSpeechScalingEnabled", "PresenceSpeechScaleAmountPercent",
            "SelectedPresenceRenderer",
        })
        {
            var control = document.Descendants().Single(element => element.Attributes().Any(attribute =>
                (attribute.Name.LocalName is "SelectedItem" or "Command" or "Value" or "IsChecked")
                && string.Equals(attribute.Value, "{Binding " + binding + "}", StringComparison.Ordinal)));
            control.Attribute("AutomationProperties.Name")!.Value.Should().NotBeNullOrWhiteSpace();
        }
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository source root is unavailable.");
    }
}
