using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora.Application.Hosting;

public interface ISessionQueueCancellationReviewPresenter
{
    Task<bool> PrepareQueueCancellationAsync(SessionQueueCancellationReviewCommand command, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token);

    QueueCancellationDecision? CaptureQueueCancellationDecision(RequestOrigin origin);

    /// <summary>A frozen native review; readback alone never authorizes cancellation.</summary>
    public sealed record QueueCancellationDecision(Guid ReviewId, string Readback, Func<bool> IsCurrent,
        Func<bool, RequestOrigin, Func<bool>, CancellationToken, Task<bool>> Execute);
}
