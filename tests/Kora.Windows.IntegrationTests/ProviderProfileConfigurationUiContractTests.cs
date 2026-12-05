using System.Xml.Linq;
using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed class ProviderProfileConfigurationUiContractTests
{
    [Fact]
    public void NativeAppProviderControlsRequireExplicitExactServiceAndCompleteTupleAndPerProviderSignIn()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        { directory = directory.Parent; }
        var root = directory?.FullName ?? throw new InvalidOperationException("The repository source root is unavailable.");
        var controls = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml")).Descendants().ToArray();
        foreach (var (selected, source) in new[]
        {
            ("SelectedProviderServiceChoice", "ProviderServiceChoices"),
            ("SelectedProviderReasoning", "ProviderReasoningChoices"),
            ("SelectedProviderContext", "ProviderContextChoices"),
            ("SelectedProviderReasoningField", "ProviderReasoningFieldChoices"),
            ("SelectedProviderContextField", "ProviderContextFieldChoices"),
        })
        {
            var selector = controls.Single(control => string.Equals(control.Attribute("SelectedItem")?.Value, "{Binding " + selected + "}", StringComparison.Ordinal));
            selector.Attribute("ItemsSource")!.Value.Should().Be("{Binding " + source + "}");
            selector.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeProviderProfile}");
        }
        // The shared model picker replaces the model combo box; a row only fills the unsaved complete-tuple draft.
        var picker = controls.Single(control => string.Equals(control.Name.LocalName, "ModelPickerList", StringComparison.Ordinal));
        picker.Attribute("Groups")!.Value.Should().Be("{Binding ProviderModelGroups}");
        picker.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeProviderProfile}");
        (picker.Attribute("RowInvoked")!.Value, picker.Attribute("PinToggled")!.Value).Should().Be(("OnProviderModelRow", "OnProviderModelPin"));
        controls.Where(control => string.Equals(control.Attribute("SelectedItem")?.Value, "{Binding SelectedProviderProfileModel}", StringComparison.Ordinal))
            .Should().BeEmpty();
        foreach (var (command, enabled) in new[]
        {
            ("RefreshProviderProfileCommand", "CanChangeProviderProfile"),
            ("SaveProviderServiceCommand", "CanSaveProviderService"),
            ("SaveProviderProfileCommand", "CanSaveProviderProfile"),
            ("ResetProviderServiceCommand", "CanChangeProviderProfile"),
            ("ResetProviderProfileCommand", "CanChangeProviderProfile"),
            ("ReviewProviderModelCommand", "CanReviewProviderModel"),
            ("ReviewProviderReasoningCommand", "CanReviewProviderReasoning"),
            ("ReviewProviderContextCommand", "CanReviewProviderContext"),
            ("ConfirmProviderFieldCommand", "CanConfirmProviderField"),
            ("CancelProviderFieldCommand", "CanConfirmProviderField"),
        })
        {
            var matches = controls.Where(control => string.Equals(control.Attribute("Command")?.Value, "{Binding " + command + "}", StringComparison.Ordinal)).ToArray();
            matches.Should().ContainSingle();
            matches.Should().OnlyContain(control => string.Equals(control.Attribute("IsEnabled")!.Value, "{Binding " + enabled + "}", StringComparison.Ordinal));
            if (command is "RefreshProviderProfileCommand")
            {
                var refresh = matches.Single();
                refresh.Name.LocalName.Should().Be("MenuItem");
                refresh.Parent!.Name.LocalName.Should().Be("MenuFlyout");
                refresh.Parent.Elements().First().Should().BeSameAs(refresh);
                refresh.Ancestors().Single(control => control.Name.LocalName is "SettingActionsButton")
                    .Attribute("SettingName")!.Value.Should().Be("Default service and model");
            }
        }
        controls.Any(control => string.Equals(control.Attribute("Text")?.Value, "{Binding ProviderProfileConfigurationStatus}", StringComparison.Ordinal)).Should().BeTrue();
        foreach (var (action, click, status) in new[]
        {
            ("ClaudeAccountAction", "OnClaudeAccountClicked", "ClaudeAccountStatus"),
            ("CopilotAccountAction", "OnCopilotAccountClicked", "CopilotAccountStatus"),
        })
        {
            var account = controls.Single(control => string.Equals(control.Attribute("Content")?.Value, "{Binding " + action + "}", StringComparison.Ordinal));
            account.Attribute("Click")!.Value.Should().Be(click);
            account.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeProviderProfile}");
            controls.Any(control => string.Equals(control.Attribute("Text")?.Value, "{Binding " + status + "}", StringComparison.Ordinal)).Should().BeTrue();
        }
        controls.Any(control => string.Equals(control.Attribute("Command")?.Value, "{Binding ProviderSignInCommand}", StringComparison.Ordinal)).Should().BeFalse();
        File.ReadAllText(Path.Combine(root, "src", "Kora", "Program.cs")).Should().Contain("ProviderProfileComposition.Configure(services);");
    }
}
