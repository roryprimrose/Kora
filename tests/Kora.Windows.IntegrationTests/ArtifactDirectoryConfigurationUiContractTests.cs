using System.Xml.Linq;

using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed class ArtifactDirectoryConfigurationUiContractTests
{
    [Fact]
    public void Locations_list_paths_with_row_change_and_remove_and_a_picker_add_without_typed_paths()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        {
            directory = directory.Parent;
        }
        var root = directory?.FullName
            ?? throw new InvalidOperationException("The repository source root is unavailable.");
        var controls = XDocument.Load(Path.Combine(root, "src", "Kora", "ContentLocationsView.axaml"))
            .Descendants()
            .ToArray();

        var list = controls.Single(control =>
            string.Equals(control.Attribute("ItemsSource")?.Value,
                "{Binding ArtifactSourceRows}", StringComparison.Ordinal));
        list.Name.LocalName.Should().Be("ItemsControl");
        list.Attribute("Classes")!.Value.Should().Be("source-list");
        foreach (var command in new[] { "EditCommand", "RemoveCommand" })
        {
            list.Descendants().Count(control => string.Equals(control.Name.LocalName, "Button", StringComparison.Ordinal)
                && string.Equals(control.Attribute("Command")?.Value, "{Binding " + command + "}", StringComparison.Ordinal))
                .Should().Be(1, command + " is one button on each row");
        }
        controls.Count(control => string.Equals(control.Attribute("Command")?.Value,
            "{Binding AddArtifactDirectoryCommand}", StringComparison.Ordinal)).Should().Be(1);
        controls.Should().NotContain(control => control.Name.LocalName == "TextBox",
            "locations are chosen with the Windows picker, never typed");
        controls.Any(control =>
            string.Equals(control.Attribute("Text")?.Value,
                "{Binding ArtifactDirectoryStatus}", StringComparison.Ordinal))
            .Should().BeTrue();
        XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml")).Descendants()
            .Should().NotContain(control => control.Attributes().Any(attribute => attribute.Value.Contains("ArtifactSourceRows", StringComparison.Ordinal)),
                "content locations are managed on the Customizations page, not in Settings");
    }
}
