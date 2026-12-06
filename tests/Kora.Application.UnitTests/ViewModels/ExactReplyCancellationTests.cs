using AwesomeAssertions;

using Kora.Application.ViewModels;

namespace Kora.Application.UnitTests.ViewModels;

public sealed class ExactReplyCancellationTests
{
    [Fact]
    public async Task RevalidationAfterWindowClosesIsIgnoredWithoutTouchingTheReleasedSource()
    {
        var window = new ExactReplyCancellation(TestContext.Current.CancellationToken);
        var token = window.Token;

        await window.DisposeAsync();
        window.Cancel();

        window.IsCancellationRequested.Should().BeFalse();
        token.IsCancellationRequested.Should().BeFalse();
    }

    [Fact]
    public async Task CloseJoinsAcceptedCancellationCallbacksBeforeReleasingTheSource()
    {
        var window = new ExactReplyCancellation(TestContext.Current.CancellationToken);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var callbacks = 0;
        using var registration = window.Token.Register(() =>
        {
            Interlocked.Increment(ref callbacks);
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(5));
        });

        window.Cancel();
        window.Cancel();
        entered.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).Should().BeTrue();
        var closing = window.DisposeAsync().AsTask();

        window.IsCancellationRequested.Should().BeTrue();
        closing.IsCompleted.Should().BeFalse();
        release.Set();
        await closing.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        window.Cancel();
        Volatile.Read(ref callbacks).Should().Be(1);
    }
}
