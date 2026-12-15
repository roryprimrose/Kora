using System.Xml.Linq;
using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed class ProviderProfileConfigurationUiContractTests
{
    [Fact]
    public void NativeAppProviderControlsApplyExactServiceAndTupleWhenChangedAndPerProviderSignIn()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        { directory = directory.Parent; }
        var root = directory?.FullName ?? throw new InvalidOperationException("The repository source root is unavailable.");
        var controls = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml")).Descendants().ToArray();
        foreach (var (selected, source, apply) in new[]
        {
            ("SelectedProviderReasoning", "ProviderReasoningChoices", "ApplyProviderProfileCommand"),
            ("SelectedProviderContext", "ProviderContextChoices", "ApplyProviderProfileCommand"),
        })
        {
            var selector = controls.Single(control => string.Equals(control.Attribute("SelectedItem")?.Value, "{Binding " + selected + "}", StringComparison.Ordinal));
            selector.Attribute("ItemsSource")!.Value.Should().Be("{Binding " + source + "}");
            selector.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeProviderProfile}");
            selector.Attributes().Single(attribute => string.Equals(attribute.Name.LocalName, "SettingApply.Command", StringComparison.Ordinal))
                .Value.Should().Be("{Binding " + apply + "}");
            // A saved option is selected when the page shows; scrolling it into view would jump the page away from the user.
            if (selector.Name.LocalName is "ListBox") { selector.Attribute("AutoScrollToSelectedItem")!.Value.Should().Be("False"); }
        }
        // The shared model picker replaces the model combo box; a row fills the draft, which saves once complete.
        var picker = controls.Single(control => string.Equals(control.Name.LocalName, "ModelPickerList", StringComparison.Ordinal));
        picker.Attribute("Groups")!.Value.Should().Be("{Binding ProviderModelGroups}");
        picker.Attribute("SettingsPresentation")!.Value.Should().Be("True");
        controls.Where(control => string.Equals(control.Attribute("SelectedItem")?.Value,
            "{Binding SelectedProviderServiceChoice}", StringComparison.Ordinal)).Should().BeEmpty("service and model are one explicit row choice, not a browsing filter");
        picker.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeProviderProfile}");
        // The Settings page already scrolls; an inner fixed-height scroll region cut rows in half.
        picker.Ancestors().Should().NotContain(control => control.Name.LocalName == "ScrollViewer");
        var limit = controls.Single(control => string.Equals(control.Attribute("Text")?.Value, "{Binding ProviderContextLimitText}", StringComparison.Ordinal));
        limit.Attribute("IsVisible")!.Value.Should().Contain("ProviderContextLimitText").And.Contain("IsNotNullOrEmpty");
        (picker.Attribute("RowInvoked")!.Value, picker.Attribute("PinToggled")!.Value).Should().Be(("OnProviderModelRow", "OnProviderModelPin"));
        controls.Where(control => string.Equals(control.Attribute("SelectedItem")?.Value, "{Binding SelectedProviderProfileModel}", StringComparison.Ordinal))
            .Should().BeEmpty();
        controls.SelectMany(control => control.Attributes()).Should().NotContain(attribute =>
            attribute.Value.Contains("SaveProviderProfileCommand", StringComparison.Ordinal)
            || attribute.Value.Contains("ReviewProviderModel", StringComparison.Ordinal)
            || attribute.Value.Contains("ReviewProviderReasoning", StringComparison.Ordinal)
            || attribute.Value.Contains("ReviewProviderContext", StringComparison.Ordinal)
            || attribute.Value.Contains("ProviderFieldCommand", StringComparison.Ordinal));
        foreach (var (command, enabled) in new[]
        {
            ("RefreshProviderProfileCommand", "CanChangeProviderProfile"),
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
            controls.SelectMany(control => control.Attributes()).Should().NotContain(attribute =>
                string.Equals(attribute.Value, "{Binding ResetProviderModeCommand}", StringComparison.Ordinal)
                    || string.Equals(attribute.Value, "{Binding ResetProviderServiceCommand}", StringComparison.Ordinal)
                    || string.Equals(attribute.Value, "{Binding ResetProviderProfileCommand}", StringComparison.Ordinal)
                    || string.Equals(attribute.Value, "{Binding ResetPinnedModelsCommand}", StringComparison.Ordinal));
        }
        controls.Any(control => string.Equals(control.Attribute("Text")?.Value, "{Binding ProviderProfileConfigurationStatus}", StringComparison.Ordinal)).Should().BeTrue();
        foreach (var (action, click, status) in new[]
        {
            ("ClaudeAccountAction", "OnClaudeAccountClicked", "ClaudeAccountStatus"),
            // Copilot shows its sign-in state in the setup steps' status line (#1200).
            ("CopilotAccountAction", "OnCopilotAccountClicked", "CopilotSetupStatus"),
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
