using AwesomeAssertions;

using Kora.Application.Visuals;
using Kora.Core;
using Kora.Core.Configuration;
using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests.Visuals;

public sealed class PresenceActivityTrackerTests
{
    private static readonly Func<ConversationExecutionStatus, bool> Current = _ => true;
    private static readonly Func<ConversationExecutionStatus, bool> Retired = _ => false;

    [Theory]
    [InlineData(ConversationExecutionPhase.Running)]
    [InlineData(ConversationExecutionPhase.Cancelling)]
    [InlineData(ConversationExecutionPhase.Completing)]
    public void Owned_work_until_terminal_shows_executing(ConversationExecutionPhase phase)
    {
        var tracker = new PresenceActivityTracker();

        tracker.Observe(Status(Turn(), phase), Current).Should().BeTrue();

        tracker.Activity.Should().Be(PresenceWorkActivity.Executing);
        tracker.Resolve(AssistantState.Information).Should().Be(AssistantState.Executing);
        tracker.Resolve(AssistantState.Success).Should().Be(AssistantState.Executing);
    }

    [Theory]
    [InlineData(ConversationExecutionPhase.Terminal)]
    [InlineData(ConversationExecutionPhase.Unconfirmed)]
    [InlineData(ConversationExecutionPhase.Waiting)]
    public void Terminal_unconfirmed_and_queued_observations_end_the_executing_signal(ConversationExecutionPhase phase)
    {
        var tracker = new PresenceActivityTracker();
        var turn = Turn();
        tracker.Observe(Status(turn, ConversationExecutionPhase.Running), Current);

        tracker.Observe(Status(NextTurn(turn), phase), _ => false).Should().BeTrue();

        tracker.Activity.Should().Be(PresenceWorkActivity.None);
        tracker.Resolve(AssistantState.Information).Should().Be(AssistantState.Information);
    }

    [Fact]
    public void Running_turn_awaiting_a_check_in_answer_shows_waiting_until_answered()
    {
        var tracker = new PresenceActivityTracker();
        var turn = Turn();
        tracker.Observe(Status(turn, ConversationExecutionPhase.Running), Current);

        tracker.Observe(Status(turn, ConversationExecutionPhase.Running, CheckIn()), Current).Should().BeTrue();
        tracker.Activity.Should().Be(PresenceWorkActivity.AwaitingCheckIn);
        tracker.Resolve(AssistantState.Information).Should().Be(AssistantState.Waiting);

        tracker.Observe(Status(turn, ConversationExecutionPhase.Running), Current).Should().BeTrue();
        tracker.Activity.Should().Be(PresenceWorkActivity.Executing);
    }

    [Fact]
    public void Retired_running_observation_is_not_reported_as_executing()
    {
        var tracker = new PresenceActivityTracker();
        var turn = Turn();
        tracker.Observe(Status(turn, ConversationExecutionPhase.Running), Current);

        tracker.Observe(Status(turn, ConversationExecutionPhase.Running), Retired).Should().BeTrue();

        tracker.Activity.Should().Be(PresenceWorkActivity.None);
    }

    [Fact]
    public void Late_earlier_phase_of_the_same_turn_is_ignored()
    {
        var tracker = new PresenceActivityTracker();
        var turn = Turn();
        tracker.Observe(Status(turn, ConversationExecutionPhase.Completing), Current);

        tracker.Observe(Status(turn, ConversationExecutionPhase.Waiting), Current).Should().BeFalse();
        tracker.Observe(Status(turn, ConversationExecutionPhase.Running, CheckIn()), Current).Should().BeFalse();

        tracker.Activity.Should().Be(PresenceWorkActivity.Executing);
    }

    [Fact]
    public void Previous_turns_late_terminal_cannot_clear_a_still_running_turn()
    {
        var tracker = new PresenceActivityTracker();
        var previous = Turn();
        var next = NextTurn(previous);
        tracker.Observe(Status(next, ConversationExecutionPhase.Running), Current);

        tracker.Observe(Status(previous, ConversationExecutionPhase.Terminal), Current).Should().BeFalse();
        tracker.Activity.Should().Be(PresenceWorkActivity.Executing);

        tracker.Observe(Status(previous, ConversationExecutionPhase.Terminal), Retired).Should().BeTrue();
        tracker.Activity.Should().Be(PresenceWorkActivity.None);
    }

    [Fact]
    public void Activity_aggregates_sessions_and_any_check_in_takes_priority()
    {
        var tracker = new PresenceActivityTracker();
        var first = Turn();
        var second = Turn();
        tracker.Observe(Status(first, ConversationExecutionPhase.Running), Current);

        tracker.Observe(Status(second, ConversationExecutionPhase.Running, CheckIn()), Current).Should().BeTrue();
        tracker.Activity.Should().Be(PresenceWorkActivity.AwaitingCheckIn);

        tracker.Observe(Status(second, ConversationExecutionPhase.Terminal), Current).Should().BeTrue();
        tracker.Activity.Should().Be(PresenceWorkActivity.Executing);

        tracker.Observe(Status(first, ConversationExecutionPhase.Cancelling), Current).Should().BeFalse();
        tracker.Activity.Should().Be(PresenceWorkActivity.Executing);
    }

    [Fact]
    public void A_new_turn_in_the_same_session_replaces_the_previous_observation()
    {
        var tracker = new PresenceActivityTracker();
        var previous = Turn();
        tracker.Observe(Status(previous, ConversationExecutionPhase.Completing), Current);
        var reusedLease = previous with
        {
            Request = new HostRequest(new(Guid.NewGuid()), previous.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi),
        };

        tracker.Observe(Status(reusedLease, ConversationExecutionPhase.Running, CheckIn()), Current).Should().BeTrue();
        tracker.Activity.Should().Be(PresenceWorkActivity.AwaitingCheckIn);

        tracker.Observe(Status(NextTurn(previous), ConversationExecutionPhase.Running), Current).Should().BeTrue();
        tracker.Activity.Should().Be(PresenceWorkActivity.Executing);
    }

    [Theory]
    [InlineData(AssistantState.Hidden)]
    [InlineData(AssistantState.Listening)]
    [InlineData(AssistantState.Calculating)]
    [InlineData(AssistantState.Waiting)]
    [InlineData(AssistantState.Failure)]
    public void Active_input_failures_and_explicit_hiding_keep_priority_over_running_work(AssistantState response)
    {
        var tracker = new PresenceActivityTracker();
        tracker.Observe(Status(Turn(), ConversationExecutionPhase.Running, CheckIn()), Current);

        tracker.Resolve(response).Should().Be(response);
    }

    [Fact]
    public void Null_inputs_are_rejected()
    {
        var tracker = new PresenceActivityTracker();

        var missingObservation = () => tracker.Observe(null!, Current);
        var missingCurrency = () => tracker.Observe(Status(Turn(), ConversationExecutionPhase.Running), null!);

        missingObservation.Should().Throw<ArgumentNullException>();
        missingCurrency.Should().Throw<ArgumentNullException>();
    }

    private static ConversationCancellationTarget Turn()
    {
        var request = new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()), RequestOrigin.LocalUi);
        var created = DateTimeOffset.UnixEpoch;
        return new(Guid.NewGuid(), request, new(1), new(1), created, created.AddMinutes(5));
    }

    private static ConversationCancellationTarget NextTurn(ConversationCancellationTarget previous) => previous with
    {
        LeaseId = Guid.NewGuid(),
        Request = new HostRequest(new(Guid.NewGuid()), previous.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi),
    };

    private static ConversationExecutionStatus Status(ConversationCancellationTarget target, ConversationExecutionPhase phase,
        ConversationCheckIn? checkIn = null) => new(target, phase, CheckIn: checkIn);

    private static ConversationCheckIn CheckIn() =>
        new(Guid.NewGuid(), OrdinaryTurnDeadline.Default, TimeSpan.FromMinutes(1));
}
