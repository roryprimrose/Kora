using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core;
using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Presence_shows_running_conversation_work_only_after_ui_delivery_and_keeps_response_state()
    {
        var f = await Fixture.CreateInitializedAsync();
        var feed = new ConversationExecutionFeed();
        f.ViewModel.BindPresenceActivity(feed);
        var changes = new List<string?>();
        f.ViewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        var settled = f.ViewModel.State;
        settled.Should().BeOneOf(AssistantState.Information, AssistantState.Success);
        f.ViewModel.CanAutoHidePresence.Should().BeTrue();
        var turn = PresenceTurn();

        f.Dispatcher.DeferPosts = true;
        feed.Raise(new(turn, ConversationExecutionPhase.Running));
        f.ViewModel.PresenceState.Should().Be(settled, "observations apply only on the UI dispatcher");
        f.Dispatcher.FlushPosts();

        f.ViewModel.PresenceState.Should().Be(AssistantState.Executing);
        f.ViewModel.State.Should().Be(settled, "running work does not replace the current response");
        f.ViewModel.CanAutoHidePresence.Should().BeFalse("executing work suspends presence auto-hide");
        changes.Should().Contain(nameof(f.ViewModel.PresenceState));

        f.ViewModel.ReportHostInteractionFailure("Presence test failure.");
        f.ViewModel.PresenceState.Should().Be(AssistantState.Failure, "an unacknowledged failure is never masked");

        changes.Clear();
        feed.Raise(new(turn, ConversationExecutionPhase.Terminal));
        f.Dispatcher.FlushPosts();
        changes.Should().Contain(nameof(f.ViewModel.PresenceState));
        f.ViewModel.PresenceState.Should().Be(AssistantState.Failure);
    }

    [Fact]
    public async Task Retired_running_observation_does_not_leave_the_presence_executing()
    {
        var f = await Fixture.CreateInitializedAsync();
        var feed = new ConversationExecutionFeed();
        f.ViewModel.BindPresenceActivity(feed);
        var turn = PresenceTurn();
        feed.Raise(new(turn, ConversationExecutionPhase.Running));
        f.ViewModel.PresenceState.Should().Be(AssistantState.Executing);

        feed.Current = false;
        feed.Raise(new(turn, ConversationExecutionPhase.Running));

        f.ViewModel.PresenceState.Should().Be(f.ViewModel.State);
    }

    [Fact]
    public async Task Presence_activity_binds_once_and_disposal_stops_delivery()
    {
        var f = await Fixture.CreateInitializedAsync();
        var feed = new ConversationExecutionFeed();
        var missing = () => f.ViewModel.BindPresenceActivity(null!);
        missing.Should().Throw<ArgumentNullException>();
        f.ViewModel.BindPresenceActivity(feed);
        var again = () => f.ViewModel.BindPresenceActivity(new ConversationExecutionFeed());
        again.Should().Throw<InvalidOperationException>();
        var settled = f.ViewModel.State;

        f.Dispatcher.DeferPosts = true;
        feed.Raise(new(PresenceTurn(), ConversationExecutionPhase.Running));
        f.ViewModel.Dispose();
        f.Dispatcher.FlushPosts();

        f.ViewModel.PresenceState.Should().Be(settled, "a late observation after disposal is not presented");
        feed.Subscribers.Should().Be(0);
    }

    [Fact]
    public async Task Disposing_without_presence_activity_binding_is_safe()
    {
        var f = await Fixture.CreateInitializedAsync();

        var dispose = () => f.ViewModel.Dispose();

        dispose.Should().NotThrow();
    }

    private static ConversationCancellationTarget PresenceTurn()
    {
        var request = new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()), RequestOrigin.LocalUi);
        return new(Guid.NewGuid(), request, new(1), new(1), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(5));
    }

    private sealed class ConversationExecutionFeed : IConversationExecutionFeed
    {
        public event Action<ConversationExecutionStatus>? RunningConversationChanged;

        public bool Current { get; set; } = true;

        public int Subscribers => RunningConversationChanged?.GetInvocationList().Length ?? 0;

        public bool IsExecutionProgressCurrent(ConversationExecutionStatus observation) => Current;

        public void Raise(ConversationExecutionStatus observation) => RunningConversationChanged?.Invoke(observation);
    }
}
