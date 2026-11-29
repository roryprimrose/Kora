namespace Kora.Application.Hosting;

/// <summary>What happened to earlier running work after a Stop and send prompt was accepted.</summary>
public enum ConversationStopOutcome
{
    /// <summary>The prompt was queued; nothing was asked to stop.</summary>
    NotRequested,

    /// <summary>No earlier turn of this conversation was dispatching, so the prompt runs next without stopping anything.</summary>
    NothingRunning,

    /// <summary>Cancellation of the earlier turn was accepted; it is joining before the prompt runs.</summary>
    Stopped,

    /// <summary>The prompt was accepted, but cancellation of the earlier turn was not accepted; it continues first.</summary>
    NotStopped,
}
