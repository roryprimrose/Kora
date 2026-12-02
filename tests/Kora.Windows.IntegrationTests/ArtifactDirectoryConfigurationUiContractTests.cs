using System.Xml.Linq;

using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed class ArtifactDirectoryConfigurationUiContractTests
{
    [Fact]
    public void Settings_lists_sources_with_row_edit_and_remove_and_an_inline_add()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        {
            directory = directory.Parent;
        }
        var root = directory?.FullName
            ?? throw new InvalidOperationException("The repository source root is unavailable.");
        var controls = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml"))
            .Descendants()
            .ToArray();

        controls.Single(control =>
            string.Equals(control.Attribute("SelectedItem")?.Value,
                "{Binding SelectedArtifactDirectoryKindChoice}", StringComparison.Ordinal))
            .Attribute("ItemsSource")!.Value.Should().Be("{Binding ArtifactDirectoryKinds}");
        var list = controls.Single(control =>
            string.Equals(control.Attribute("ItemsSource")?.Value,
                "{Binding ArtifactSourceRows}", StringComparison.Ordinal));
        list.Name.LocalName.Should().Be("ItemsControl");
        list.Attribute("Classes")!.Value.Should().Be("source-list");
        foreach (var command in new[] { "EditCommand", "RemoveCommand", "SaveCommand", "CancelCommand" })
        {
            list.Descendants().Count(control => string.Equals(control.Name.LocalName, "Button", StringComparison.Ordinal)
                && string.Equals(control.Attribute("Command")?.Value, "{Binding " + command + "}", StringComparison.Ordinal))
                .Should().Be(1, command + " is one button on each row");
        }
        foreach (var command in new[]
                 {
                     "BeginAddArtifactDirectoryCommand",
                     "RefreshArtifactDirectoriesCommand",
                 })
        {
            controls.Count(control =>
                string.Equals(control.Attribute("Command")?.Value,
                    "{Binding " + command + "}", StringComparison.Ordinal))
                .Should().Be(1);
        }
        controls.Count(control => control.Name.LocalName is "Button" && control.Attribute("Command")?.Value
            is "{Binding SaveArtifactDirectoryCommand}" or "{Binding CancelArtifactDirectoryEditCommand}").Should().Be(2);
        controls.Any(control =>
            string.Equals(control.Attribute("Text")?.Value,
                "{Binding ArtifactDirectoryStatus}", StringComparison.Ordinal))
            .Should().BeTrue();
        controls.Any(control => string.Equals(control.Attribute("ItemsSource")?.Value,
            "{Binding McpServers}", StringComparison.Ordinal)).Should().BeFalse("MCP servers share the grouped item list");
        var groups = controls.Single(control => string.Equals(control.Attribute("ItemsSource")?.Value,
            "{Binding CustomContentGroups}", StringComparison.Ordinal));
        groups.Descendants().Single(control => string.Equals(control.Attribute("ItemsSource")?.Value,
            "{Binding Items}", StringComparison.Ordinal)).Attribute("Classes")!.Value.Should().Be("source-list");
        var itemSwitch = groups.Descendants().Single(control => control.Attributes().Any(attribute =>
            string.Equals(attribute.Name.LocalName, "SettingApply.OnCommand", StringComparison.Ordinal)));
        itemSwitch.Name.LocalName.Should().Be("ToggleSwitch");
        itemSwitch.Attribute("IsChecked")!.Value.Should().Be("{Binding IsEnabled, Mode=OneWay}");
        itemSwitch.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChange}");
        itemSwitch.Attributes().Single(attribute => string.Equals(attribute.Name.LocalName, "SettingApply.OnCommand", StringComparison.Ordinal))
            .Value.Should().Be("{Binding EnableCommand}");
        itemSwitch.Attributes().Single(attribute => string.Equals(attribute.Name.LocalName, "SettingApply.OffCommand", StringComparison.Ordinal))
            .Value.Should().Be("{Binding DisableCommand}");
    }
}
