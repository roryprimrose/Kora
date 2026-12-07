using System.Xml.Linq;

using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Controls;
using Kora.NativeUxFixture;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class ConversationExecutionUiContractTests
{
    [Fact]
    public async Task NativeMaximumMenuKeepsUnavailablePreferenceDisabledWithoutChangingDemand()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var window = new SettingsWindow(fixture.Main);
            try
            {
                window.Show();
                var tabs = window.FindControl<Kora.Controls.SettingsBrowser>("SettingsTabs")!;
                tabs.SelectedItem = tabs.Items.OfType<Kora.Controls.SettingsPage>().Single(tab => tab.Header is "Responses");
                window.UpdateLayout();
                var maximum = window.GetVisualDescendants().OfType<ComboBox>().Single(control =>
                    ReferenceEquals(control.ItemsSource, fixture.Main.ConversationExecutionLimits));
                var cog = window.GetVisualDescendants().OfType<SettingActionsButton>().Single(control =>
                    control.SettingName is "Ordinary conversation execution maximum");
                var refresh = ((MenuFlyout)cog.Flyout!).Items.OfType<MenuItem>().Single(option => option.Header is "Refresh");
                var status = fixture.Main.ConversationExecutionStatus;
                var demand = fixture.Main.SelectedConversationExecutionLimit;
                ((MenuFlyout)cog.Flyout!).ShowAt(cog);
                window.UpdateLayout();

                ControlAutomationPeer.CreatePeerForElement(cog)!.GetName()
                    .Should().Be("Ordinary conversation execution maximum actions");
                ControlAutomationPeer.CreatePeerForElement(refresh)!.GetName()
                    .Should().Be("Refresh ordinary conversation execution maximum");
                refresh.Header.Should().Be("Refresh");
                refresh.Command.Should().BeSameAs(fixture.Main.RefreshConversationExecutionCommand);
                maximum.IsEffectivelyEnabled.Should().BeFalse();
                cog.IsEffectivelyEnabled.Should().BeFalse();
                refresh.IsEnabled.Should().BeFalse();
                fixture.Main.CanConfirmConversationExecution.Should().BeFalse();
                status.Should().Be("Conversation execution settings aren't available in this app instance. There is no available setup action here.");

                fixture.Main.SelectedConversationExecutionLimit.Should().BeSameAs(demand);
                fixture.Main.ConversationExecutionStatus.Should().Be(status);
                fixture.Main.CanConfirmConversationExecution.Should().BeFalse();
                ((MenuFlyout)cog.Flyout!).Hide();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void NativeMaximumAppliesWhenChangedWithTruthfulStatusBindings()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        { directory = directory.Parent; }
        var root = directory?.FullName ?? throw new InvalidOperationException("The repository source root is unavailable.");
        var controls = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml")).Descendants().ToArray();
        var selector = controls.Single(control => string.Equals(control.Attribute("SelectedItem")?.Value,
            "{Binding SelectedConversationExecutionLimit}", StringComparison.Ordinal));
        selector.Attribute("ItemsSource")!.Value.Should().Be("{Binding ConversationExecutionLimits}");
        selector.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeConversationExecution}");
        selector.Attributes().Single(attribute => string.Equals(attribute.Name.LocalName, "SettingApply.Command", StringComparison.Ordinal))
            .Value.Should().Be("{Binding ApplyConversationExecutionCommand}");
        controls.Single(control => string.Equals(control.Attribute("Command")?.Value,
            "{Binding RefreshConversationExecutionCommand}", StringComparison.Ordinal))
            .Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeConversationExecution}");
        controls.SelectMany(control => control.Attributes()).Should().NotContain(attribute =>
            attribute.Value.Contains("ReviewConversationExecutionCommand", StringComparison.Ordinal)
            || attribute.Value.Contains("ConfirmConversationExecutionCommand", StringComparison.Ordinal)
            || attribute.Value.Contains("CancelConversationExecutionCommand", StringComparison.Ordinal));
        controls.Any(control => string.Equals(control.Attribute("Text")?.Value,
            "{Binding ConversationExecutionStatus}", StringComparison.Ordinal)).Should().BeTrue();
    }
}
