using Kora.Application.Hosting;
using Kora.Application.Visuals;
using Kora.Core;
using Kora.Core.Conversation;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly PresenceActivityTracker presenceActivity = new();
    private IConversationExecutionFeed? presenceActivityFeed;

    /// <summary>The state the presence shows: the current response state, or running conversation work when settled.</summary>
    public AssistantState PresenceState => presenceActivity.Resolve(State);

    public void BindPresenceActivity(IConversationExecutionFeed feed)
    {
        ArgumentNullException.ThrowIfNull(feed);
        if (presenceActivityFeed is not null)
        {
            throw new InvalidOperationException("Presence activity is already bound to a conversation owner.");
        }
        presenceActivityFeed = feed;
        feed.RunningConversationChanged += OnRunningConversationChanged;
    }

    private void OnRunningConversationChanged(ConversationExecutionStatus observation) => uiDispatcher.Post(() =>
    {
        // The handler is subscribed only after binding, so the feed is always present here.
        if (!disposed && presenceActivity.Observe(observation, presenceActivityFeed!.IsExecutionProgressCurrent))
        {
            OnPropertyChanged(nameof(PresenceState));
        }
    });

    private void UnbindPresenceActivity()
    {
        if (presenceActivityFeed is { } feed)
        {
            feed.RunningConversationChanged -= OnRunningConversationChanged;
        }
    }
}
