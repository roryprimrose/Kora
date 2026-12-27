using System.Xml.Linq;

using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed class MaintenanceViewContractTests
{
    [Fact]
    public void MaintenanceSettingsApplyWhenChangedAndKeepSeparateInstallerApproval()
    {
        var document = XDocument.Parse(Read("MaintenanceView.axaml"));
        foreach (var binding in new[]
        {
            "CurrentVersion", "NetworkEnabled", "IncludePrereleases", "CheckIntervalHours",
            "PreferencesStatus", "CheckCommand", "Status",
            "VerificationStatus", "NextCheckText", "ReleaseDetails", "ReleasePage", "ReviewCommand",
            "OpenCommand", "SnoozeCommand", "RequestedVersionText", "CheckSelectedVersionCommand",
            "UpgradeDisclosure", "UpgradeApproved", "UpgradeCommand",
        })
        {
            var control = document.Descendants().Single(element => element.Attributes().Any(attribute =>
                (attribute.Name.LocalName is "Text" or "Value" or "SelectedItem" or "IsChecked" or "Command")
                && attribute.Value.Contains("{Binding " + binding, StringComparison.Ordinal)));
            control.Attribute("AutomationProperties.Name")!.Value.Should().NotBeNullOrWhiteSpace();
        }
        foreach (var setting in new[] { "NetworkEnabled", "IncludePrereleases", "CheckIntervalHours" })
        {
            document.Descendants().Single(element => element.Attributes().Any(attribute =>
                    attribute.Value.StartsWith("{Binding " + setting, StringComparison.Ordinal)))
                .Attributes().Single(attribute => string.Equals(attribute.Name.LocalName, "SettingApply.Command", StringComparison.Ordinal))
                .Value.Should().Be("{Binding SavePreferencesCommand}");
        }
        foreach (var liveBinding in new[] { "Status", "VerificationStatus", "PreferencesStatus" })
        {
            var control = document.Descendants().Single(element =>
                string.Equals(element.Attribute("Text")?.Value, "{Binding " + liveBinding + "}", StringComparison.Ordinal));
            control.Attribute("AutomationProperties.LiveSetting")!.Value.Should().Be("Polite");
        }
        Read("MaintenanceView.axaml").Should().NotContain("Save update settings")
            .And.Contain("reviews and reminders aren't")
            .And.Contain("doesn't open windows, take focus, play sounds, use the microphone, call a model or install anything on its own")
            .And.Contain("Download and run reviewed installer")
            .And.Contain("IsEnabled=\"{Binding CanUpgrade}\"");
    }

    [Fact]
    public void MaintenanceLeadsWithRunningVersionAndKeepsDistinctCheckRoutesWithoutEmptyMetadata()
    {
        var text = Read("MaintenanceView.axaml");
        var document = XDocument.Parse(text);
        var texts = document.Descendants().Select(element => element.Attribute("Text")?.Value).OfType<string>().ToList();
        texts.Should().HaveElementAt(1, "{Binding CurrentVersion, StringFormat='Running version: {0}'}")
            .And.HaveElementAt(2, "{Binding Status}");
        document.Descendants().Single(element => string.Equals(element.Attribute("Text")?.Value,
                "{Binding CurrentVersion, StringFormat='Running version: {0}'}", StringComparison.Ordinal))
            .Attribute("AutomationProperties.Name")!.Value.Should().Be("Running Kora version");
        text.Should().NotContain("Installed version").And.NotContain("Installed application version");
        text.Should().NotContain("Next eligible check").And.NotContain("{Binding Disclosure}")
            .And.NotContain("{Binding NextCheck,").And.NotContain("Check selected version");
        Buttons(document, "{Binding CheckCommand}").Should().ContainSingle()
            .Which.Attribute("Content")!.Value.Should().Be("Check for updates now");
        var exact = Buttons(document, "{Binding CheckSelectedVersionCommand}").Should().ContainSingle().Subject;
        exact.Attribute("Content")!.Value.Should().Be("Check this version");
        exact.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanCheckRequestedVersion}");
        document.Descendants().Single(element => string.Equals(element.Attribute("Text")?.Value, "{Binding ReleasePage}", StringComparison.Ordinal))
            .Attribute("IsVisible")!.Value.Should().Contain("IsNotNullOrEmpty");
        texts.Should().Contain("{Binding UpgradeDisclosure}");
        document.Descendants().Select(element => element.Attribute("IsChecked")?.Value).OfType<string>()
            .Should().Contain("{Binding UpgradeApproved}");
        text.IndexOf("{Binding UpgradeDisclosure}", StringComparison.Ordinal)
            .Should().BeLessThan(text.IndexOf("{Binding UpgradeApproved}", StringComparison.Ordinal));
    }

    private static IEnumerable<XElement> Buttons(XDocument document, string command) =>
        document.Descendants().Where(element => string.Equals(element.Name.LocalName, "Button", StringComparison.Ordinal)
            && string.Equals(element.Attribute("Command")?.Value, command, StringComparison.Ordinal));

    private static string Read(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        {
            directory = directory.Parent;
        }
        if (directory is null) { throw new InvalidOperationException("The repository source root is unavailable."); }
        return File.ReadAllText(Path.Combine(directory.FullName, "src", "Kora", name));
    }
}
