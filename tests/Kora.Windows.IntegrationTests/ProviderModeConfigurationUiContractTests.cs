using System.Xml.Linq;
using AwesomeAssertions;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class ProviderModeConfigurationUiContractTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(ModelProviderMode.HostedPreferred)]
    public async Task ProvidersPageAutomaticallyIssuesModeChoicesAndRepreparesAfterATypedSaveOnlyWhileVisible(ModelProviderMode? saved)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await using var admission = new AudioControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var preferences = new ModePreferences { Value = saved };
            var configuration = new ProviderModeConfigurationService(preferences, admission, f.Audit);
            await f.InitializeAsync(null, providerModeConfiguration: configuration);
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                window.Activate();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                f.Main.ProviderModeChoices.Should().BeEmpty();
                f.Main.PropertyChanged += (_, args) =>
                {
                    if (string.Equals(args.PropertyName, nameof(f.Main.SelectedProviderModeChoice), StringComparison.Ordinal) && f.Main.SelectedProviderModeChoice is { } choice)
                    { f.Main.ProviderModeChoices.Should().Contain(choice, "items are published before their selection"); }
                };
                window.View.ShowFilter("settings.providers");
                await window.View.ProviderChoicesOperation;
                Dispatcher.UIThread.RunJobs();
                var selector = window.GetLogicalDescendants().OfType<ComboBox>().Single(control =>
                    string.Equals(Avalonia.Automation.AutomationProperties.GetName(control), "AI service mode for new sessions", StringComparison.Ordinal));
                selector.ItemCount.Should().Be(3, f.Main.ProviderModeConfigurationStatus + " / " + f.Main.Transcript);
                f.Main.SelectedProviderModeChoice!.Mode.Should().Be(saved ?? ModelProviderModePreference.Default);
                preferences.Writes.Should().Be(0);
                var retired = f.Main.SelectedProviderModeChoice;

                await f.Main.ExecuteProviderModeCommandAsync(new(AppearanceCommandOperation.Set, ModelProviderMode.LocalFirst),
                    SecurityAuditInitiator.TypedCommand, cancellationToken: f.Token);
                Dispatcher.UIThread.RunJobs();
                await window.View.ProviderModeChoicesOperation;
                Dispatcher.UIThread.RunJobs();
                selector.ItemCount.Should().Be(3);
                f.Main.SelectedProviderModeChoice!.Mode.Should().Be(ModelProviderMode.LocalFirst);
                f.Main.SelectedProviderModeChoice.Should().NotBeSameAs(retired);
                preferences.Writes.Should().Be(1);

                var previousPresentation = f.Main.SelectedProviderModeChoice;
                window.View.ShowSection(Kora.Application.Presentation.SettingsSection.Appearance);
                window.View.ShowFilter("settings.providers");
                await window.View.ProviderChoicesOperation;
                Dispatcher.UIThread.RunJobs();
                f.Main.SelectedProviderModeChoice.Should().NotBeSameAs(previousPresentation,
                    "reopening the page must replace choices bound to the retired native presentation");
                f.Main.SelectedProviderModeChoice!.Mode.Should().Be(ModelProviderMode.LocalFirst);
                preferences.Writes.Should().Be(1);
                window.View.ShowSection(Kora.Application.Presentation.SettingsSection.Appearance);
                await f.Main.ExecuteProviderModeCommandAsync(new(AppearanceCommandOperation.Set, ModelProviderMode.HostedPreferred),
                    SecurityAuditInitiator.TypedCommand, cancellationToken: f.Token);
                Dispatcher.UIThread.RunJobs();
                f.Main.ProviderModeChoices.Should().BeEmpty("a hidden view cannot issue native choices");
                preferences.Writes.Should().Be(2);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task UnconfirmedModePreferencesStayUnavailableWithoutAnAutomaticPreparationLoop()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await using var admission = new AudioControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var preferences = new ModePreferences { Unconfirmed = true };
            var configuration = new ProviderModeConfigurationService(preferences, admission, f.Audit);
            await f.InitializeAsync(null, providerModeConfiguration: configuration);
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                window.Activate();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                window.View.ShowFilter("settings.providers");
                await window.View.ProviderChoicesOperation;
                Dispatcher.UIThread.RunJobs();
                var reads = preferences.Reads;
                Dispatcher.UIThread.RunJobs();
                preferences.Reads.Should().Be(reads);
                configuration.Get().Available.Should().BeFalse();
                f.Main.ProviderModeChoices.Should().BeEmpty();
                f.Main.SelectedProviderModeChoice.Should().BeNull();
                preferences.Writes.Should().Be(0);
            }
            finally { window.Close(); }
        });
    }

    private sealed class ModePreferences : IModelProviderModePreferences
    {
        internal ModelProviderMode? Value { get; set; }
        internal bool Unconfirmed { get; set; }
        internal int Writes { get; private set; }
        internal int Reads { get; private set; }
        public ModelProviderMode? Load()
        {
            Reads++;
            return Unconfirmed ? throw new InvalidDataException("Synthetic unconfirmed preference") : Value;
        }
        public ModelProviderMode? ReadBack() => Value;
        public void BeginWrite() => Unconfirmed = true;
        public void Save(ModelProviderMode mode) { Value = mode; Writes++; }
        public void ConfirmWrite() => Unconfirmed = false;
    }
    [Fact]
    public void NativeProviderModeUsesHostChoicesWithInlineSaveAndRefreshWithoutASecondResetAction()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        { directory = directory.Parent; }
        var root = directory?.FullName ?? throw new InvalidOperationException("The repository source root is unavailable.");
        var controls = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml")).Descendants().ToArray();
        var selector = controls.Single(control => string.Equals(control.Attribute("SelectedItem")?.Value, "{Binding SelectedProviderModeChoice}", StringComparison.Ordinal));
        selector.Attribute("ItemsSource")!.Value.Should().Be("{Binding ProviderModeChoices}");
        selector.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeProviderMode}");
        selector.Attributes().Single(attribute => string.Equals(attribute.Name.LocalName, "SettingApply.Command", StringComparison.Ordinal))
            .Value.Should().Be("{Binding SaveProviderModeCommand}");
        controls.Single(control => string.Equals(control.Attribute("Command")?.Value, "{Binding RefreshProviderModeCommand}", StringComparison.Ordinal))
            .Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeProviderMode}");
        controls.Select(control => control.Attribute("Command")?.Value).Should().NotContain("{Binding ResetProviderModeCommand}");
        controls.Any(control => string.Equals(control.Attribute("Text")?.Value, "{Binding ProviderModeConfigurationStatus}", StringComparison.Ordinal)).Should().BeTrue();
    }
}
