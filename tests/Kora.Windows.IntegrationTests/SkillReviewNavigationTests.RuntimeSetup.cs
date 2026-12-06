using AwesomeAssertions;

using Kora.Application.Skills;
using Kora.Windows.IntegrationTests.Audio;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SkillReviewNavigationTests
{
    private static readonly string[] RuntimePackageIds = ["kora.session.lock", "kora.computer.shutdown", "kora.computer.restart"];

    [WindowsFact]
    public async Task RuntimeOpenerOpensTheSharedReadinessSetupForAnyOrNoBuiltInSkillAndRefusesOtherNames()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = Fixture();
            await f.InitializeAsync();
            await using var host = ArtifactDiscovery.CustomizationWindowTests.OwnedHost.Create(f);
            using var sharedController = SharedController(f, f.SharedSkills);
            var opens = 0;
            var opened = true;
            var navigation = new CustomizationSkillReviewNavigation(host.Controller, sharedController, _ => { opens++; return opened; });

            navigation.TryOpen(SkillReviewSurface.RuntimeSetup, static () => true).Should().BeTrue();
            foreach (var id in RuntimePackageIds)
            { navigation.TryOpen(SkillReviewSurface.RuntimeSetup, static () => true, id).Should().BeTrue(); }
            opens.Should().Be(4, "every built-in skill uses the same PowerShell registration");
            navigation.TryOpen(SkillReviewSurface.RuntimeSetup, static () => true, "unknown").Should().BeFalse();
            navigation.TryOpen(SkillReviewSurface.BundledPackages, static () => true, RuntimePackageIds[0]).Should().BeFalse();
            navigation.TryOpen(SkillReviewSurface.SharedSources, static () => true, RuntimePackageIds[0]).Should().BeFalse();
            opens.Should().Be(4, "an unknown or misplaced name opens nothing");
            opened = false;
            navigation.TryOpen(SkillReviewSurface.RuntimeSetup, static () => true).Should().BeFalse();
            host.Window.Should().BeNull("runtime setup never opens Customizations");
        });
    }
}
