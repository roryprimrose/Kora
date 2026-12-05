using AwesomeAssertions;

using Kora.Core.Platform;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class DispatcherTurnSessionControllerTests
{
    [Fact]
    public void One_turn_reuses_one_live_query_and_the_next_turn_queries_again()
    {
        var live = new CountingSession { Unlocked = true };
        var pending = new List<Action>();
        var session = new DispatcherTurnSessionController(live, static () => true, pending.Add);

        session.IsCurrentSessionUnlocked().Should().BeTrue();
        live.Unlocked = false;
        session.IsCurrentSessionUnlocked().Should().BeTrue("the rest of the turn reuses its observation");
        live.Calls.Should().Be(1);

        var endTurn = pending.Should().ContainSingle().Subject;
        endTurn();
        session.IsCurrentSessionUnlocked().Should().BeFalse("a later turn observes the lock");
        live.Calls.Should().Be(2);
    }

    [Fact]
    public void Other_threads_always_query_live()
    {
        var live = new CountingSession { Unlocked = true };
        var pending = new List<Action>();
        var session = new DispatcherTurnSessionController(live, static () => false, pending.Add);

        session.IsCurrentSessionUnlocked().Should().BeTrue();
        live.Unlocked = false;
        session.IsCurrentSessionUnlocked().Should().BeFalse();
        live.Calls.Should().Be(2);
        pending.Should().BeEmpty();
    }

    [Fact]
    public void A_failed_query_is_not_reused()
    {
        var live = new CountingSession { Failure = new InvalidOperationException("Session state unavailable.") };
        var pending = new List<Action>();
        var session = new DispatcherTurnSessionController(live, static () => true, pending.Add);

        FluentActions.Invoking(session.IsCurrentSessionUnlocked).Should().Throw<InvalidOperationException>();
        live.Failure = null;
        live.Unlocked = true;
        session.IsCurrentSessionUnlocked().Should().BeTrue();
        live.Calls.Should().Be(2);
    }

    [Fact]
    public async Task The_ui_dispatcher_turn_ends_before_the_next_dispatcher_job()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var live = new CountingSession { Unlocked = true };
            var session = DispatcherTurnSessionController.ForUiDispatcher(live);
            session.IsCurrentSessionUnlocked().Should().BeTrue();
            session.IsCurrentSessionUnlocked().Should().BeTrue();
            live.Calls.Should().Be(1);
            live.Unlocked = false;
            var observedInNextJob = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(session.IsCurrentSessionUnlocked,
                Avalonia.Threading.DispatcherPriority.Background);
            observedInNextJob.Should().BeFalse("a later dispatcher job queries the session again");
            var offThread = await Task.Run(session.IsCurrentSessionUnlocked);
            offThread.Should().BeFalse();
            live.Calls.Should().Be(3);
        });
    }

    private sealed class CountingSession : ISessionController
    {
        internal bool Unlocked { get; set; }
        internal Exception? Failure { get; set; }
        internal int Calls { get; private set; }

        public bool IsCurrentSessionUnlocked()
        {
            Calls++;
            if (Failure is not null) { throw Failure; }
            return Unlocked;
        }
    }
}
