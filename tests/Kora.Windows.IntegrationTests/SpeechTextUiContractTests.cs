using System.Xml.Linq;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Commands;
using Kora.Core.Voice;
using Kora.NativeUxFixture;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SpeechTextUiContractTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Caption_selector_offers_working_modes_and_allows_explicit_legacy_recovery(bool legacy)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var fixture = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await fixture.InitializeAsync();
            var preferences = new LocalSpeechTextPreferences(fixture);
            if (legacy)
            {
                preferences.Save(SpeechTextMode.CurrentSentence);
                preferences.SaveOptions(new(SpeechCaptionPlacement.TopLeft, 1, true));
            }
            await fixture.Main.RefreshSpeechTextCommand.ExecuteAsync();
            var window = new SettingsWindow(fixture.Main);
            try
            {
                window.Show();
                window.View.ShowFilter(SpeechTextCommand.OptionId);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var selector = window.GetVisualDescendants().OfType<ComboBox>().Single(
                    control => string.Equals(AutomationProperties.GetName(control), "Speech caption mode", StringComparison.Ordinal));
                selector.ItemCount.Should().Be(2);
                if (legacy)
                {
                    selector.SelectedItem.Should().BeNull();
                    fixture.Main.SpeechTextConfigurationStatus.Should().Contain("Sentence captions are saved but unavailable.")
                        .And.Contain("Clear saved word emphasis");
                }
                else { selector.SelectionBoxItem!.ToString().Should().Be("Show spoken words"); }
                selector.IsDropDownOpen = true;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                for (var index = 0; index < selector.ItemCount; index++)
                {
                    var item = selector.ContainerFromIndex(index)!;
                    ControlAutomationPeer.CreatePeerForElement(item)!.GetName().Should()
                        .Be(index == 0 ? "Off" : "Show spoken words");
                }
                selector.IsDropDownOpen = false;
                var cog = window.GetVisualDescendants().OfType<Kora.Controls.SettingActionsButton>()
                    .Single(button => string.Equals(button.SettingName, "Speech captions", StringComparison.Ordinal));
                var menu = (MenuFlyout)cog.Flyout!;
                menu.ShowAt(cog);
                Dispatcher.UIThread.RunJobs();
                var reset = menu.Items.OfType<MenuItem>().Single(item => item.Header is "Clear saved word emphasis");
                reset.IsVisible.Should().Be(legacy);
                if (legacy)
                {
                    reset.Command.Should().BeSameAs(fixture.Main.ResetCaptionEmphasisCommand);
                    await fixture.Main.ResetCaptionEmphasisCommand.ExecuteAsync();
                    Dispatcher.UIThread.RunJobs();
                    reset.IsVisible.Should().BeFalse();
                    preferences.LoadOptions().Should().Be(new SpeechCaptionOptions(SpeechCaptionPlacement.TopLeft, 1));
                    preferences.Load().Should().Be(SpeechTextMode.CurrentSentence);
                }
                menu.Hide();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void Natural_sentence_and_number_word_delay_share_exact_native_choices_and_recognition_vocabulary()
    {
        var sentence = SpeechTextCommand.Parse("Kora, show the current sentence", "Kora")!;
        sentence.Operation.Should().Be(AppearanceCommandOperation.Set);
        sentence.Value.Should().Be(SpeechTextMode.CurrentSentence);
        sentence.Should().Be(SpeechTextCommand.Parse("set settings.responses.presentation.speech-text to CurrentSentence", "Kora"));
        foreach (var phrase in new[] { "keep speech text visible for ten seconds",
            "keep speech text visible for twenty-one seconds", "keep speech text visible for twenty one seconds" })
        {
            var command = SpeechTextCommand.Parse("Kora, " + phrase, "Kora")!;
            command.CaptionOption.Should().Be(SpeechCaptionOption.DismissalDelay);
            command.CaptionValue.Should().Be(new SpeechCaptionValue.Delay(phrase.Contains("ten", StringComparison.Ordinal) ? 10 : 21));
            SpeechTextCommand.FixedPhrases.Should().Contain(phrase);
        }
        SpeechTextCommand.FixedPhrases.Should().Contain("show the current sentence");
    }

    [Fact]
    public void Caption_is_native_selectable_nonactivating_and_settings_use_exact_choices_without_auto_speech()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md"))) { directory = directory.Parent; }
        var root = directory?.FullName ?? throw new InvalidOperationException("Source root unavailable.");
        var caption = XDocument.Load(Path.Combine(root, "src", "Kora", "SpeechCaptionWindow.axaml"));
        caption.Root!.Attribute("ShowActivated")!.Value.Should().Be("False");
        caption.Root.Attribute("ShowInTaskbar")!.Value.Should().Be("False");
        var text = caption.Descendants().Single(node => node.Name.LocalName is "TextBox");
        text.Attribute("Text").Should().BeNull("only the revalidating controller may publish caption content");
        text.Attribute(XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Name")!
            .Value.Should().Be("CaptionText");
        text.Attribute("IsReadOnly")!.Value.Should().Be("True");
        text.Attribute("AutomationProperties.Name")!.Value.Should().Be("Current spoken utterance");
        caption.Descendants().Single(node => node.Name.LocalName is "Button")
            .Attribute("Command")!.Value.Should().Be("{Binding ToggleSpeechCaptionPinCommand}");
        var settings = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml")).Descendants().ToArray();
        settings.Single(node => string.Equals(node.Attribute("SelectedItem")?.Value, "{Binding SelectedSpeechTextChoice}", StringComparison.Ordinal))
            .Attribute("ItemsSource")!.Value.Should().Be("{Binding SpeechTextChoices}");
        foreach (var (selected, apply) in new[]
        {
            ("SelectedSpeechTextChoice", "SaveSpeechTextCommand"),
            ("SelectedCaptionPlacementChoice", "SaveCaptionPlacementCommand"),
        })
        {
            var selector = settings.Single(node => string.Equals(node.Attribute("SelectedItem")?.Value, "{Binding " + selected + "}", StringComparison.Ordinal));
            selector.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeSpeechText}");
            selector.Attributes().Single(attribute => string.Equals(attribute.Name.LocalName, "SettingApply.Command", StringComparison.Ordinal))
                .Value.Should().Be("{Binding " + apply + "}");
        }
        foreach (var command in new[] { "RefreshSpeechTextCommand", "ResetSpeechTextCommand", "ResetCaptionEmphasisCommand" })
        {
            settings.Single(node => string.Equals(node.Attribute("Command")?.Value, "{Binding " + command + "}", StringComparison.Ordinal))
                .Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeSpeechText}");
        }
        foreach (var command in new[] { "ResetCaptionPlacementCommand", "ResetCaptionDelayCommand" })
        {
            settings.Single(node => string.Equals(node.Attribute("ResetCommand")?.Value, "{Binding " + command + "}", StringComparison.Ordinal))
                .Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeSpeechText}");
        }
        settings.Single(node => string.Equals(node.Attribute("Value")?.Value, "{Binding CaptionRowDelaySeconds}", StringComparison.Ordinal))
            .Attribute("ApplyCommand")!.Value.Should().Be("{Binding SaveCaptionDelayCommand}");
    }
}
