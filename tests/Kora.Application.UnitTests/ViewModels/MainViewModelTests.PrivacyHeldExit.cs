using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Hosting;
using Kora.Application.ViewModels;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Empty_privacy_held_exit_joins_normal_shutdown_without_revealing_hidden_presentation()
    {
        var fixture = new Fixture();
        await fixture.ViewModel.InitializeAsync();
        var privateReviews = 0;
        var proofs = 0;
        var joined = false;
        fixture.ViewModel.BindConversationShutdown(() =>
        {
            privateReviews++;
            return Task.FromResult(true);
        }, static () => true, () =>
        {
            fixture.ViewModel.CanReviewApplicationExit.Should().BeTrue();
            proofs++;
            return static () => true;
        });
        fixture.ViewModel.BindSubmittedWorkShutdown((operation, origin, current) =>
        {
            operation.Should().Be(ApplicationLifecycleOperation.Exit);
            origin.Should().Be(RequestOrigin.LocalUi);
            return Task.FromResult<ApplicationLifecycleShutdown?>(new(current, () =>
            {
                joined = true;
                return Task.CompletedTask;
            }, static () => { }));
        });
        fixture.ViewModel.CloseForObservedPrivacyEvent("Synthetic locked presentation", hidePresentation: true);
        await fixture.ViewModel.PrivacyClosureTask;
        fixture.WindowActions.Clear();

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, fixture.ViewModel.ExitAsync);

        privateReviews.Should().Be(0);
        proofs.Should().Be(1);
        joined.Should().BeTrue();
        fixture.WindowActions.Should().ContainSingle().Which.Should().Be(WindowAction.Close);
        fixture.ViewModel.IsPrivacyPresentationHeld.Should().BeTrue();
        fixture.ViewModel.CanRevealPrivatePresentation.Should().BeFalse();
        fixture.ViewModel.CanReviewApplicationExit.Should().BeFalse();
        fixture.Voice.StartCalls.Should().Be(0);
    }
}