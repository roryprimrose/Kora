using Kora.Application.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Commands;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    internal async Task ExecuteAnswerReviewVoiceAsync(AnswerReviewVoiceCommand command,
        SecurityAuditInitiator initiator, bool activationPrefixed)
    {
        if (disposed) { return; }
        var (origin, eligible) = CaptureSessionReviewInput(initiator, activationPrefixed);
        if (command.Reviewed is null || dispositionReviewPresenter is not { } presenter || !eligible())
        {
            ShowInformation("Answer review refused.", "Use original input and one selected retained answer with its current canonical Details open in private Sessions. Nothing was marked.");
            return;
        }
        try
        {
            var confirmed = false;
            await uiDispatcher.InvokeAsync(async () =>
                confirmed = await ExecuteSessionReviewDecisionAsync(presenter.CaptureAnswerReview(command), origin, eligible));
            if (!eligible()) { return; }
            ShowInformation(confirmed ? "Answer review updated." : "Answer review unconfirmed.",
                "Inspect the exact Sessions answer-review result. Opening an answer is not a review receipt; no automatic retry.");
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.SessionDispositionReviewFailed(logger, exception.GetType().Name);
            if (eligible())
            { ShowFailure("Answer review unavailable.", "The exact choice or readback is unavailable or changed. Inspect current Sessions state; no success or rollback is inferred."); }
        }
    }
}
