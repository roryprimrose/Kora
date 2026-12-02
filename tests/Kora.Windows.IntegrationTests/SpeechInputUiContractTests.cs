using System.Xml.Linq;
using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed class SpeechInputUiContractTests
{
    [Fact]
    public void WakeWordCheckboxIsTheOnlySpeechInputControlAndAppliesWhenChanged()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md"))) { directory = directory.Parent; }
        var root = directory?.FullName ?? throw new InvalidOperationException("Source root unavailable.");
        var controls = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml")).Descendants().ToArray();
        var toggle = controls.Single(control => string.Equals(control.Attribute("IsChecked")?.Value,
            "{Binding IsWakeWordOn, Mode=OneWay}", StringComparison.Ordinal));
        toggle.Name.LocalName.Should().Be("CheckBox");
        toggle.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeWakeWord}");
        toggle.Attributes().Single(attribute => attribute.Name.LocalName is "SettingApply.OnCommand")
            .Value.Should().Be("{Binding TurnWakeWordOnCommand}");
        toggle.Attributes().Single(attribute => attribute.Name.LocalName is "SettingApply.OffCommand")
            .Value.Should().Be("{Binding TurnWakeWordOffCommand}");
        var remove = controls.Single(control => string.Equals(control.Attribute("Command")?.Value,
            "{Binding RemoveWakeWordDataCommand}", StringComparison.Ordinal));
        remove.Name.LocalName.Should().Be("MenuItem");
        remove.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanRemoveWakeWordData}");
        controls.SelectMany(control => control.Attributes()).Should().NotContain(attribute =>
            attribute.Value.Contains("SelectedSpeechInput", StringComparison.Ordinal)
            || attribute.Value.Contains("SaveSpeechInputCommand", StringComparison.Ordinal)
            || attribute.Value.Contains("ConfirmSpeechInputCommand", StringComparison.Ordinal)
            || attribute.Value.Contains("CancelSpeechInputCommand", StringComparison.Ordinal));
        var program = File.ReadAllText(Path.Combine(root, "src", "Kora", "Program.cs"));
        program.Should().Contain("VoiceInputComposition.Configure(services)").And.Contain("services.AddSingleton<SpeechInputConfigurationService>()");
        var lifetime = File.ReadAllText(Path.Combine(root, "src", "Kora", "SettingsWindowController.cs"));
        lifetime.Should().Contain("BindSpeechInputNativeLifetime");
    }
}
