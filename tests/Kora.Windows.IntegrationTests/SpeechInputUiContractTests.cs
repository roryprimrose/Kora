using System.Xml.Linq;
using AwesomeAssertions;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Kora.Application.Configuration;
using Kora.Application.Voice;
using Kora.Controls;
using Kora.Core.Voice;
using Kora.NativeUxFixture;
using Kora.Windows.Audio;
using Kora.Windows.IntegrationTests.Dependencies;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SpeechInputUiContractTests
{
    [Fact]
    public async Task ProviderDropdownDisablesOnDeviceChoiceWithoutChangingSavedInputOrWake()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var fixture = new NativeUxFixtureSession(Environment.CurrentDirectory, syntheticVoice: true);
            await using var admission = new AudioControlAdmission(fixture.Interactions, fixture.Interactions, new(fixture.Tasks));
            var store = new WindowsOllamaModelSourceTests.MemoryPreferences();
            var preferences = new LocalSpeechInputPreferences(store);
            await using var runtime = new WindowsVoiceRecognitionService(NullLogger<WindowsVoiceRecognitionService>.Instance);
            await using var configuration = new SpeechInputConfigurationService(preferences, runtime, admission, fixture.Audit,
                NullLogger<SpeechInputConfigurationService>.Instance);
            await fixture.InitializeAsync(null, speechInputConfiguration: configuration);
            var owner = new Window { Width = 1040, Height = 900 };
            using var controller = new SettingsWindowController(fixture.Main, NullLogger<SettingsWindowController>.Instance);
            controller.BindWorkbench(() => owner, view => { owner.Content = view; owner.Show(); });
            try
            {
                fixture.Main.ShowSettings();
                HeadlessSession.SetActivation(owner, true);
                var view = controller.CurrentView!;
                var browser = view.FindControl<SettingsBrowser>("SettingsTabs")!;
                browser.ShowGroup(view.FindControl<SettingsPage>("SpeechAudioTab")!, "Input");
                Dispatcher.UIThread.RunJobs();
                owner.UpdateLayout();
                var picker = view.FindControl<ComboBox>("SpeechInputProviderChoice")!;
                picker.IsEffectivelyVisible.Should().BeTrue();
                picker.IsEffectivelyEnabled.Should().BeTrue();
                picker.SelectedIndex.Should().Be(0);
                picker.Items.Should().HaveCount(2);
                picker.Focus().Should().BeTrue();
                picker.IsDropDownOpen = true;
                Dispatcher.UIThread.RunJobs();
                owner.UpdateLayout();
                picker.ContainerFromIndex(0)!.IsEnabled.Should().BeTrue();
                picker.ContainerFromIndex(1)!.IsEnabled.Should().BeFalse();
                owner.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                owner.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                Dispatcher.UIThread.RunJobs();
                picker.SelectedIndex.Should().Be(0);
                fixture.Main.SelectedSpeechInputProviderChoice!.Provider.Should().Be(SpeechInputProvider.WindowsSystemSpeech);
                configuration.Get().Desired.Should().Be(SpeechInputSelection.Default);
                configuration.Get().Effective!.Selection.Should().Be(SpeechInputSelection.Default);
                preferences.Load().Should().BeNull();
                fixture.Main.HasSpeechInputReview.Should().BeFalse();
                fixture.Main.IsWakeWordOn.Should().BeFalse();
                fixture.Voice.StartCalls.Should().Be(0);
                runtime.IsCaptureQuiescent.Should().BeTrue();
            }
            finally { owner.Close(); }
        });
    }

    [Fact]
    public void ProviderChoiceAndWakeCheckboxUseSeparateExistingApplyRoutes()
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
        var picker = controls.Single(control => string.Equals(control.Attribute("SelectedItem")?.Value,
            "{Binding SelectedSpeechInputProviderChoice}", StringComparison.Ordinal));
        picker.Name.LocalName.Should().Be("ComboBox");
        picker.Attributes().Single(attribute => attribute.Name.LocalName is "SettingApply.Command")
            .Value.Should().Be("{Binding ApplySpeechInputProviderCommand}");
        controls.SelectMany(control => control.Attributes()).Should().NotContain(attribute =>
            attribute.Value.Contains("SaveSpeechInputCommand", StringComparison.Ordinal)
            || attribute.Value.Contains("ConfirmSpeechInputCommand", StringComparison.Ordinal)
            || attribute.Value.Contains("CancelSpeechInputCommand", StringComparison.Ordinal));
        var program = File.ReadAllText(Path.Combine(root, "src", "Kora", "Program.cs"));
        program.Should().Contain("VoiceInputComposition.Configure(services)").And.Contain("services.AddSingleton<SpeechInputConfigurationService>()");
        var lifetime = File.ReadAllText(Path.Combine(root, "src", "Kora", "SettingsWindowController.cs"));
        lifetime.Should().Contain("BindSpeechInputNativeLifetime");
    }
}
