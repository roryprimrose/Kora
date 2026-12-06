using System.Xml.Linq;

using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed class SessionRetentionPlannerUiContractTests
{
    [Fact]
    public void NativeRetentionFieldsApplyWhenCommittedAndPreviewTheirImpactReadOnly()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        {
            directory = directory.Parent;
        }
        var root = directory?.FullName ?? throw new InvalidOperationException("Source root unavailable.");
        var controls = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml")).Descendants().ToArray();
        foreach (var selected in new[] { "SelectedSessionArchiveDays", "SelectedSessionDeleteDays" })
        {
            var control = controls.Single(c =>
                string.Equals(c.Attribute("Value")?.Value, "{Binding " + selected + "}", StringComparison.Ordinal));
            control.Name.LocalName.Should().Be("SettingsNumberField");
            control.Attribute("Minimum")!.Value.Should().Be("1");
            control.Attribute("Maximum")!.Value.Should().Be("{x:Static configuration:SessionRetentionSettings.MaximumDays}");
            control.Attribute("ApplyCommand")!.Value.Should().Be("{Binding SaveSessionRetentionCommand}");
            control.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeSessionRetentionNative}");
        }
        controls.SelectMany(c => c.Attributes()).Should().NotContain(attribute =>
            attribute.Value.Contains("ProposedSessionArchiveDays", StringComparison.Ordinal)
            || attribute.Value.Contains("ProposedSessionDeleteDays", StringComparison.Ordinal)
            || attribute.Value.Contains("PreviewSessionRetentionCommand", StringComparison.Ordinal));
        controls.Single(c => c.Attribute("Text")?.Value is "{Binding SessionRetentionPlanStatus}")
            .Attribute("AutomationProperties.Name")!.Value.Should().Be("Read-only session retention impact result");
        var source = File.ReadAllText(Path.Combine(root, "src", "Kora.Application", "Configuration", "SessionRetentionPlannerService.cs"));
        source.Should().NotContain("SaveAsync").And.NotContain("ApplyRetentionAsync").And.NotContain("RecordControlIntentAsync");
        var composition = File.ReadAllText(Path.Combine(root, "src", "Kora", "Program.cs"));
        composition.Should().Contain("AddSingleton<ISessionRetentionPlannerReader>")
            .And.Contain("new WindowsSqliteSessionRetentionPlannerReader(interactions, paths)")
            .And.Contain("AddSingleton<SessionRetentionPlannerService>");
        var controller = File.ReadAllText(Path.Combine(root, "src", "Kora", "SettingsWindowController.cs"));
        controller.Should().Contain("BindSessionRetentionNativeLifetime").And.Contain("nativeVisibilityRevision) == revision");
    }
}
