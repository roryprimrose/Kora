using System.Xml.Linq;
using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed class DiagnosticImpactUiContractTests
{
    [Fact]
    public void Native_logging_previews_the_edited_limit_without_separate_proposal_or_apply_controls()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        {
            directory = directory.Parent;
        }
        var root = directory?.FullName ?? throw new InvalidOperationException("Repository source root unavailable.");
        var controls = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml")).Descendants().ToArray();
        controls.SelectMany(control => control.Attributes()).Should().NotContain(attribute =>
            attribute.Value.Contains("ProposedDiagnosticImpactDays", StringComparison.Ordinal)
            || attribute.Value.Contains("PreviewDiagnosticImpactCommand", StringComparison.Ordinal)
            || attribute.Value.Contains("CancelDiagnosticImpactCommand", StringComparison.Ordinal)
            || attribute.Value.Contains("ClearDiagnosticImpactCommand", StringComparison.Ordinal));
        var status = controls.Single(control => string.Equals(control.Attribute("Text")?.Value,
            "{Binding DiagnosticImpactPreviewStatus}", StringComparison.Ordinal));
        status.Attribute("AutomationProperties.Name")!.Value.Should().Be("Diagnostic storage preview result");
        var composition = File.ReadAllText(Path.Combine(root, "src", "Kora", "Program.cs"));
        composition.Should().Contain("new WindowsSqliteDiagnosticImpactReader(provider.GetRequiredService<WindowsSegmentedEvidenceSink>(), paths)")
            .And.Contain("services.AddSingleton<DiagnosticImpactPreviewService>()");
    }
}
