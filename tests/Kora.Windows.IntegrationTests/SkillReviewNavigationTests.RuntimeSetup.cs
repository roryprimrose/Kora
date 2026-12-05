using Avalonia.Controls;

using AwesomeAssertions;

using Kora.Application.Skills;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Skills;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SkillReviewNavigationTests
{
    private static readonly string[] RuntimePackageIds = ["kora.session.lock", "kora.computer.shutdown", "kora.computer.restart"];

    [WindowsFact]
    public async Task RuntimeOpenerRequiresASelectedOrNamedPackageAndReusesTheExactWindowWithoutSetupOperations()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = Fixture();
            await f.InitializeAsync();
            var runtime = new BundledRuntimeSetupFixture();
            await using var setup = runtime.Service;
            using var controller = Controller(f, f.SharedSkills);
            controller.BindRuntimeSetup(setup, static () => 1);
            var windows = new List<BundledRuntimeSetupWindow>();
            using var opened = Window.WindowOpenedEvent.AddClassHandler<BundledRuntimeSetupWindow>((view, _) => windows.Add(view));
            using var request = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Presentation);

            controller.TryOpen(SkillReviewSurface.RuntimeSetup, static () => true).Should().BeFalse();
            controller.View.Should().NotBeNull();
            windows.Should().BeEmpty();
            foreach (var id in RuntimePackageIds)
            {
                controller.TryOpen(SkillReviewSurface.RuntimeSetup, static () => true, id).Should().BeTrue();
                controller.View!.SelectedPackage!.Manifest.Id.Should().Be(id);
                var window = windows.Last();
                window.IsCurrent.Should().BeTrue();
                controller.TryOpen(SkillReviewSurface.RuntimeSetup, static () => true).Should().BeTrue();
                windows.Last().Should().BeSameAs(window);
            }
            windows.Should().HaveCount(3);
            windows.Take(2).Should().OnlyContain(window => !window.IsVisible);
            runtime.Native.Entered.Task.IsCompleted.Should().BeFalse();
            runtime.Saved.Writes.Should().Be(0);
            runtime.AuditLog.Events.Should().BeEmpty();
            controller.Dispose();
            windows.Should().OnlyContain(window => !window.IsVisible);
        });
    }

    [WindowsFact]
    public async Task RuntimeOpenerRefusesMissingRuntimeAndStaleShowWithoutClaimingAnOpenedWindow()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = Fixture();
            await f.InitializeAsync();
            using var controller = Controller(f, f.SharedSkills);
            controller.TryOpen(SkillReviewSurface.RuntimeSetup, static () => true, "kora.session.lock").Should().BeFalse();
            controller.TryOpen(SkillReviewSurface.RuntimeSetup, static () => true, "unknown").Should().BeFalse();
            var runtime = new BundledRuntimeSetupFixture();
            await using var setup = runtime.Service;
            long revision = 1;
            controller.BindRuntimeSetup(setup, () => revision);
            BundledRuntimeSetupWindow? window = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<BundledRuntimeSetupWindow>((view, _) =>
            {
                window = view;
                revision++;
            });
            controller.TryOpen(SkillReviewSurface.RuntimeSetup, static () => true, "kora.session.lock").Should().BeFalse();
            window.Should().NotBeNull();
            window!.IsVisible.Should().BeFalse();
            runtime.Native.Entered.Task.IsCompleted.Should().BeFalse();
            runtime.Saved.Writes.Should().Be(0);
        });
    }
}
