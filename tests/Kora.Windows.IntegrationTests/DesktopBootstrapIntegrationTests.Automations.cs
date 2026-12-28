using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Core.Automations;
using Kora.Windows.Storage;
using Microsoft.Extensions.DependencyInjection;

using static Kora.NativeUxFixture.FixtureBoundaries;

namespace Kora.Windows.IntegrationTests;

public sealed partial class DesktopBootstrapIntegrationTests
{
    [Fact]
    public Task AutomationServicesResolveWithoutStartingDispatchOrModelDiscovery() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = Listen();
            await using var fixture = new BootstrapFixture();
            fixture.BuildProvider();
            var provider = fixture.Provider;
            provider.GetRequiredService<IAutomationService>().Should().BeSameAs(provider.GetRequiredService<AutomationScheduler>());
            provider.GetRequiredService<IAutomationStore>().Should().BeSameAs(provider.GetRequiredService<WindowsSqliteHostInteractionStore>());
            provider.GetRequiredService<IAutomationDispatcher>().Should().BeOfType<AutomationDispatcher>();
            provider.GetRequiredService<AutomationConversationService>().Should().BeSameAs(provider.GetRequiredService<AutomationConversationService>());
            provider.GetRequiredService<IAutomationAdmission>().CanDispatch.Should().BeFalse();
            fixture.ForbiddenNetworkCalls.Should().Be(0);
        });

    [Fact]
    public async Task AutomationApprovalWaitRequiresKnownUnlockAndContinuousOwnership()
    {
        var owner = new DesktopInstanceOwnershipBridge();
        using var privacy = new FixtureAccess();
        using var session = new FixtureAccess();
        var admission = new DesktopAutomationAdmission(owner, privacy, session);
        owner.BindCallbacks(_ => Task.CompletedTask, _ => Task.FromResult(true));
        session.SetLocked();
        admission.CanDispatch.Should().BeFalse();
        privacy.SetLocked();
        admission.CanDispatch.Should().BeTrue();
        admission.CanManage.Should().BeFalse();
        var wait = admission.WaitForManagementAsync(TestContext.Current.CancellationToken);
        wait.IsCompleted.Should().BeFalse();
        session.SetOpen(true);
        privacy.SetOpen(true);
        (await wait).Should().BeTrue();
        privacy.SetLocked();
        wait = admission.WaitForManagementAsync(TestContext.Current.CancellationToken);
        privacy.SetOpen(false);
        (await wait).Should().BeFalse();
        admission.CanDispatch.Should().BeFalse();
        privacy.SetLocked();
        using var cancellation = new CancellationTokenSource();
        wait = admission.WaitForManagementAsync(cancellation.Token);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
        wait = admission.WaitForManagementAsync(TestContext.Current.CancellationToken);
        owner.UnbindCallbacks();
        (await wait).Should().BeFalse();
        admission.CanDispatch.Should().BeFalse();
    }
}
