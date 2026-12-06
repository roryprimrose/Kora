using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora.Application.Hosting;

/// <summary>Controls exact reviews in the existing private Sessions owner.</summary>
public interface ISessionDispositionReviewPresenter
{
    /// <summary>Returns whether the exact preview was displayed, without confirming or removing anything.</summary>
    Task<bool> ReviewDispositionAsync(SessionDispositionReviewCommand command, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token);

    SessionReviewDecision? CaptureDispositionConfirmation(SessionDispositionReviewCommand command) => null;

    /// <summary>Opens one exact retention application preview without applying its policy or action.</summary>
    Task<bool> ReviewRetentionApplyAsync(SessionDispositionReviewCommand command, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token) => Task.FromResult(false);

    /// <summary>Captures only the matching current single-use retention application.</summary>
    SessionReviewDecision? CaptureRetentionApplyConfirmation(SessionDispositionReviewCommand command) => null;

    SessionReviewDecision? CaptureAnswerReview(AnswerReviewVoiceCommand command) => null;

    public sealed record SessionReviewDecision(string Readback, Func<bool> IsCurrent,
        Func<RequestOrigin, Func<bool>, CancellationToken, Task<bool>> Execute)
    {
        /// <summary>Records successful exact readback, not consent to execute.</summary>
        public Action? ReadbackCompleted { get; init; }
    }
}
