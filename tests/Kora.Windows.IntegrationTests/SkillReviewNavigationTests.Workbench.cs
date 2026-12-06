using Avalonia.Controls;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Definitions.Skills;
using Kora.Windows.IntegrationTests.ArtifactDiscovery;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SkillReviewNavigationTests
{
    [Theory]
    [InlineData("hide-return")]
    [InlineData("leave-return")]
    public async Task HostedBuiltInSkillStopsBeingTheRunTargetWhenCustomizationsIsNoLongerShown(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = Fixture();
            await f.InitializeAsync();
            using var responses = new ResponseWindowController(f.Main, NullLogger<ResponseWindowController>.Instance);
            await using var host = CustomizationWindowTests.OwnedHost.Create(f);
            host.Controller.BindWorkbench(responses.PrepareWorkbenchOwner,
                view => responses.ShowHostedView(WorkbenchActivity.Customizations, view));
            var windows = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<CustomizationWindow>((_, _) => windows++);
            var package = EmbeddedSkillCatalogue.Load().Packages[0];
            (await host.Controller.OpenBuiltInSkillAsync(package.Manifest.Id, static () => true)).Should().BeTrue();
            host.Controller.IsReviewing(package).Should().BeTrue();
            var window = responses.PrepareWorkbenchOwner();
            switch (boundary)
            {
                case "hide-return": window.Hide(); break;
                case "leave-return": window.ShowSessions(expanded: true); break;
            }
            Dispatcher.UIThread.RunJobs();
            host.Controller.IsReviewing(package).Should().BeFalse("a built-in skill that isn't shown can't be run from it");
            (await host.Controller.OpenBuiltInSkillAsync(package.Manifest.Id, static () => true)).Should().BeTrue();
            host.Controller.IsReviewing(package).Should().BeTrue();
            windows.Should().Be(0, "Customizations stays in the workbench");
        });
    }
}
