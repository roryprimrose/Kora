using System.Xml.Linq;
using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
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
                browser.ShowFilter("settings.appearance.response-window.response-timeout");
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                browser.MatchCount.Should().Be(1);
                var card = view.GetLogicalDescendants().OfType<Border>().Single(control =>
                    SettingsSearch.GetId(control).Contains("settings.appearance.response-window.response-timeout", StringComparison.Ordinal));
                var visibilityCard = view.GetLogicalDescendants().OfType<Border>().Single(control =>
                    string.Equals(SettingsSearch.GetId(control), "settings.appearance.response-window.always-show", StringComparison.Ordinal));
                var visibility = visibilityCard.GetLogicalDescendants().OfType<ComboBox>().Single();
                var secondsField = card.GetLogicalDescendants().OfType<SettingsSlider>().Single();
                var seconds = secondsField.FindControl<Slider>("SliderInput")!;
                visibility.SelectedItem.Should().Be(fixture.Main.SelectedResponseVisibility);
                seconds.IsEffectivelyEnabled.Should().BeTrue();
                seconds.Value.Should().Be(5);
                secondsField.FindControl<TextBlock>("ValueLabel")!.Text.Should().Be("5 seconds");
                seconds.Focus();
                window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                fixture.Main.ResponseTimeoutSeconds.Should().Be(5, "moving the slider does not save");
                window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                await fixture.Main.AppearanceUpdate;
                Dispatcher.UIThread.RunJobs();
                seconds.Value.Should().Be(6);
                fixture.Main.ResponseTimeoutSeconds.Should().Be(6);
                window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
                window.KeyRelease(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
                await fixture.Main.AppearanceUpdate;
                Dispatcher.UIThread.RunJobs();
                seconds.Value.Should().Be(5);
                fixture.Main.ResponseTimeoutSeconds.Should().Be(5);
                var secondsCell = ((Grid)secondsField.Parent!).ColumnDefinitions[Grid.GetColumn(secondsField)];
                secondsField.Bounds.Width.Should().BeGreaterThan(0).And.BeLessThanOrEqualTo(secondsCell.ActualWidth);
                var secondsOrigin = seconds.TranslatePoint(default, window)!.Value;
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
    public void Settings_has_no_header_or_undo_strip_above_its_pages()
    {
        var document = XDocument.Load(Path.Combine(FindRepositoryRoot(), "src", "Kora", "SettingsView.axaml"));
        document.Descendants().Attributes().Should().NotContain(attribute =>
            string.Equals(attribute.Value, "{Binding LocalStorageDisclosure}", StringComparison.Ordinal)
            || attribute.Value.Contains("SettingsUndo", StringComparison.Ordinal)
            || string.Equals(attribute.Value, "{Binding SettingsSubtitle}", StringComparison.Ordinal));
        var layout = document.Root!.Elements().Single(element =>
            string.Equals(element.Name.LocalName, "Grid", StringComparison.Ordinal));
        layout.Elements().Select(element => element.Name.LocalName)
            .Should().Equal([nameof(SettingsBrowser)], "the pages start directly at the top");
    }

    [Fact]
    public void Settings_and_response_caption_have_no_development_preview_controls()
    {
        var document = XDocument.Load(Path.Combine(FindRepositoryRoot(), "src", "Kora", "SettingsView.axaml"));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var response = XDocument.Load(Path.Combine(FindRepositoryRoot(), "src", "Kora", "ResponseWindow.axaml"));
        document.Descendants().Concat(response.Descendants())
            .Select(element => element.Attribute(xaml + "Name")?.Value)
            .Should().NotContain(name => name != null && name.StartsWith("DevelopmentPreview", StringComparison.Ordinal));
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
        copy.Should().Contain("Keep diagnostic records").And.Contain("applies to new records")
            .And.Contain("check important facts").And.Contain("Choose a provider under Models to sign in. Turning this on sends nothing by itself.");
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
            .Where(element => string.Equals(element.Attribute("FontSize")?.Value, "{DynamicResource KoraSize18}", StringComparison.Ordinal)
                || string.Equals(element.Attribute("Classes")?.Value, "settings-title", StringComparison.Ordinal))
            .Select(element => AssistantNameXaml.Resolve(element.Attribute("Text")?.Value));

        headings.Should().Equal(
            "Startup",
            "Start Kora when you sign in",
            "When Kora starts",
            "Theme and reading",
            "Application theme",
            "App text size",
            "Reduced motion",
            "Response window",
            "Response visibility",
            "Hide responses after",
            "Keep responses on top",
            "Escape hides Kora",
            "Conversation side",
            "Presence",
            "Show presence",
            "Animation mode",
            "Presence visibility",
            "Presence timeout",
            "Presence size",
            "Dot size",
            "Dot density",
            "Movement speed",
            "Speech sizing",
            "Speech scale amount");
    }

    [Fact]
    public void Microphone_and_speaker_dropdowns_share_one_device_template()
    {
        var root = FindRepositoryRoot();
        var document = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement Named(string name) => document.Descendants().Single(element =>
            string.Equals(element.Attribute(x + "Name")?.Value, name, StringComparison.Ordinal));

        foreach (var dropdown in new[] { Named("MicrophoneChoice"), Named("SpeakerChoice") })
        {
            dropdown.Attribute("ItemTemplate")!.Value.Should().Be("{StaticResource AudioDeviceChoiceTemplate}");
            dropdown.Attribute("DisplayMemberBinding").Should().BeNull("a raw label would bypass the shared presentation");
            dropdown.Descendants().Should().NotContain(element =>
                string.Equals(element.Name.LocalName, "DataTemplate", StringComparison.Ordinal), "the template is not copied per dropdown");
        }
    }

    [Fact]
    public void EverySettingIdFollowsItsVisiblePageAndGroupHierarchyWithoutCompatibilityAliases()
    {
        var document = XDocument.Load(Path.Combine(FindRepositoryRoot(), "src", "Kora", "SettingsView.axaml"));
        XNamespace controls = "using:Kora.Controls";
        var movedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in document.Descendants(controls + nameof(SettingsPage)))
        {
            var pagePath = "settings." + Segment(page.Attribute("Header")!.Value);
            foreach (var element in page.Descendants().Where(element => element.Attribute(controls + "SettingsSearch.Id") is not null))
            {
                var group = element.Attribute(controls + "SettingsSearch.Group")?.Value;
                var prefix = pagePath + (group is null ? string.Empty : "." + Segment(group));
                foreach (var id in element.Attribute(controls + "SettingsSearch.Id")!.Value.Split(' '))
                {
                    id.Should().MatchRegex("^settings\\.[a-z0-9]+(?:-[a-z0-9]+)*(?:\\.[a-z0-9]+(?:-[a-z0-9]+)*)*$");
                    if (page.Attribute("ShowsSettingCount")?.Value is "False")
                    { id.Should().Be(pagePath, "status pages have page-only navigation paths"); }
                    else if (MovedSettingLocations.TryGetValue(id, out var location))
                    {
                        movedIds.Add(id).Should().BeTrue("the preserved setting ID must have one destination");
                        (pagePath, group).Should().Be(location, "moving an existing setting must preserve its command ID");
                    }
                    else
                    {
                        id.Should().StartWith(prefix + ".", "the ID follows the visible section tree");
                        id[(prefix.Length + 1)..].Should().NotContain(".", "the remaining segment identifies the setting, not an invisible subgroup");
                    }
                }
            }
        }
        movedIds.Should().BeEquivalentTo(MovedSettingLocations.Keys, "moving a setting must not replace its command ID");
        document.Descendants().Should().NotContain(element => element.Attribute(controls + "SettingsSearch.Aliases") != null);

        static string Segment(string title) => string.Join("-", title.ToLowerInvariant().Split([' ', '&'], StringSplitOptions.RemoveEmptyEntries));
    }

    private static readonly Dictionary<string, (string Page, string? Group)> MovedSettingLocations = new(StringComparer.Ordinal)
    {
        ["settings.models.hosted-enabled"] = ("settings.models", "All chats"),
        ["settings.providers.profile"] = ("settings.models", "For new chats"),
        ["settings.providers.default-mode"] = ("settings.models", "For new chats"),
        ["settings.models.claude-reply-size"] = ("settings.models", "Claude"),
        ["settings.models.local-enabled"] = ("settings.models", "Ollama"),
        ["settings.models.on-device-reply-size"] = ("settings.models", "Ollama"),
        ["settings.speech-audio.setup.setup-comparison"] = ("settings.speech-audio", "Input"),
        ["settings.speech-audio.setup.provider"] = ("settings.speech-audio", "Output"),
        ["settings.speech-audio.input.conversational-replies"] = ("settings.speech-audio", "Voice requests"),
        ["settings.speech-audio.input.routing-advice"] = ("settings.speech-audio", "Voice requests"),
        ["settings.speech-audio.input.voice-routing-times"] = ("settings.speech-audio", "Voice requests"),
        ["settings.speech-audio.input.one-off"] = ("settings.speech-audio", "Voice requests"),
        ["settings.speech-audio.input.command-start-wait"] = ("settings.speech-audio", "Capture timing"),
        ["settings.speech-audio.input.reply-start-wait"] = ("settings.speech-audio", "Capture timing"),
        ["settings.speech-audio.input.trailing-silence"] = ("settings.speech-audio", "Capture timing"),
        ["settings.speech-audio.input.maximum-capture"] = ("settings.speech-audio", "Capture timing"),
        ["settings.responses.presentation.speech-text"] = ("settings.responses", "Captions"),
        ["settings.responses.presentation.speech-text-placement"] = ("settings.responses", "Captions"),
        ["settings.responses.presentation.speech-text-dismissal-delay"] = ("settings.responses", "Captions"),
        ["settings.responses.presentation.speech-text-screen"] = ("settings.responses", "Captions"),
        ["settings.speech-audio.input.enter-submits"] = ("settings.sessions", "Sending"),
        ["settings.speech-audio.input.submission-defaults"] = ("settings.sessions", "Sending"),
    };

    [Fact]
    public void HostAuthoredSettingsFeedbackTargetsUseDeclaredTreeDestinations()
    {
        var root = FindRepositoryRoot();
        var document = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml"));
        XNamespace controls = "using:Kora.Controls";
        var declared = new HashSet<string>(StringComparer.Ordinal) { "settings" };
        foreach (var attribute in document.Descendants().Attributes(controls + "SettingsSearch.Id"))
        {
            foreach (var id in attribute.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var segments = id.Split('.');
                for (var count = 1; count <= segments.Length; count++)
                { declared.Add(string.Join(".", segments.Take(count))); }
            }
        }
        foreach (var page in document.Descendants(controls + nameof(SettingsPage)))
        {
            declared.Add("settings." + string.Join("-", page.Attribute("Header")!.Value.ToLowerInvariant()
                .Split([' ', '&'], StringSplitOptions.RemoveEmptyEntries)));
        }
        var targets = new List<string>();
        foreach (var project in new[] { "Kora", "Kora.Application" })
        {
            var source = Path.Combine(root, "src", project);
            foreach (var file in Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
                .Where(file => !file.Split(Path.DirectorySeparatorChar).Any(segment => segment is "bin" or "obj")))
            {
                foreach (Match match in Regex.Matches(File.ReadAllText(file),
                    "ResponseActionKind\\.OpenSettings,\\s*\"[^\"]*\",\\s*\"(?<path>settings[^\"]*)\"",
                    RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
                {
                    var target = match.Groups["path"].Value;
                    Kora.Core.Tools.SettingsNavigationTool.IsValidNamespace(target).Should().BeTrue(file);
                    declared.Should().Contain(target, $"the host-authored feedback in {file} must open a declared tree destination");
                    targets.Add(target);
                }
            }
        }
        targets.Should().Contain("settings.readiness").And.Contain("settings.speech-audio.input.device");
    }

    [Fact]
    public void EverySettingsPageShowsItsSectionTreeHierarchy()
    {
        var root = FindRepositoryRoot();
        var document = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        XNamespace controls = "using:Kora.Controls";
        foreach (var page in document.Descendants().Where(element =>
            string.Equals(element.Name.LocalName, nameof(SettingsPage), StringComparison.Ordinal)
            && element.Descendants(avalonia + "TextBlock").Any(IsPageTitle)))
        {
            var header = page.Attribute("Header")!.Value;
            var title = page.Descendants(avalonia + "TextBlock").First(IsPageTitle);
            title.Attribute("Text")!.Value.Should().Be(header, "the page title matches its label in the section tree");
            var grouped = page.Descendants().Where(element => element.Attribute(controls + "SettingsSearch.Group") is not null).ToArray();
            foreach (var group in grouped.Select(GroupOf).Distinct(StringComparer.Ordinal))
            {
                var first = grouped.First(element => string.Equals(GroupOf(element), group, StringComparison.Ordinal));
                if (header is "Models")
                {
                    first.Elements(avalonia + "Grid").First().Elements(avalonia + "TextBlock").First()
                        .Attribute("Text")!.Value.Should().Be(group, "each model heading shares its row with its actions menu");
                    continue;
                }
                first.Attribute(controls + "SettingsSearch.Id").Should().BeNull($"{header} > {group} starts with its heading");
                first.Elements(avalonia + "TextBlock").First().Attribute("Text")!.Value.Should().Be(group,
                    $"the {header} page shows the {group} heading from the section tree");
            }
        }

        static bool IsPageTitle(XElement text) => string.Equals(text.Attribute("FontSize")?.Value, "{DynamicResource KoraSize28}", StringComparison.Ordinal);
        string GroupOf(XElement element) => element.Attribute(controls + "SettingsSearch.Group")!.Value;
    }

    [Fact]
    public void Existing_direct_controls_bind_authoritative_domain_bounds_and_per_option_reset()
    {
        var root = FindRepositoryRoot();
        var document = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml"));
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ResponseTimeoutSecondsInput"] = "ResponseWindowSettings.MinimumTimeoutSeconds",
            ["PresenceTimeoutSecondsInput"] = "PresenceSettings.MinimumTimeoutSeconds",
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
        document.Descendants().Any(element => string.Equals(element.Attribute("Text")?.Value, "{Binding AppearanceSettingStatus}", StringComparison.Ordinal)).Should().BeFalse(
            "appearance save failures are reported as notices, not as command help above the settings");
        document.Descendants().Any(element => string.Equals(element.Attribute("SelectedItem")?.Value, "{Binding SelectedAppearanceOption}", StringComparison.Ordinal)).Should().BeFalse();
        var composition = File.ReadAllText(Path.Combine(root, "src", "Kora", "Program.cs"));
        composition.Should().Contain("AddSingleton<AppearanceConfigurationService>(provider =>")
            .And.Contain("configuration.ConfigureNativePresenceStartupDefault(");
    }

    [Theory]
    [InlineData("Application theme", "ResetThemeCommand", "SelectedItem", "ThemeMode")]
    [InlineData("App text size", "ResetReaderTextScaleCommand", "Value", "ReaderTextScalePercentInput")]
    [InlineData("Reduced motion", "ResetReducedMotionCommand", "IsChecked", "IsReducedMotionEnabled")]
    [InlineData("Response visibility", "ResetResponseAlwaysVisibleCommand", "SelectedItem", "SelectedResponseVisibility")]
    [InlineData("Hide responses after", "ResetResponseTimeoutCommand", "Value", "ResponseTimeoutSecondsInput")]
    [InlineData("Keep responses on top", "ResetResponseWindowTopmostCommand", "SelectedItem", "SelectedResponseTopmost")]
    [InlineData("Escape hides Kora", "ResetEscapeHidesKoraCommand", "SelectedItem", "SelectedEscapeHides")]
    [InlineData("Conversation side", "ResetConversationSideCommand", "SelectedItem", "SelectedConversationSide")]
    [InlineData("Show presence", "ResetPresenceDisplayCommand", "IsChecked", "IsPresenceDisplayEnabled")]
    [InlineData("Animation mode", "ResetPresenceRendererCommand", "SelectedItem", "SelectedPresenceRenderer")]
    [InlineData("Presence visibility", "ResetPresenceAlwaysVisibleCommand", "SelectedItem", "SelectedPresenceVisibility")]
    [InlineData("Presence timeout", "ResetPresenceTimeoutCommand", "Value", "PresenceTimeoutSecondsInput")]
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
            "ThemeMode", "ReaderTextScalePercentInput", "IsPresenceDisplayEnabled",
            "ResponseTimeoutSecondsInput", "PresenceTimeoutSecondsInput", "PresenceSizePixels",
            "PresenceDotSizePercent", "PresenceDotDensityPercent", "PresenceMovementSpeedPercent",
            "IsPresenceSpeechScalingEnabled", "PresenceSpeechScaleAmountPercent",
            "SelectedPresenceRenderer", "SelectedPresenceVisibility",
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
