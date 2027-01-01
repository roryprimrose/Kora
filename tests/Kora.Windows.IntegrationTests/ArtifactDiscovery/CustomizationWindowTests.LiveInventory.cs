using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using AwesomeAssertions;
using Kora.Core.Customizations;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Windows.IntegrationTests.ArtifactDiscovery;

public sealed partial class CustomizationWindowTests
{
    [Theory]
    [InlineData(CustomizationKind.Instruction, "Instructions", "live-example.instructions.md")]
    [InlineData(CustomizationKind.Skill, "Skills\\live-example", "SKILL.md")]
    [InlineData(CustomizationKind.Agent, "Agents", "live-example.agent.md")]
    [InlineData(CustomizationKind.Prompt, "Prompts", "live-example.prompt.md")]
    [InlineData(CustomizationKind.McpServer, "Mcp", "mcp.json")]
    [InlineData(CustomizationKind.McpServer, "owned-profile\\Code - Insiders\\User\\profiles\\sample", "mcp.json")]
    public Task OpenFilteredCatalogueFollowsDiskMembershipAndReportsExternalEdits(
        CustomizationKind kind, string folder, string fileName) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            var editorProfile = folder.StartsWith("owned-profile\\", StringComparison.Ordinal);
            var group = editorProfile ? "User" : "Kora";
            var directory = Directory.CreateDirectory(Path.Combine(editorProfile ? f.LocalRoot : f.RoamingRoot, folder));
            var file = Path.Combine(directory.FullName, fileName);
            host.Reload.Start();
            host.Controller.Open();
            await host.Controller.WaitForOperation();
            var window = host.Window!;
            window.Kind = kind;
            window.Search.Text = "live-example";

            await File.WriteAllTextAsync(file, Definition(kind, "Original saved text"), f.Token);
            await WaitForLiveInventory(() => GroupNamed(window, group + " (1)"), f.Token);
            if (kind != CustomizationKind.McpServer)
            {
                var item = window.GetLogicalDescendants().OfType<Button>().Single(button =>
                    button.Classes.Contains("content-item") && button.GetLogicalDescendants().OfType<TextBlock>()
                        .Any(block => string.Equals(block.Text, "live-example", StringComparison.Ordinal)));
                item.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await host.Controller.WaitForOperation();
                window.Editor.Text.Should().Contain("Original saved text");
                window.Editor.Text = "Unsaved editor text";

                await File.WriteAllTextAsync(file, Definition(kind, "Edited on disk"), f.Token);
                await WaitForLiveInventory(() => window.Status.Text?.Contains("changed on disk", StringComparison.Ordinal) == true, f.Token);
                window.Editor.Text.Should().Be("Unsaved editor text");
            }
            else
            {
                await File.WriteAllTextAsync(file, Definition(kind, "Replacement server"), f.Token);
                await WaitForLiveInventory(() => GroupNamed(window, group + " (2)"), f.Token);
            }
            window.Search.Text.Should().Be("live-example");

            File.Delete(file);
            await WaitForLiveInventory(() => GroupNamed(window, group + " (0)"), f.Token);
            window.Search.Text.Should().Be("live-example");
            if (kind != CustomizationKind.McpServer) { window.Editor.Text.Should().Be("Unsaved editor text"); }
            window.GetLogicalDescendants().OfType<Expander>().Should().Contain(group =>
                group.Classes.Contains("content-group") && string.Equals(AutomationProperties.GetName(group), "Built-in (0)", StringComparison.Ordinal));
        });

    [Fact]
    public Task CatalogueChangeWithoutDiskNotificationListsTheOpenInventoryAgain() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            var directory = Directory.CreateDirectory(Path.Combine(f.RoamingRoot, "Instructions"));
            host.Controller.Open();
            await host.Controller.WaitForOperation();
            var window = host.Window!;
            window.Kind = CustomizationKind.Instruction;
            window.Search.Text = "live-example";
            GroupNamed(window, "Kora (0)").Should().BeTrue();

            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "live-example.instructions.md"),
                Definition(CustomizationKind.Instruction, "Original saved text"), f.Token);
            host.Catalogue.ReportReloadFailure(new IOException());

            await WaitForLiveInventory(() => GroupNamed(window, "Kora (1)"), f.Token);
            window.Search.Text.Should().Be("live-example");

            File.Delete(Path.Combine(directory.FullName, "live-example.instructions.md"));
            host.Catalogue.ReportReloadFailure(new IOException());

            await WaitForLiveInventory(() => GroupNamed(window, "Kora (0)"), f.Token);
            window.Search.Text.Should().Be("live-example");
        });

    [Fact]
    public Task PassiveInventoryCannotBorrowUserAuthorityOrReadWithoutPrivatePresentation() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request))
            {
                await FluentActions.Awaiting(() => host.Management.ListObserved(() => true, f.Token))
                    .Should().ThrowAsync<InvalidOperationException>();
            }
            using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Desktop, HostOperation.Request))
            {
                await FluentActions.Awaiting(() => host.Management.ListObserved(() => false, f.Token))
                    .Should().ThrowAsync<InvalidOperationException>();
                var checks = 0;
                await FluentActions.Awaiting(() => host.Management.ListObserved(() => ++checks == 1, f.Token))
                    .Should().ThrowAsync<InvalidOperationException>("inventory is not returned when the original private view goes away");
            }
        });

    private static bool GroupNamed(CustomizationWindow window, string name) => window.GetLogicalDescendants().OfType<Expander>()
        .Any(group => group.Classes.Contains("content-group") && string.Equals(AutomationProperties.GetName(group), name, StringComparison.Ordinal));

    private static async Task WaitForLiveInventory(Func<bool> observable, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!observable()) { await Task.Delay(20, timeout.Token); }
    }

    private static string Definition(CustomizationKind kind, string text) => kind switch
    {
        CustomizationKind.McpServer => text is "Replacement server"
            ? """{"servers":{"live-example":{"url":"https://example.test/changed"},"live-example-second":{"url":"https://example.test/second"}}}"""
            : """{"servers":{"live-example":{"url":"https://example.test/original"}}}""",
        CustomizationKind.Skill or CustomizationKind.Agent => "---\nname: live-example\nversion: 1\ndescription: Example\n---\n" + text,
        _ => OwnedHost.Text(kind, "live-example", text),
    };
}
