using Kora.Core.Hosting;

namespace Kora.Application.Hosting;

/// <summary>Opens the source management window for one exact Active conversation, without using a source.</summary>
public interface ISessionKnowledgeSourceOpener
{
    /// <summary>Returns after the exact window is presented, with original-channel admission and optional spoken readback.</summary>
    /// <param name="session">The exact conversation identity.</param>
    /// <param name="origin">The original requesting channel.</param>
    /// <param name="admitted">The current host admission.</param>
    /// <param name="readback">The complete navigation readback, or <c>null</c> for native interaction.</param>
    /// <param name="token">Cancellation of the opening operation.</param>
    Task OpenAsync(HostId<SessionIdentity> session, RequestOrigin origin, Func<bool> admitted,
        Func<string, Func<bool>, CancellationToken, Task>? readback, CancellationToken token);
}
