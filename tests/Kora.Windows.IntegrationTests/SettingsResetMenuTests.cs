using System.Xml.Linq;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Infrastructure;
using Kora.Application.Configuration;
using Kora.Application.Voice;
using Kora.Controls;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Testing;
using Kora.NativeUxFixture;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SettingsResetMenuTests
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "WFO2000",
        Justification = "Theory discovery intentionally receives independent mutable test data.")]
    public static TheoryData<string, string, string?, string> MigratedRefreshes => new()
    {
        { "RefreshCommand", "Speech and audio", null, "Refresh devices and readiness" },
        { "RefreshMicrophonesCommand", "Microphone", null, "Refresh microphones" },
        { "InspectDetailPresentationCommand", "Detailed result offers", "CanControlDetailPresentationNative", "Refresh detailed result offers" },
        { "InspectMarkdownDisplayCommand", "Markdown display default", "CanControlMarkdownDisplayNative", "Refresh Markdown display" },
        { "InspectCommunicationActivityCommand", "Call detection", "CanChangeCommunicationActivity", "Refresh call detection" },
        { "RefreshOutputDevicesCommand", "Audio output", "CanChangeAudioOutputDevice", "Refresh speakers" },
        { "RefreshPlaybackVolumeCommand", "Kora playback volume", "CanChangePlaybackVolumeNative", "Refresh volume" },
        { "RefreshWindowsSpeechRateCommand", "Windows voice speed", "CanInspectWindowsSpeechRateNative", "Refresh voice speed" },
        { "RefreshResponseModeCommand", "Device-default response mode", "CanChangeResponseMode", "Refresh response mode" },
        { "RefreshConversationExecutionCommand", "Conversations working at once", "CanChangeConversationExecution", "Refresh conversations working at once" },
        { "RefreshSpeechTextCommand", "Speech captions", "CanChangeSpeechText", "Refresh captions" },
        { "RefreshSessionRetentionCommand", "Session inactivity retention", "CanChangeSessionRetentionNative", "Refresh archive and deletion settings" },
        { "RefreshOrdinaryDeadlineCommand", "Ordinary turn check-in interval", "CanChangeOrdinaryDeadlineNative", "Refresh ordinary turn check-in interval" },
        { "RefreshDiagnosticRetentionCommand", "Diagnostic record storage", "CanChangeDiagnosticRetentionNative", "Refresh diagnostic settings" },
        { "RefreshAuditRetentionCommand", "Security record storage", "CanChangeAuditRetentionNative", "Refresh security record settings" },
        { "GetManualCallStatusCommand", "Manual call mode", null, "Show last known call status" },
        { "RefreshInCallFeedbackCommand", "Responses during calls", "CanInspectInCallFeedbackNative", "Inspect in-call feedback preference only" },
        { "RefreshProviderModeCommand", "AI service preferences", "CanChangeProviderMode", "Refresh service mode" },
        { "RefreshProviderProfileCommand", "For new chats", "CanChangeProviderProfile", "Refresh models for the selected service" },
    };

    [Fact]
    public void Readiness_refreshes_and_installs_from_cog_menus_instead_of_buttons()
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var page = LoadSettings().Descendants().Single(element =>
            string.Equals(element.Attribute(x + "Name")?.Value, "ReadinessTab", StringComparison.Ordinal));
        XElement Cog(string name) => page.Descendants().Single(element =>
            string.Equals(element.Name.LocalName, nameof(SettingActionsButton), StringComparison.Ordinal)
            && string.Equals(element.Attribute(x + "Name")?.Value, name, StringComparison.Ordinal));
        XElement Item(XElement cog) => cog.Descendants().Single(element => string.Equals(element.Name.LocalName, "MenuItem", StringComparison.Ordinal));
        var refresh = Item(Cog("ReadinessActions"));
        refresh.Attribute("Header")!.Value.Should().Be("Refresh");
        refresh.Attribute("Command")!.Value.Should().Be("{Binding RefreshCommand}");
        var localModel = Cog("LocalModelActions");
        localModel.Attribute("IsVisible")!.Value.Should().Be("{Binding ShouldOfferLocalModelSetup}");
        var installModel = Item(localModel);
        installModel.Attribute(x + "Name")!.Value.Should().Be("InstallLocalModel");
        installModel.Attribute("Header")!.Value.Should().Be("Install");
        installModel.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanInstallLocalModel}");
        // The PowerShell cog also holds the built-in skill runtime actions, which show once that setup is bound.
        var powerShell = Cog("PowerShellActions").Descendants()
            .Where(element => string.Equals(element.Name.LocalName, "MenuItem", StringComparison.Ordinal))
            .ToDictionary(element => element.Attribute(x + "Name")!.Value, StringComparer.Ordinal);
        powerShell.Keys.Should().Equal("InstallPowerShell", "CheckSkillRuntime", "PrepareSkillRuntime", "VerifySkillRuntime", "ForgetSkillRuntime");
        powerShell["InstallPowerShell"].Attribute("Header")!.Value.Should().Be("Install");
        powerShell["InstallPowerShell"].Attribute("IsVisible")!.Value.Should().Be("{Binding ShouldOfferPowerShellSetup}");
        powerShell["InstallPowerShell"].Attribute("IsEnabled")!.Value.Should().Be("{Binding CanInstallPowerShell}");
        powerShell.Values.Skip(1).Should().OnlyContain(item => item.Attribute("IsVisible")!.Value == "False"
            && item.Attribute("Click")!.Value == "OnSkillRuntimeAction");
        page.Descendants().Where(element => string.Equals(element.Name.LocalName, "Button", StringComparison.Ordinal))
            .Select(element => element.Attribute("Content")?.Value)
            .Should().OnlyContain(content => content == "Install and verify" || content == "Cancel",
                "the only buttons left confirm or cancel the disclosed install");
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "WFO2000",
        Justification = "Theory discovery intentionally receives independent mutable test data.")]
    public static TheoryData<string, string, string?> MigratedResets => new()
    {
        { "ResetAssistantNameCommand", "Reset name to Kora", null },
        { "ResetSpeechVoiceCommand", "Reset speech voice", null },
        { "ResetSummarySentencesCommand", "Reset sentence limit", null },
        { "ResetSummaryWordsCommand", "Reset word limit", null },
        { "ResetOutputDeviceCommand", "Use system default speaker", "CanChangeAudioOutputDevice" },
        { "ResetPlaybackVolumeCommand", "Reset volume to 100%", "CanChangePlaybackVolumeNative" },
        { "ResetWindowsSpeechRateCommand", "Reset voice speed to normal (0)", "CanChangeWindowsSpeechRateNative" },
        { "ResetDetailPresentationSettingCommand", "Reset to Offer to open them", "CanControlDetailPresentationNative" },
        { "ResetMarkdownDisplaySettingCommand", "Reset to Formatted", "CanControlMarkdownDisplayNative" },
        { "ResetResponseModeCommand", "Reset to text and speech", "CanChangeResponseMode" },
        { "ResetSpeechTextCommand", "Turn captions off", "CanChangeSpeechText" },
        { "ResetSessionRetentionCommand", "Reset archive to 1 day and deletion to 30 days", "CanChangeSessionRetentionNative" },
        { "ResetOrdinaryDeadlineCommand", "Reset to 5 minutes", "CanChangeOrdinaryDeadlineNative" },
        { "ResetDiagnosticRetentionCommand", "Reset diagnostic storage to 30 days", "CanChangeDiagnosticRetentionNative" },
        { "ResetAuditRetentionCommand", "Reset security record storage to 90 days", "CanChangeAuditRetentionNative" },
        { "ResetManualCallCommand", "Reset call mode", null },
        { "ResetInCallFeedbackCommand", "Reset to on-screen responses", "CanChangeInCallFeedbackNative" },
    };

    [Theory]
    [MemberData(nameof(MigratedResets))]
    public void Migrated_reset_retains_its_exact_command_label_and_guard(
        string command, string label, string? guard)
    {
        var document = LoadSettings();
        var item = document.Descendants().Single(element =>
            string.Equals(element.Attribute("Command")?.Value, "{Binding " + command + "}", StringComparison.Ordinal));
        item.Name.LocalName.Should().Be("MenuItem");
        item.Attribute("Header")!.Value.Should().Be(label);
        item.Attribute("IsEnabled")?.Value.Should().Be(guard is null ? null : "{Binding " + guard + "}");
        var cog = item.Ancestors().Single(element =>
            string.Equals(element.Name.LocalName, nameof(SettingActionsButton), StringComparison.Ordinal));
        cog.Attribute("SettingName")!.Value.Should().NotBeNullOrWhiteSpace();
        var menuGuard = command switch
        {
            "ResetWindowsSpeechRateCommand" => "CanInspectWindowsSpeechRateNative",
            "ResetInCallFeedbackCommand" => "CanInspectInCallFeedbackNative",
            "ResetPinnedModelsCommand" => "CanChangeProviderProfile",
            _ => guard,
        };
        cog.Attribute("IsEnabled")?.Value.Should().Be(menuGuard is null ? null : "{Binding " + menuGuard + "}");
        var grid = cog.Parent!;
        grid.Name.LocalName.Should().Be("Grid");
        var columns = grid.Attribute("ColumnDefinitions")!.Value.Split(',');
        cog.Attribute("Grid.Column")!.Value.Should().Be(
            (columns.Length - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        columns[^1].Should().Be("Auto");

        if (string.Equals(command, "ResetManualCallCommand", StringComparison.Ordinal))
        {
            item.Attribute("AutomationProperties.Name")!.Value.Should().Be("Reset manual call mode to off");
        }
        else if (string.Equals(command, "ResetInCallFeedbackCommand", StringComparison.Ordinal))
        {
            item.Attribute("AutomationProperties.Name")!.Value.Should().Be("Remove saved in-call feedback override only");
        }
    }

    [Theory]
    [MemberData(nameof(MigratedRefreshes))]
    public void Refresh_is_first_in_its_cog_with_the_original_command_guard_and_accessible_name(
        string command, string settingName, string? guard, string accessibleName)
    {
        var cog = LoadSettings().Descendants().Single(element =>
            string.Equals(AssistantNameXaml.Resolve(element.Attribute("SettingName")?.Value), settingName, StringComparison.Ordinal));
        cog.Name.LocalName.Should().Be(nameof(SettingActionsButton));
        cog.Attribute("IsEnabled")?.Value.Should().Be(guard is null ? null : "{Binding " + guard + "}");
        var item = cog.Descendants().Single(element =>
            string.Equals(element.Attribute("Command")?.Value, "{Binding " + command + "}", StringComparison.Ordinal));
        item.Name.LocalName.Should().Be("MenuItem");
        item.Attribute("Header")!.Value.Should().Be(command is "RefreshProviderProfileCommand" ? "Refresh selected service" : "Refresh");
        item.Attribute("AutomationProperties.Name")!.Value.Should().Be(accessibleName);
        item.Attribute("IsEnabled")?.Value.Should().Be(guard is null ? null : "{Binding " + guard + "}");
        var menu = item.Parent!;
        menu.Elements().First().Should().BeSameAs(item);
        if (menu.Elements().Count(element => element.Name.LocalName is "MenuItem") > 1)
        {
            item.ElementsAfterSelf().First().Name.LocalName.Should().Be("Separator");
        }
        var grid = cog.Parent!;
        grid.Name.LocalName.Should().Be("Grid");
        var columns = grid.Attribute("ColumnDefinitions")!.Value.Split(',');
        cog.Attribute("Grid.Column")!.Value.Should().Be(
            (columns.Length - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        columns[^1].Should().Be("Auto");
    }

    [Fact]
    public void No_refresh_action_remains_as_a_button_on_the_settings_form()
    {
        var buttons = LoadSettingsMarkup().SelectMany(document => document.Descendants())
            .Where(element => element.Name.LocalName is "Button");
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        buttons.Where(element =>
            (element.Attribute("Command")?.Value.StartsWith("{Binding Refresh", StringComparison.Ordinal) ?? false)
            || element.Attribute("Command")?.Value is "{Binding GetManualCallStatusCommand}"
            || (element.Attribute("Content")?.Value.StartsWith("Refresh", StringComparison.Ordinal) ?? false))
            .Select(element => element.Attribute(x + "Name")?.Value)
            .Should().BeEmpty();
        // Readiness re-checks from its page cog; it has no saved setting, so it isn't a migrated setting refresh.
        LoadSettings().Descendants().Count(element => element.Name.LocalName is "MenuItem"
            && element.Attribute("Header")?.Value is "Refresh" or "Refresh selected service").Should().Be(MigratedRefreshes.Count + 1);
    }

    [Fact]
    public void Every_settings_reset_uses_its_cog()
    {
        var elements = LoadSettingsMarkup().SelectMany(document => document.Descendants()).ToArray();
        var bindings = elements.SelectMany(element => element.Attributes())
            .Where(attribute => attribute.Name.LocalName is "Command" or "ResetCommand"
                && attribute.Value.StartsWith("{Binding Reset", StringComparison.Ordinal))
            .ToArray();
        bindings.Should().HaveCount(62);
        bindings.Select(attribute => attribute.Value).Distinct(StringComparer.Ordinal).Should().HaveCount(62);
        bindings.Select(attribute => attribute.Value).Should().NotContain("{Binding ResetMutedOutputFallbackCommand}")
            .And.Contain("{Binding ResetCaptionEmphasisCommand}");
        bindings.Select(attribute => attribute.Value).Should().Contain(
            ["{Binding ResetOrdinaryDeadlineCommand}", "{Binding ResetLogonStartupCommand}",
                "{Binding ResetAutomaticVoiceRepliesCommand}", "{Binding ResetDetailPresentationSettingCommand}",
                "{Binding ResetMarkdownDisplaySettingCommand}", "{Binding ResetEnterSubmitsCommand}"]);
        elements.Count(element =>
            string.Equals(element.Name.LocalName, nameof(SettingActionsButton), StringComparison.Ordinal))
            .Should().Be(79);
        elements.Where(element => element.Name.LocalName is nameof(SettingActionsButton))
            .Select(element => AssistantNameXaml.Resolve(element.Attribute("SettingName")?.Value)).Should().Contain(
                ["Ordinary turn check-in interval", "Conversations working at once",
                    "Quiet hours", "Detailed result offers"]);
        foreach (var binding in bindings)
        {
            var element = binding.Parent!;
            if (string.Equals(element.Name.LocalName, nameof(SettingActionsButton), StringComparison.Ordinal))
            {
                binding.Name.LocalName.Should().Be("ResetCommand");
            }
            else
            {
                element.Name.LocalName.Should().Be("MenuItem");
                element.Ancestors().Should().Contain(ancestor =>
                    string.Equals(ancestor.Name.LocalName, nameof(SettingActionsButton), StringComparison.Ordinal));
            }
        }
        var nativeResets = elements.Where(element =>
            element.Attribute("Click")?.Value.Contains("Reset", StringComparison.Ordinal) == true).ToArray();
        nativeResets.Should().ContainSingle();
        var reset = nativeResets[0];
        reset.Name.LocalName.Should().Be("MenuItem");
        reset.Attribute("Header")!.Value.Should().Be("Use main screen");
        reset.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanSelect}");
        reset.Attribute("AutomationProperties.HelpText")!.Value.Should().Be(
            "Return captions to the main screen. Previous captions are not restored. Other caption settings are unchanged.");
        var owner = reset.Ancestors().Single(element =>
            string.Equals(element.Name.LocalName, nameof(SettingActionsButton), StringComparison.Ordinal));
        owner.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanSelect}");
        owner.Attribute("Grid.Column")!.Value.Should().Be("1");
        elements.Where(element => string.Equals(element.Name.LocalName, "Button", StringComparison.Ordinal)
            && (IsResetLabel(element.Attribute("Content")?.Value)
                || IsResetLabel(element.Attribute("AutomationProperties.Name")?.Value)))
            .Should().BeEmpty();
    }

    [Fact]
    public void Start_choice_reset_keeps_its_command_and_guard_in_a_named_cog()
    {
        var cog = LoadSettings().Descendants().Single(element =>
            AssistantNameXaml.Resolve(element.Attribute("SettingName")?.Value) is "When Kora starts");
        cog.Name.LocalName.Should().Be(nameof(SettingActionsButton));
        cog.Attribute("ResetCommand")!.Value.Should().Be("{Binding ResetStartupPresentationCommand}");
        cog.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanControlStartupPresentation}");
        cog.Attribute("Grid.Column")!.Value.Should().Be("2");
        var grid = cog.Parent!;
        grid.Name.LocalName.Should().Be("Grid");
        grid.Attribute("ColumnDefinitions")!.Value.Should().Be("*,300,Auto");
    }

    [Theory]
    [InlineData("Appearance", 20, 20, 0)]
    [InlineData("Speech & audio", 23, 22, 5)]
    [InlineData("Responses", 10, 9, 5)]
    [InlineData("Sessions", 5, 5, 2)]
    [InlineData("Logging", 2, 2, 2)]
    [InlineData("Calls", 6, 5, 3)]
    [InlineData("Models", 3, 1, 2)]
    [InlineData("Readiness", 1, 0, 1)]
    public async Task Every_tab_has_top_right_cogs_with_live_named_reset_commands(
        string tabName, int expectedCogs, int expectedResets, int expectedRefreshes)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var window = new SettingsWindow(fixture.Main);
            try
            {
                window.Show();
                var tabs = window.FindControl<Kora.Controls.SettingsBrowser>("SettingsTabs")!;
                tabs.SelectedItem = tabs.Items.OfType<Kora.Controls.SettingsPage>().Single(tab =>
                    string.Equals(tab.Header as string, tabName, StringComparison.Ordinal));
                window.UpdateLayout();
                window.GetVisualDescendants().OfType<Button>()
                    .Where(button => button is not SettingActionsButton)
                    .Should().NotContain(button =>
                        IsResetLabel(button.Content as string)
                        || IsResetLabel(AutomationProperties.GetName(button)));
                var cogs = window.GetVisualDescendants().OfType<SettingActionsButton>()
                    .Where(cog => cog.IsEffectivelyVisible).ToArray();
                cogs.Should().HaveCount(expectedCogs);
                var rowOwners = new (string Page, string Id, string Name, AsyncCommand? Reset)[]
                {
                    ("Appearance", "settings.appearance.response-window.always-show", "Response visibility", fixture.Main.ResetResponseAlwaysVisibleCommand),
                    ("Appearance", "settings.appearance.response-window.response-timeout", "Hide responses after", fixture.Main.ResetResponseTimeoutCommand),
                    ("Speech & audio", "settings.speech-audio.input.automatic-listening", "Listen for Kora", fixture.Main.TurnWakeWordOffCommand),
                    ("Speech & audio", "settings.speech-audio.input.voice-routing-times", "Voice routing times", fixture.Main.ResetVoiceRoutingTimesCommand),
                    ("Speech & audio", "settings.speech-audio.input.one-off", "Where one-off questions go", fixture.Main.ResetOneOffDestinationCommand),
                    ("Speech & audio", "settings.speech-audio.input.command-start-wait", "Wait for a command to start", fixture.Main.ResetCommandStartCommand),
                    ("Speech & audio", "settings.speech-audio.input.reply-start-wait", "Wait for a reply to start", fixture.Main.ResetReplyStartCommand),
                    ("Speech & audio", "settings.speech-audio.input.trailing-silence", "Silence that ends speech", fixture.Main.ResetTrailingSilenceCommand),
                    ("Speech & audio", "settings.speech-audio.input.maximum-capture", "Longest speech", fixture.Main.ResetMaximumCaptureCommand),
                    ("Speech & audio", "settings.speech-audio.output.summary-sentences", "Maximum spoken summary sentences", fixture.Main.ResetSummarySentencesCommand),
                    ("Speech & audio", "settings.speech-audio.output.summary-words", "Maximum spoken summary words", fixture.Main.ResetSummaryWordsCommand),
                    ("Responses", "settings.responses.presentation.speech-text", "Speech captions", fixture.Main.ResetSpeechTextCommand),
                    ("Responses", "settings.responses.presentation.speech-text-placement", "Caption position", fixture.Main.ResetCaptionPlacementCommand),
                    ("Responses", "settings.responses.presentation.speech-text-dismissal-delay", "Keep captions after speech", fixture.Main.ResetCaptionDelayCommand),
                    ("Responses", "settings.responses.presentation.speech-text-screen", "Caption screen", null),
                    ("Sessions", "settings.speech-audio.input.enter-submits", "Enter sends the message", fixture.Main.ResetEnterSubmitsCommand),
                    ("Sessions", "settings.speech-audio.input.submission-defaults", "Sending while an answer is running", fixture.Main.ResetPromptSubmissionCommand),
                    ("Sessions", "settings.sessions.retention.inactive-sessions", "Session inactivity retention", fixture.Main.ResetSessionRetentionCommand),
                    ("Models", "settings.providers.default-mode", "AI service preferences", null),
                    ("Models", "settings.providers.profile", "For new chats", null),
                };
                foreach (var row in rowOwners.Where(row => string.Equals(row.Page, tabName, StringComparison.Ordinal)))
                {
                    var cog = cogs.Single(cog => string.Equals(cog.SettingName, row.Name, StringComparison.Ordinal));
                    var owner = cog.GetVisualAncestors().OfType<Control>().First(control => SettingsSearch.GetId(control).Length > 0);
                    SettingsSearch.GetId(owner).Should().Be(row.Id);
                    tabs.ShowFilter(row.Id);
                    tabs.MatchCount.Should().Be(1);
                }
                tabs.Filter = string.Empty;
                tabs.SelectedItem = tabs.Items.OfType<Kora.Controls.SettingsPage>().Single(tab =>
                    string.Equals(tab.Header as string, tabName, StringComparison.Ordinal));
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var resets = 0;
                var refreshes = 0;
                var diagnostics = 0;
                foreach (var cog in cogs)
                {
                    cog.Content.Should().BeOfType<Avalonia.Controls.Shapes.Path>();
                    cog.HorizontalAlignment.Should().Be(HorizontalAlignment.Right);
                    cog.VerticalAlignment.Should().Be(VerticalAlignment.Top);
                    var cogGrid = (Grid)cog.Parent!;
                    var cogTop = cogGrid.Parent is Border { } cogCard && cogCard.Classes.Contains("settings-card")
                        ? cogGrid.Children.Single(control => Grid.GetRow(control) == 1 && Grid.GetColumn(control) == 0
                            && control is StackPanel or TextBlock).Bounds.Top
                        : 0;
                    cog.Bounds.Top.Should().BeApproximately(cogTop, 0.1, "a card's cog sits level with its description; a page heading's cog sits level with the heading");
                    cog.Bounds.Right.Should().BeApproximately(cogGrid.Bounds.Width, 0.1);
                    ControlAutomationPeer.CreatePeerForElement(cog)!.GetName()
                        .Should().Be($"{cog.SettingName} actions");
                    var flyout = (MenuFlyout)cog.Flyout!;
                    if (cog.SettingName is "AI service preferences")
                    { flyout.Items.OfType<MenuItem>().Select(item => item.Header).Should().Equal("Refresh", "Copy Setting ID"); }
                    try
                    {
                        flyout.ShowAt(cog);
                        window.UpdateLayout();
                        var row = rowOwners.SingleOrDefault(row => string.Equals(row.Name, cog.SettingName, StringComparison.Ordinal));
                        if (row.Reset is not null)
                        {
                            flyout.Items.OfType<MenuItem>().Should().ContainSingle(item => ReferenceEquals(item.Command, row.Reset),
                                row.Id + " must use its complete admitted row reset");
                        }
                        foreach (var item in flyout.Items.OfType<MenuItem>())
                        {
                            item.DataContext.Should().BeSameAs(cog.DataContext);
                            if (ReferenceEquals(item.Command, fixture.Main.ResetCaptionEmphasisCommand))
                            {
                                item.IsVisible.Should().BeFalse("there is no legacy emphasis preference to clear");
                                continue;
                            }
                            ControlAutomationPeer.CreatePeerForElement(item)!.GetName().Should().NotBeNullOrWhiteSpace();
                            if (item.Header is "Copy Setting ID")
                            {
                                item.Items.Should().BeEmpty();
                                item.Command.Should().BeOfType<AsyncCommand>();
                                continue;
                            }
                            if (item.Header is "Review pending service change")
                            {
                                cog.SettingName.Should().Be("For new chats");
                                continue;
                            }
                            if (item.Header is "Clear default model for new chats")
                            {
                                cog.SettingName.Should().Be("For new chats");
                                item.IsVisible.Should().BeFalse("there is no default model in this fixture");
                                continue;
                            }
                            if (cog.FindAncestorOfType<CaptionDisplaySelector>() is not null)
                            {
                                item.Command.Should().BeNull();
                                item.Header.Should().Be("Use main screen");
                                item.IsEffectivelyEnabled.Should().Be(cog.IsEffectivelyEnabled);
                            }
                            else
                            {
                                item.Command.Should().NotBeNull();
                                var admitted = cog.IsEffectivelyEnabled && item.Command!.CanExecute(null);
                                if (ReferenceEquals(item.Command, fixture.Main.ResetWindowsSpeechRateCommand))
                                {
                                    admitted &= fixture.Main.CanChangeWindowsSpeechRateNative;
                                }
                                else if (ReferenceEquals(item.Command, fixture.Main.ResetInCallFeedbackCommand))
                                {
                                    admitted &= fixture.Main.CanChangeInCallFeedbackNative;
                                }
                                else if (ReferenceEquals(item.Command, fixture.Main.RemoveWakeWordDataCommand))
                                {
                                    admitted &= fixture.Main.CanRemoveWakeWordData;
                                }
                                else if (ReferenceEquals(item.Command, fixture.Main.TurnWakeWordOffCommand))
                                {
                                    admitted &= fixture.Main.CanChangeWakeWord;
                                }
                                else if (ReferenceEquals(item.Command, fixture.Main.ViewWakeWordDiagnosticsCommand))
                                {
                                    admitted &= fixture.Main.CanViewWakeWordDiagnostics;
                                }
                                else if (ReferenceEquals(item.Command, fixture.Main.RemoveSpeechProviderCommand))
                                {
                                    admitted &= fixture.Main.CanRemoveSpeechProvider;
                                }
                                item.IsEffectivelyEnabled.Should().Be(admitted,
                                    cog.SettingName + " / " + item.Header + " must track its actual command and admission guard");
                            }
                            if (item.Header is "Refresh" or "Refresh selected service") { refreshes++; }
                            else if (item.Header is "Open Windows microphone settings")
                            {
                                item.Command.Should().BeSameAs(fixture.Main.OpenMicrophonePrivacySettingsCommand);
                            }
                            else if (ReferenceEquals(item.Command, fixture.Main.ViewWakeWordDiagnosticsCommand))
                            {
                                item.Header.Should().Be("View diagnostic records");
                                diagnostics++;
                            }
                            else { resets++; }
                        }
                    }
                    finally { flyout.Hide(); }
                }
                resets.Should().Be(expectedResets);
                refreshes.Should().Be(expectedRefreshes);
                diagnostics.Should().Be(string.Equals(tabName, "Speech & audio", StringComparison.Ordinal) ? 1 : 0);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Clicking_speech_voice_cog_opens_its_reset_without_changing_the_voice()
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
                window.Activate();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var cog = window.GetVisualDescendants().OfType<SettingActionsButton>().Single(button =>
                    string.Equals(button.SettingName, "Speech voice", StringComparison.Ordinal));
                cog.BringIntoView();
                window.UpdateLayout();
                var voice = fixture.Main.SelectedVoice;
                var status = fixture.Main.SpeechSettingStatus;
                var point = cog.TranslatePoint(new Point(16, 16), window)
                    ?? throw new InvalidOperationException("The speech voice cog is not attached to its window.");

                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                window.UpdateLayout();

                var flyout = (MenuFlyout)cog.Flyout!;
                flyout.IsOpen.Should().BeTrue();
                var item = flyout.Items.OfType<MenuItem>().Single(option => option.Header is not "Copy Setting ID");
                item.Header.Should().Be("Reset speech voice");
                item.Command.Should().BeSameAs(fixture.Main.ResetSpeechVoiceCommand);
                fixture.Main.SelectedVoice.Should().BeSameAs(voice);
                fixture.Main.SpeechSettingStatus.Should().Be(status);
                flyout.Hide();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task OpeningProvidersAndItsPickerLoadsChoicesWithoutRefreshOrChangingSavedPreferences()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await using var admission = new AudioControlAdmission(fixture.Interactions, fixture.Interactions, new(fixture.Tasks));
            var preferences = new LocalProviderProfilePreferences(fixture);
            var saved = new ProviderProfilePreferences(ProviderService.Unset, []);
            preferences.Save(saved);
            var catalogue = new RefreshCatalogue(fixture.Time, available: true);
            var configuration = new ProviderProfileConfigurationService(preferences, catalogue, admission, fixture.Audit, fixture.Time);
            await fixture.InitializeAsync(null, providerProfileConfiguration: configuration);
            var window = new SettingsWindow(fixture.Main);
            try
            {
                window.Show();
                window.UpdateLayout();
                catalogue.Observations.Should().Be(0, "opening unrelated Settings must not discover providers");
                var tabs = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                tabs.SelectedItem = window.FindControl<SettingsPage>("ProvidersTab");
                await window.View.ProviderChoicesOperation;
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                fixture.Main.ProviderServiceChoices.Should().HaveCount(4);
                fixture.Main.SelectedProviderServiceChoice!.Service.Should().Be(ProviderService.Unset);
                preferences.Load()!.Serialize().Should().Be(saved.Serialize());
                catalogue.Observations.Should().BeGreaterThan(0);
                catalogue.RefreshCount.Should().Be(0);

                var observations = catalogue.Observations;
                var picker = window.FindControl<ModelPickerList>("ProviderModelPicker")!;
                picker.SettingsPresentation.Should().BeTrue();
                fixture.Main.ProviderModelSearch = "Inert";
                fixture.Main.ProviderModelSearch = string.Empty;
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                catalogue.Observations.Should().Be(observations, "browsing locally never observes providers");
                fixture.Main.SelectedProviderServiceChoice!.Service.Should().Be(ProviderService.Unset);
                fixture.Main.ProviderModelGroups.SelectMany(group => group.Rows).Should().NotContain(row => row.IsCurrent);
                fixture.Main.GetProviderModelGroups(fixture.Main.ProviderDisplay, string.Empty).Select(group => group.Service)
                    .Should().BeEquivalentTo([ProviderService.Local, ProviderService.Copilot, ProviderService.Claude]);
                preferences.Load()!.Serialize().Should().Be(saved.Serialize());
                catalogue.RefreshCount.Should().Be(0, "the cog retains a separate forced refresh");
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AccountPublicationRechecksOnlyTheCurrentlyPresentedProvidersPage(bool copilot)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await using var admission = new AudioControlAdmission(fixture.Interactions, fixture.Interactions, new(fixture.Tasks));
            var preferences = new LocalProviderProfilePreferences(fixture);
            var saved = new ProviderProfilePreferences(ProviderService.Unset, []);
            preferences.Save(saved);
            var catalogue = new RefreshCatalogue(fixture.Time, available: true);
            var configuration = new ProviderProfileConfigurationService(preferences, catalogue, admission, fixture.Audit, fixture.Time);
            await fixture.InitializeAsync(null, providerProfileConfiguration: configuration);
            var window = new SettingsWindow(fixture.Main);
            void Publish(bool signedIn)
            {
                if (copilot) { fixture.Main.PublishCopilotAccount(signedIn, signedIn ? "Signed in." : "Signed out."); }
                else { fixture.Main.PublishClaudeAccount(signedIn, signedIn ? "Signed in." : "Signed out."); }
            }
            try
            {
                window.Show();
                window.UpdateLayout();
                Publish(true);
                catalogue.Observations.Should().Be(0);
                var tabs = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                tabs.SelectedItem = window.FindControl<SettingsPage>("ProvidersTab");
                await window.View.ProviderChoicesOperation;
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                var observations = catalogue.Observations;

                Publish(false);
                await window.View.ProviderChoicesOperation;
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                catalogue.Observations.Should().BeGreaterThan(observations);
                observations = catalogue.Observations;
                Publish(true);
                await window.View.ProviderChoicesOperation;
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                catalogue.Observations.Should().BeGreaterThan(observations);

                tabs.SelectedItem = window.FindControl<SettingsPage>("AppearanceTab");
                observations = catalogue.Observations;
                Publish(false);
                catalogue.Observations.Should().Be(observations, "a hidden Providers page must not read an account");
                preferences.Load()!.Serialize().Should().Be(saved.Serialize());
                catalogue.RefreshCount.Should().Be(0);
            }
            finally { window.Close(); }
            var afterClose = catalogue.Observations;
            Publish(true);
            catalogue.Observations.Should().Be(afterClose, "disposing the view removes its account observer");
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Provider_cog_refreshes_the_selected_service_without_saving_and_the_model_choice_applies_when_changed(
        bool available)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await using var admission = new AudioControlAdmission(fixture.Interactions, fixture.Interactions, new(fixture.Tasks));
            var preferences = new LocalProviderProfilePreferences(fixture);
            var original = new ProviderProfileTuple(ProviderService.Claude, new("account"), new(1),
                new("model"), new("effort"), new("window"));
            var local = original with { Service = ProviderService.Local };
            var saved = new ProviderProfilePreferences(ProviderService.Claude, [local, original]);
            preferences.Save(saved);
            var catalogue = new RefreshCatalogue(fixture.Time, available);
            var configuration = new ProviderProfileConfigurationService(preferences, catalogue, admission, fixture.Audit, fixture.Time);
            await fixture.InitializeAsync(null, providerProfileConfiguration: configuration);
            fixture.Main.HostedModelsEnabled = true;
            await fixture.Main.PreferenceUpdate;
            await configuration.RefreshAsync(RequestOrigin.LocalUi, () => fixture.Access.Open, fixture.Token);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            fixture.Main.SelectedProviderServiceChoice = fixture.Main.ProviderServiceChoices.Single(choice =>
                choice.Service == ProviderService.Claude);
            fixture.Main.SelectedProviderProfileModel = fixture.Main.ProviderProfileModels.Single();
            var window = new SettingsWindow(fixture.Main);
            try
            {
                window.Show();
                var tabs = window.FindControl<Kora.Controls.SettingsBrowser>("SettingsTabs")!;
                tabs.SelectedItem = tabs.Items.OfType<Kora.Controls.SettingsPage>().Single(tab => tab.Header is "Models");
                await window.View.ProviderChoicesOperation;
                window.UpdateLayout();
                var cog = window.GetVisualDescendants().OfType<SettingActionsButton>().Single(button =>
                    button.SettingName is "For new chats");
                cog.BringIntoView();
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                var point = cog.TranslatePoint(new Point(16, 16), window)
                    ?? throw new InvalidOperationException("The provider cog is not attached to its window.");
                var hit = window.InputHitTest(point) as Visual
                    ?? throw new InvalidOperationException("The provider cog has no rendered pointer target.");
                hit.GetSelfAndVisualAncestors().Should().Contain(cog);
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                window.UpdateLayout();
                var flyout = (MenuFlyout)cog.Flyout!;
                flyout.IsOpen.Should().BeTrue();
                var items = flyout.Items.OfType<MenuItem>().ToArray();
                items.Select(item => item.Header).Should().Equal("Refresh selected service", "Clear default model for new chats",
                    "Review pending service change", "Copy Setting ID");
                items[^1].Items.Should().BeEmpty();
                items[^1].Command.Should().NotBeNull();
                var refresh = items[0];
                refresh.Command.Should().BeSameAs(fixture.Main.RefreshProviderProfileCommand);
                ControlAutomationPeer.CreatePeerForElement(refresh)!.GetName().Should().Be("Refresh models for the selected service");
                preferences.Load()!.Serialize().Should().Be(saved.Serialize());
                var operation = ((AsyncCommand)refresh.Command!).ExecuteAsync();
                await catalogue.Started.Task;
                catalogue.RefreshedService.Should().Be(ProviderService.Claude);
                fixture.Main.CanChangeProviderProfile.Should().BeFalse();
                cog.IsEffectivelyEnabled.Should().BeFalse();
                refresh.IsEffectivelyEnabled.Should().BeFalse();
                await ((AsyncCommand)refresh.Command!).ExecuteAsync();
                catalogue.RefreshCount.Should().Be(1);
                catalogue.Release.SetResult();
                await operation;
                window.UpdateLayout();
                cog.IsEffectivelyEnabled.Should().BeTrue();
                refresh.IsEffectivelyEnabled.Should().BeTrue();
                preferences.Load()!.Serialize().Should().Be(saved.Serialize());
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                (fixture.Main.SelectedProviderServiceChoice?.Service, fixture.Main.SelectedProviderProfileModel?.Id.Value)
                    .Should().Be((ProviderService.Claude, available ? "model" : null),
                        "the page keeps the refreshed selected service and shows its saved choice while that service still offers it");
                fixture.Main.CanConfirmProviderField.Should().BeFalse();
                fixture.Main.ResponseTitle.Should().NotBe("App provider configuration only.", "the page shows the refreshed state, not a raw JSON card");
                flyout.Hide();
                fixture.Main.SelectedProviderServiceChoice = fixture.Main.ProviderServiceChoices.Single(choice =>
                    choice.Service == ProviderService.Claude);
                if (!available)
                {
                    fixture.Main.ProviderProfileModels.Should().BeEmpty();
                    fixture.Main.ProviderSelectedServiceStatus.Should().Contain("Claude has no models available right now");
                    fixture.Main.CanReviewProviderModel.Should().BeFalse();
                    return;
                }

                fixture.Main.ProviderProfileModels.Select(model => model.Id.Value).Should().Equal("model", "model-next");
                fixture.Main.SelectedProviderProfileModel = fixture.Main.ProviderProfileModels.Single(model => model.Id.Value is "model-next");
                // Picking a row in the shared model picker selects it, then applies the profile like this command.
                window.FindControl<Expander>("DefaultModelChooser")!.IsExpanded = true;
                window.UpdateLayout();
                window.GetVisualDescendants().OfType<ModelPickerList>().Single(picker =>
                    string.Equals(AutomationProperties.GetName(picker), "Models for new chats", StringComparison.Ordinal))
                    .IsEffectivelyEnabled.Should().BeTrue();
                await fixture.Main.ApplyProviderProfileCommand.ExecuteAsync();
                preferences.Load()!.Serialize().Should().Be(saved.Serialize(), "the new model's options are not chosen yet");
                fixture.Main.SelectedProviderReasoning = fixture.Main.ProviderReasoningChoices.Single(option => option.Id.Value is "effort");
                fixture.Main.SelectedProviderContext = fixture.Main.ProviderContextChoices.Single(option => option.Id.Value is "window");
                fixture.Main.CanSaveProviderProfile.Should().BeTrue();
                await fixture.Main.ApplyProviderProfileCommand.ExecuteAsync();
                preferences.Load()!.Service.Should().Be(ProviderService.Claude, "the service shown is the one the profile is saved for");
                preferences.Load()!.For(ProviderService.Local).Should().Be(local);
                var savedClaude = preferences.Load()!.For(ProviderService.Claude)!;
                ProviderProfileRules.SameChoice(savedClaude, original with { Model = new("model-next") }).Should().BeTrue();
                savedClaude.ModelBinding.Should().Be(TestModelBindings.For("model-next"));
                fixture.Main.ResponseTitle.Should().NotBe("App provider configuration only.");
                fixture.Main.ProviderServiceChoices.Should().NotBeEmpty("the page keeps its lists after a save");
            }
            finally
            {
                catalogue.Release.TrySetResult();
                window.Close();
            }
        });
    }

    [Fact]
    public async Task LeavingModelsDuringNamedRefreshRetiresItsAdmissionWithoutSavingOrPublishingNewChoices()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await using var admission = new AudioControlAdmission(fixture.Interactions, fixture.Interactions, new(fixture.Tasks));
            var preferences = new LocalProviderProfilePreferences(fixture);
            var saved = new ProviderProfilePreferences(ProviderService.Local, []);
            preferences.Save(saved);
            var catalogue = new RefreshCatalogue(fixture.Time, available: true, retireDuringRefresh: true);
            var configuration = new ProviderProfileConfigurationService(preferences, catalogue, admission, fixture.Audit, fixture.Time);
            await fixture.InitializeAsync(null, providerProfileConfiguration: configuration);
            fixture.Main.HostedModelsEnabled = true;
            await fixture.Main.PreferenceUpdate;
            var window = new SettingsWindow(fixture.Main);
            try
            {
                window.Show();
                window.Activate();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                browser.ShowGroup(window.FindControl<SettingsPage>("ProvidersTab")!, "Claude");
                await window.View.ProviderChoicesOperation;
                window.UpdateLayout();
                var refresh = window.FindControl<MenuItem>("RefreshClaude")!;
                var operation = ((AsyncCommand)refresh.Command!).ExecuteAsync();
                await catalogue.Started.Task.WaitAsync(fixture.Token);
                catalogue.RefreshedService.Should().Be(ProviderService.Claude);
                browser.SelectedItem = window.FindControl<SettingsPage>("AppearanceTab");
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                catalogue.Release.SetResult();
                await operation;
                preferences.Load()!.Serialize().Should().Be(saved.Serialize());
                fixture.Main.ProviderModelGroups.SelectMany(group => group.Rows).Should().NotContain(row =>
                    row.Model != null && string.Equals(row.Model.Id.Value, "model-next", StringComparison.Ordinal));
                fixture.Main.CanChangeProviderProfile.Should().BeTrue();
            }
            finally { window.Close(); }
        });
    }

    private sealed class RefreshCatalogue(TimeProvider time, bool available, bool retireDuringRefresh = false) : IProviderCapabilityCatalogue, IProviderCapabilityRefresh
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ProviderService? RefreshedService { get; private set; }
        public int RefreshCount { get; private set; }
        public int Observations { get; private set; }

        public Task<ProviderCatalogueObservation> ObserveAsync(CancellationToken cancellationToken)
        {
            Observations++;
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Observe(refreshed: RefreshCount > 0 && Release.Task.IsCompleted));
        }

        public async Task<ProviderCatalogueObservation> RefreshAsync(ProviderService service, Func<bool> admitted, CancellationToken token)
        {
            RefreshCount++;
            RefreshedService = service;
            admitted().Should().BeTrue();
            Started.SetResult();
            await Release.Task.WaitAsync(token);
            admitted().Should().Be(!retireDuringRefresh);
            return Observe(refreshed: true);
        }

        private ProviderCatalogueObservation Observe(bool refreshed) =>
            new(LocalProviderInstallation.Installed, Enum.GetValues<ProviderService>()
                .Where(service => service != ProviderService.Unset).Select(service =>
                {
                    var current = service is ProviderService.Local
                        || service is ProviderService.Claude && (!refreshed || available);
                    string[] ids = refreshed && service is ProviderService.Claude ? ["model", "model-next"] : ["model"];
                    return new ProviderCapabilityCatalogue(service,
                        current ? ProviderCatalogueStatus.Current : ProviderCatalogueStatus.Unavailable,
                        current ? new("account") : null, new(1), time.GetUtcNow().AddMinutes(-1), time.GetUtcNow().AddMinutes(10),
                        !current ? [] : ids.Select((id, index) => new ProviderCatalogueModel(new(id), "Inert fake model",
                            new(service is ProviderService.Local ? ModelProviderIdentity.Ollama : ModelProviderIdentity.Claude,
                                new(new Guid(index + 1, 0, 0, new byte[8])), new(1)),
                            [new(new("effort"), "Exact effort", false)],
                            [new(new("window"), "Exact window", false, 4096)], TestModelBindings.For(id))).ToArray());
                }).ToArray());
    }

    private static XDocument LoadSettings() =>
        XDocument.Load(Path.Combine(FindSettingsDirectory(), "SettingsView.axaml"));

    private static string FindSettingsDirectory()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Kora.slnx")))
        {
            root = root.Parent;
        }
        return Path.Combine(
            root?.FullName ?? throw new InvalidOperationException("The repository source root is unavailable."),
            "src", "Kora");
    }

    private static IReadOnlyList<XDocument> LoadSettingsMarkup()
    {
        var directory = FindSettingsDirectory();
        var documents = new List<XDocument> { LoadSettings() };
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < documents.Count; index++)
        {
            foreach (var element in documents[index].Descendants())
            {
                var ns = element.Name.NamespaceName;
                if (element.Name.LocalName.Contains('.', StringComparison.Ordinal)
                    || !(string.Equals(ns, "using:Kora", StringComparison.Ordinal)
                        || ns.StartsWith("using:Kora.", StringComparison.Ordinal)))
                {
                    continue;
                }
                var folder = ns["using:Kora".Length..].TrimStart('.')
                    .Replace('.', Path.DirectorySeparatorChar);
                var path = Path.Combine(directory, folder, element.Name.LocalName + ".axaml");
                if (File.Exists(path) && visited.Add(path))
                {
                    documents.Add(XDocument.Load(path));
                }
            }
        }
        return documents;
    }

    private static bool IsResetLabel(string? text) =>
        text is not null && (text.StartsWith("Reset ", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "Reset", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "Use main screen", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "Use system default speaker", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "Turn captions off", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "Clear model settings for this service", StringComparison.OrdinalIgnoreCase));
}
