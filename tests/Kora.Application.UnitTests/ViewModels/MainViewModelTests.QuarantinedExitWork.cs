using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

using ExitPhase = Kora.Application.ViewModels.MainViewModel.ExitPhase;
using ExitReason = Kora.Application.ViewModels.MainViewModel.ExitReason;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private const string HiddenWorkRefused =
        "The requests review did not confirm that closing can continue. Review the current closing notice.";

    [Theory]
    [InlineData("private-refusal")]
    [InlineData("null")]
    [InlineData("throw")]
    [InlineData("refusal")]
    [InlineData("stall")]
    [InlineData("join-throw")]
    [InlineData("join-lapsed")]
    [InlineData("join-stall")]
    public async Task QuarantinedExitRefusesHiddenOrUnconfirmedWorkWithoutRetryFallbackOrClosing(string failure)
    {
        const string privateContent = "private-hidden-work-detail";
        var f = await QuarantinedExitFixtureAsync();
        var clock = new ExitRetryClock();
        var prepares = 0;
        var joins = 0;
        var releases = 0;
        Func<bool>? lateAdmitted = null;
        var late = new TaskCompletionSource<ApplicationLifecycleShutdown?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stalledJoin = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.ViewModel.BindConversationShutdown(() => throw new InvalidOperationException("Private review must not open."),
            () => true, () => () => true);
        f.ViewModel.BindSubmittedWorkShutdown((operation, _, admitted) =>
        {
            operation.Should().Be(ApplicationLifecycleOperation.Exit);
            prepares++;
            lateAdmitted = admitted;
            return failure switch
            {
                "private-refusal" => throw new ApplicationLifecycleRefusedException(
                    ApplicationLifecycleRefusal.PrivateReviewRequired, privateContent),
                "null" => Task.FromResult<ApplicationLifecycleShutdown?>(null),
                "throw" => throw new IOException(privateContent),
                "refusal" => throw new ApplicationLifecycleRefusedException(
                    ApplicationLifecycleRefusal.TitleCommitRunning, privateContent),
                "stall" => late.Task,
                _ => Task.FromResult<ApplicationLifecycleShutdown?>(new(
                    () => failure is not "join-lapsed" && admitted(),
                    () =>
                    {
                        joins++;
                        return failure is "join-throw" ? Task.FromException(new IOException(privateContent)) : stalledJoin.Task;
                    },
                    () => releases++, stopAccepted: () => false)),
            };
        }, clock);

        using (var request = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request))
        {
            await f.ViewModel.ExitAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        }

        prepares.Should().Be(1, "Exit while conversations are hidden never retries");
        joins.Should().Be(failure is "join-throw" or "join-stall" ? 1 : 0);
        clock.Delays.Should().Equal(failure is "stall" or "join-stall" ? [TimeSpan.FromSeconds(10)] : []);
        releases.Should().Be(failure.StartsWith("join", StringComparison.Ordinal) ? 1 : 0, "Exit releases the stop it prepared");
        lateAdmitted!().Should().BeFalse("a refused Exit's late attempt can no longer accept a stop");
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.ViewModel.TrayInputStatus.Should().NotContain(privateContent);
        if (failure is not ("throw" or "refusal" or "join-throw")) { f.ViewModel.TrayInputStatus.Should().Be(HiddenWorkRefused); }
        f.ViewModel.IsPrivacyPresentationHeld.Should().BeTrue();
        f.ViewModel.CanRevealPrivatePresentation.Should().BeFalse();
        f.Voice.StartCalls.Should().Be(0);

        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        late.SetResult(new(() => true, () => throw new InvalidOperationException("A late stop must not be joined."),
            () => released.TrySetResult()));
        stalledJoin.SetResult();
        if (failure is "stall")
        {
            await released.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task ExitRefusesHiddenWorkAsPermanentWithoutRetryingOrClosingThroughHostShutdown()
    {
        const string privateContent = "private-hidden-work-detail";
        var (f, log) = await ExitEvidenceFixtureAsync();
        var clock = new ExitRetryClock();
        var prepares = 0;
        f.ViewModel.BindSubmittedWorkShutdown((_, _, _) =>
        {
            prepares++;
            throw new ApplicationLifecycleRefusedException(ApplicationLifecycleRefusal.PrivateReviewRequired, privateContent);
        }, clock);

        await f.ViewModel.ExitAsync();

        prepares.Should().Be(1);
        clock.Delays.Should().BeEmpty();
        AssertExitEvidence(log, ExitPhase.SubmittedWorkPreparation, ExitReason.SubmittedWorkPrivateReview);
        log.Entries.Should().NotContain(entry => entry.Event.Id == ExitRetrying || entry.Event.Id == ExitClosingThroughHostShutdown);
        f.ViewModel.TrayInputStatus.Should().Be(HiddenWorkRefused);
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }
}
