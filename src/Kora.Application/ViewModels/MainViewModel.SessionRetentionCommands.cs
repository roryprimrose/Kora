using Kora.Application.Hosting;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private RetentionCommandBinding? sessionRetentionCommands;

    private sealed record RetentionCommandBinding(SessionRetentionCommandService Service,
        Func<SessionRetentionReview, Func<bool>, CancellationToken, Task> Open);

    public void BindSessionRetentionCommands(SessionRetentionCommandService service,
        Func<SessionRetentionReview, Func<bool>, CancellationToken, Task> openNativeReview)
    {
        sessionRetentionCommands?.Service.Retire();
        sessionRetentionCommands = new(service, openNativeReview);
    }

    private async Task<SessionCommandResult> ExecuteSessionRetentionCommandAsync(SessionCommand command, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token)
    {
        var binding = sessionRetentionCommands
            ?? throw new InvalidOperationException("The exact retention command service and native review surface are unavailable.");
        var result = await binding.Service.ExecuteAsync(command, origin, admitted, binding.Open, token,
            (text, current, cancellation) => SpeakExactQuestionAsync(text,
                () => ReferenceEquals(binding, sessionRetentionCommands) && admitted() && current()
                    && IsHostInputEligible && voiceOwnershipEligible() && !IsProtectedCall,
                cancellation));
        if (command.Operation != SessionCommandOperation.RetentionReview || origin != RequestOrigin.ActivatedVoice
            || !AreConversationalRepliesEnabled || result.RetentionReview is not { } review)
        { return result; }
        var target = command.SessionId!.Value.ToString("D") + " " + review.Id.ToString("D");
        return await binding.Service.ExecuteAsync(command with
        {
            Operation = SessionCommandOperation.RetentionConfirm,
            RetentionReviewId = review.Id,
        }, origin, admitted, binding.Open, token, async (text, current, cancellation) =>
        {
            var reply = await SpeakExactQuestionAsync(text,
                () => ReferenceEquals(binding, sessionRetentionCommands) && admitted() && current()
                    && IsHostInputEligible && voiceOwnershipEligible() && !IsProtectedCall,
                new("session retention confirm " + target, "session retention cancel " + target), cancellation);
            if (reply != true)
            { throw new OperationCanceledException("Exact retention reply was cancelled, absent or refused. No hold changed."); }
        });
    }

    private void RetireSessionCommandReviews()
    {
        RetirePendingClearInput();
        RetireSpeechSummarySuggestions();
        sessionRequests?.Retire();
        sessionPermissionCommands?.Retire();
        SetForegroundRequestReview(null);
        sessionRetentionCommands?.Service.Retire();
        conversationSearchCommands?.Retire();
        remainingWorkCommands?.Retire();
        remainingWorkPresentation = Guid.Empty;
    }
}
