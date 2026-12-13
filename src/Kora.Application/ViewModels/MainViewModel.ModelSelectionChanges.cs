using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private ModelChangeWorkflow? modelChanges;
    public delegate Task RequestOnlyModelCommandHandler(ModelChangeCommand command, RequestOrigin origin,
        Func<bool> admitted, Func<string, Func<bool>, CancellationToken, Task>? readback, CancellationToken token);
    private RequestOnlyModelCommandHandler? requestOnlyModelCommands;
    public void BindRequestOnlyModelCommands(RequestOnlyModelCommandHandler? handler) => requestOnlyModelCommands = handler;

    /// <summary>"This chat" is the chat in front; a spoken request can also address the last selected chat. Never the app default.</summary>
    private ForegroundConversationTarget? ChatTarget(RequestOrigin origin) =>
        Volatile.Read(ref foregroundConversationTarget) is { IsCurrent: true } foreground ? foreground
            : origin == RequestOrigin.ActivatedVoice && Volatile.Read(ref lastSelectedConversationTarget) is { IsResourceCurrent: true } last
                ? last : null;

    internal async Task ExecuteModelChangeAsync(ModelChangeCommand command, SecurityAuditInitiator initiator,
        CancellationToken token = default)
    {
        if (disposed) { return; }
        if (command.IsRequestOnly)
        {
            modelChanges?.Retire();
            var inputOrigin = OriginalOrigin(initiator);
            var current = CaptureConfigurationControlEligibility(inputOrigin);
            if (initiator is not (SecurityAuditInitiator.LocalUser or SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
                || foregroundConversationTarget is not { IsCurrent: true } || requestOnlyModelCommands is not { } handler)
            {
                ShowInformation("Request-only model not selected.",
                    "Open a conversation and enter your message before choosing a model for this request only. Nothing was sent.");
                return;
            }
            await handler(command, inputOrigin, () => !disposed && current()
                && (inputOrigin != RequestOrigin.ActivatedVoice || !IsProtectedCall),
                inputOrigin == RequestOrigin.ActivatedVoice
                    ? (text, eligible, cancellation) => SpeakExactQuestionAsync(text, eligible, cancellation)
                    : null, token);
            return;
        }
        var workflow = modelChanges ??= new(sessionProviderConfiguration, providerProfileConfiguration, pinnedModels);
        var origin = OriginalOrigin(initiator);
        var remainsEligible = CaptureConfigurationControlEligibility(origin);
        var target = ChatTarget(origin);
        bool Eligible() => !disposed && remainsEligible() && (target is null || target.IsResourceCurrent);
        try
        {
            var outcome = command.Kind switch
            {
                ModelChangeKind.Confirm => await workflow.ConfirmAsync(target?.Entry.Authority.SessionId, origin, initiator,
                    CallPolicyRevision, communicationPolicy, Eligible, token),
                ModelChangeKind.Cancel => workflow.Cancel(),
                _ => await workflow.ReviewAsync(command, target?.Entry.Authority.SessionId, origin, Eligible, token),
            };
            if (outcome.Pending && origin == RequestOrigin.ActivatedVoice)
            {
                // Complete readback is required; forbidden or interrupted speech retires the review.
                await SpeakExactQuestionAsync(outcome.Text, Eligible, token);
                Transcript = outcome.Text;
                return;
            }
            ShowInformation(outcome.Title, outcome.Text);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or InvalidDataException
            or UnauthorizedAccessException or OperationCanceledException or TimeoutException or HttpRequestException)
        {
            workflow.Retire();
            ApplicationLog.Error(logger, exception, "Reviewing or applying a model change");
            if (!disposed)
            {
                ShowFailure("Model not changed.", "The cause is unknown." + (command.Kind == ModelChangeKind.Confirm
                    ? " Check the session's model and Settings before trying again; nothing was retried." : " Nothing was changed."),
                    actions: [new(ResponseActionKind.OpenSettings, "Open AI services", "settings.providers")]);
            }
        }
        finally
        {
            if (providerProfileConfiguration is not null) { SynchronizeProviderProfileConfiguration(); }
        }
    }
}
