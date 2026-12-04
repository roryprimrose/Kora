using Avalonia.Controls;

using AwesomeAssertions;

using Kora.Application.Skills;
using Kora.Controls;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Skills;

using Microsoft.Extensions.Logging.Abstractions;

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

    [WindowsFact]
    public async Task SettingsShowsThePowerShellSetupInReadinessWithoutAnySetupOperationOrNewWindow()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = Fixture();
            await f.InitializeAsync();
            using var settings = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            settings.TryShowSkillRuntimeSetup(static () => true).Should().BeFalse("nothing is shown before the setup is bound");
            var runtime = new BundledRuntimeSetupFixture();
            await using var setup = runtime.Service;
            settings.BindSkillRuntimeSetup(setup, static () => 1);
            var windows = new List<Window>();
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => windows.Add(window));

            settings.TryShowSkillRuntimeSetup(static () => true).Should().BeTrue();
            settings.TryShowSkillRuntimeSetup(static () => true).Should().BeTrue();
            var window = windows.Should().ContainSingle().Which.Should().BeOfType<SettingsWindow>().Subject;
            var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
            browser.Filter.Should().Be("setup.readiness");
            browser.IsSettingVisible("setup.readiness").Should().BeTrue();
            window.View.SkillRuntimeSetup!.IsEffectivelyVisible.Should().BeTrue();
            settings.TryShowSkillRuntimeSetup(static () => false).Should().BeFalse("a revoked request is never reported as opened");
            runtime.Native.Entered.Task.IsCompleted.Should().BeFalse();
            runtime.Saved.Writes.Should().Be(0);
            runtime.AuditLog.Events.Should().BeEmpty();
            window.Close();
        });
    }
}
