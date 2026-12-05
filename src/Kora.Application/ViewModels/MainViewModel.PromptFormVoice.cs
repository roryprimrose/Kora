using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public sealed record PromptFormCommandTarget(
        Func<bool> OwnsControlInput,
        Func<PromptFormVoiceCommand, RequestOrigin, Func<bool>,
            Func<string, Func<bool>, CancellationToken, Task>, Task<string>> Execute);

    private PromptFormCommandTarget? promptFormCommands;
    private bool promptFormCommandPending;

    public void BindPromptFormCommands(PromptFormCommandTarget? target) => promptFormCommands = target;

    public bool IsPromptFormControlInput => promptFormCommands?.OwnsControlInput() == true
        && PromptFormVoiceCommand.Parse(CommandText, AssistantName) is not null;

    internal async Task ExecutePromptFormVoiceCommandAsync(PromptFormVoiceCommand command, string input,
        SecurityAuditInitiator initiator)
    {
        const string refused = "Prompt form command refused or unconfirmed. Use the exact open owned-v2 form; no automatic submission or retry.";
        var target = promptFormCommands;
        var origin = OriginalOrigin(initiator);
        var name = assistantNameConfiguration.Get().Revision;
        var call = CallPolicyRevision;
        var owner = auditImpactOwnerRevision();
        bool Admitted() => !disposed && CanRevealPrivatePresentation && IsHostInputEligible
            && !IsResponseInteractionPending && composerDictation?.IsActive != true && promptInputVoice?.IsActive != true
            && questionVoiceReplies?.IsActive != true && activeCustomizationVoice is null
            && !IsProtectedCall && call == CallPolicyRevision && owner == auditImpactOwnerRevision()
            && name == assistantNameConfiguration.Get().Revision && ReferenceEquals(target, promptFormCommands)
            && (origin != RequestOrigin.ActivatedVoice || HasVoiceConsent && IsVoiceEnabled && voiceOwnershipEligible());
        if (promptFormCommandPending) { Transcript = refused; return; }
        if (command.Action is null || target is null || !target.OwnsControlInput() || !isAssistantNameAvailable
            || initiator is not (SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || (origin == RequestOrigin.ActivatedVoice) != (initiator == SecurityAuditInitiator.VoiceCommand)
            || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(input) || !Admitted())
        { Transcript = refused; return; }
        promptFormCommandPending = true;
        try
        {
            await HostRequestRunner.RunAsync(origin, async () =>
                Transcript = await target.Execute(command, origin, Admitted, SpeakExactQuestionAsync));
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Controlling the exact prompt form");
            Transcript = refused;
        }
        finally { promptFormCommandPending = false; }
    }
}
