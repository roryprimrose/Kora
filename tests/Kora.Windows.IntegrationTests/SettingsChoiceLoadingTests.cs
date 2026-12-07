using System.Reflection;

using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.LogicalTree;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.NativeUxFixture;
using Kora.Application.Configuration;
using Kora.Application.Voice;
using Kora.Core.Communication;
using Kora.Core.Voice;
using Kora.Controls;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SettingsChoiceLoadingTests
{
    [Fact]
    public async Task Showing_settings_loads_caption_choices_and_shows_saved_mode_and_placement()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await f.InitializeAsync();
            f.Main.SpeechTextChoices.Should().BeEmpty();
            f.Main.SpeechCaptionOptionChoices.Should().BeEmpty();
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            f.Main.ShowSettings();
            var view = controller.CurrentView!;
            view.ShowSection(Kora.Application.Presentation.SettingsSection.Responses);
            var mode = Choice(view, "Speech caption mode");
            var placement = Choice(view, "Speech caption option value");
            await WaitForChoicesAsync(mode, placement);

            mode.ItemCount.Should().Be(f.Main.SpeechTextChoices.Count).And.BePositive();
            mode.SelectedItem.Should().NotBeNull().And.BeSameAs(f.Main.SelectedSpeechTextChoice);
            f.Main.SelectedSpeechTextChoice!.Mode.Should().Be(SpeechTextMode.CurrentUtterance);
            placement.ItemCount.Should().Be(f.Main.SpeechCaptionOptionChoices.Count).And.BePositive();
            placement.SelectedItem.Should().NotBeNull().And.BeSameAs(f.Main.SelectedSpeechCaptionChoice);
            f.Main.SelectedSpeechCaptionChoice!.CaptionValue.Should().Be(new SpeechCaptionValue.Placement(SpeechCaptionPlacement.TopLeft));
            mode.IsDropDownOpen.Should().BeFalse();
            placement.IsDropDownOpen.Should().BeFalse();
        });
    }

    [Fact]
    public async Task Showing_settings_loads_in_call_feedback_choices_and_shows_saved_mode()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await using var admission = new AudioControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var preferences = new LocalInCallFeedbackPreferences(f);
            preferences.Save(InCallFeedbackMode.Both);
            var configuration = new InCallFeedbackConfigurationService(preferences, admission, f.Audit,
                f.SilentSpeech!, NullLogger<InCallFeedbackConfigurationService>.Instance);
            await f.InitializeAsync(null, inCallFeedbackConfiguration: configuration);
            f.Main.InCallFeedbackChoices.Should().BeEmpty();
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            f.Main.ShowSettings();
            var view = controller.CurrentView!;
            view.ShowSection(Kora.Application.Presentation.SettingsSection.Calls);
            var choice = Choice(view, "Response mode during calls");
            await WaitForChoicesAsync(choice);

            choice.ItemCount.Should().Be(f.Main.InCallFeedbackChoices.Count).And.BePositive();
            choice.SelectedItem.Should().NotBeNull().And.BeSameAs(f.Main.SelectedInCallFeedbackChoice);
            f.Main.SelectedInCallFeedbackChoice!.Mode.Should().Be(InCallFeedbackMode.Both);
            choice.IsDropDownOpen.Should().BeFalse();
        });
    }

    [Theory]
    [InlineData("settings.appearance.theme-and-reading.theme")]
    [InlineData("settings.responses.presentation.speech-text")]
    [InlineData("settings.calls.output.feedback-mode")]
    public async Task Settings_cards_keep_text_and_controls_readable_when_the_workbench_narrows(string id)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory);
            await f.InitializeAsync();
            var owner = new Window { Width = 1040, Height = 760 };
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            controller.BindWorkbench(() => owner, view => { owner.Content = view; owner.Show(); });
            try
            {
                f.Main.ShowSettings();
                var view = controller.CurrentView!;
                view.ShowFilter(id);
                var card = view.GetLogicalDescendants().OfType<Border>()
                    .Single(control => SettingsSearch.GetId(control).Split(' ').Contains(id));
                var grid = (Grid)card.Child!;
                var title = grid.Children.OfType<TextBlock>().Single(control => control.Classes.Contains("settings-title"));
                var description = grid.Children.Single(control => Grid.GetColumn(control) == 0 && Grid.GetRow(control) == 1);
                var input = grid.Children.Single(control => Grid.GetColumn(control) == 1);
                var cog = grid.Children.OfType<SettingActionsButton>().Single();
                var originalInputRow = Grid.GetRow(input);
                owner.UpdateLayout();
                input.Bounds.Width.Should().Be(300);
                var normalTitleWidth = title.Bounds.Width;
                var normalDescriptionWidth = description.Bounds.Width;

                owner.Width = 560;
                Dispatcher.UIThread.RunJobs();
                owner.UpdateLayout();
                title.Bounds.Width.Should().BeGreaterThanOrEqualTo(280);
                description.Bounds.Width.Should().BeGreaterThanOrEqualTo(280);
                input.Bounds.Top.Should().BeGreaterThanOrEqualTo(description.Bounds.Bottom);
                foreach (var control in new Control[] { title, description, input, cog })
                {
                    control.Bounds.Left.Should().BeGreaterThanOrEqualTo(0);
                    control.Bounds.Right.Should().BeLessThanOrEqualTo(grid.Bounds.Width);
                    control.Bounds.Bottom.Should().BeLessThanOrEqualTo(grid.Bounds.Height);
                }
                input.Bounds.Intersects(cog.Bounds).Should().BeFalse();
                AutomationProperties.GetName(Choice(view, id is "settings.appearance.theme-and-reading.theme" ? "Application theme"
                    : id is "settings.responses.presentation.speech-text" ? "Speech caption mode" : "Response mode during calls"))
                    .Should().NotBeNullOrWhiteSpace();

                owner.Width = 1040;
                Dispatcher.UIThread.RunJobs();
                owner.UpdateLayout();
                grid.ColumnDefinitions[1].Width.Value.Should().Be(300,
                    $"the restored card width is {grid.Bounds.Width} and browser width is {view.Bounds.Width}");
                input.Bounds.Width.Should().Be(300);
                Grid.GetRow(input).Should().Be(originalInputRow);
                title.Bounds.Width.Should().Be(normalTitleWidth);
                description.Bounds.Width.Should().Be(normalDescriptionWidth);
            }
            finally { owner.Close(); }
        });
    }

    private static ComboBox Choice(SettingsView view, string name) => view.GetLogicalDescendants()
        .OfType<ComboBox>().Single(control => string.Equals(AutomationProperties.GetName(control), name, StringComparison.Ordinal));

    private static async Task WaitForChoicesAsync(params ComboBox[] choices)
    {
        for (var attempt = 0; attempt < 500 && choices.Any(choice => choice.SelectedItem is null); attempt++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public async Task Showing_settings_loads_speaker_and_response_mode_choices_and_shows_the_saved_choice()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Environment.CurrentDirectory);
            await f.InitializeAsync(null, enableOutputChoices: true);
            f.Main.OutputDeviceChoices.Should().BeEmpty("startup only observes the speakers");
            f.Main.ResponseModeChoices.Should().BeEmpty();
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            f.Main.ShowSettings();
            var window = (SettingsWindow)typeof(SettingsWindowController)
                .GetField("window", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(controller)!;
            var speaker = window.FindControl<ComboBox>("SpeakerChoice")!;
            var responseMode = window.FindControl<ComboBox>("ResponseModeChoice")!;

            // Showing Settings starts the loads as local UI requests; they finish asynchronously.
            for (var attempt = 0; attempt < 500 && (speaker.SelectedItem is null || responseMode.SelectedItem is null); attempt++)
            {
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(10);
            }
            Dispatcher.UIThread.RunJobs();

            f.Main.OutputDeviceChoices.Should().NotBeEmpty("showing Settings loads the speakers without Refresh");
            speaker.ItemCount.Should().Be(f.Main.OutputDeviceChoices.Count);
            speaker.SelectedItem.Should().NotBeNull("the closed dropdown shows the saved speaker, not its placeholder")
                .And.BeSameAs(f.Main.SelectedOutputChoice);
            f.Main.SelectedOutputChoice!.Device.IsSystemDefault.Should().BeTrue();
            responseMode.ItemCount.Should().Be(f.Main.ResponseModeChoices.Count).And.BePositive();
            responseMode.SelectedItem.Should().NotBeNull("the closed dropdown shows the saved response mode")
                .And.BeSameAs(f.Main.SelectedResponseModeChoice);
        });
    }
}
