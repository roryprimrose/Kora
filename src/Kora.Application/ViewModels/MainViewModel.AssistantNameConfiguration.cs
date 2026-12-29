using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Core.Auditing;
using Kora.Core.Configuration;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly AssistantNameConfigurationService assistantNameConfiguration;
    private bool isAssistantNameAvailable = true;

    public AsyncCommand ResetAssistantNameCommand { get; }
    public string AssistantNameConfigurationDescription
    {
        get
        {
            var current = assistantNameConfiguration.Get();
            return current.IsAvailable
                ? "The name shown on screen, used when speaking, and said before voice commands. "
                    + $"Use 1–{AssistantNameOption.MaximumWordCount} words, up to {AssistantNameOption.MaximumLength} characters. "
                    + "If listening is on, it stays on with the new name. The wake word only works with the name Kora."
                : "The assistant name couldn’t be read. " + current.Recovery;
        }
    }

    private void OnAssistantNameConfigurationChanged(object? sender, EventArgs args)
    {
        var current = assistantNameConfiguration.Get();
        if (!current.IsAvailable || !string.Equals(current.Name, AssistantName, StringComparison.Ordinal))
        {
            HoldVoiceInput("Microphone closed · assistant name changed or unavailable; use Enable listening");
        }
        uiDispatcher.Post(SynchronizeAssistantNameConfiguration);
    }

    private void SynchronizeAssistantNameConfiguration()
    {
        if (disposed) { return; }
        var current = assistantNameConfiguration.Get();
        isAssistantNameAvailable = current.IsAvailable;
        if (current.IsAvailable) { ApplyAssistantNameState(current.Name!); }
        else { AssistantNameSettingStatus = current.Recovery!; }
        OnPropertyChanged(nameof(AssistantNameConfigurationDescription));
        OnPropertyChanged(nameof(SpeechInputProfiles));
        OnPropertyChanged(nameof(SpeechInputResources));
        NotifySpeechInputChoices();
        OnPropertyChanged(nameof(SpeechInputStatus));
        OnPropertyChanged(nameof(IsVoiceActivationAvailable));
        NotifyWakeWord();
        NotifyVoiceEnablementChanged();
    }

    public Task SetAssistantNameAsync(string value,
        SecurityAuditInitiator initiator = SecurityAuditInitiator.LocalUser) =>
        ApplyAssistantNameProposalAsync(assistantNameConfiguration.Propose(value,
            assistantNameConfiguration.Get().Revision, CallPolicyRevision, OriginalOrigin(initiator), initiator));

    private Task ResetAssistantNameAsync() =>
        ApplyAssistantNameProposalAsync(assistantNameConfiguration.ProposeReset(
            assistantNameConfiguration.Get().Revision, CallPolicyRevision,
            OriginalOrigin(), SecurityAuditInitiator.LocalUser));

    private async Task RetireAssistantNameCaptureAsync()
    {
        var needsStop = IsVoiceEnabled || IsListening || !voiceRecognition.IsCaptureQuiescent;
        HoldVoiceInput("Microphone closed · assistant name changed; use Enable listening");
        if (needsStop) { await StopListeningAsync(); }
        if (!voiceRecognition.IsCaptureQuiescent)
        {
            throw new InvalidOperationException("Capture shutdown is not confirmed. Repair input before changing the name.");
        }
    }

    private async Task ApplyAssistantNameProposalAsync(AssistantNameProposal proposal,
        CancellationToken cancellationToken = default)
    {
        // The rename closes capture so no old-name command can run; listening that was on resumes afterwards under
        // the same consent and readiness checks as startup. Listening that was off stays off.
        var resumeListening = IsVoiceEnabled;
        var result = await assistantNameConfiguration.ApplyAsync(proposal, communicationPolicy,
            () => IsCallMutationHostEligible && !IsBusy, RetireAssistantNameCaptureAsync, cancellationToken);
        SynchronizeAssistantNameConfiguration();
        if (!result.Succeeded)
        {
            AssistantNameSettingStatus = result.Error!;
            ShowSettingFailure(proposal.Initiator, AssistantNameOption.Id,
                string.Equals(result.Reason, "invalid-name", StringComparison.Ordinal) ? "The assistant name is invalid."
                : string.Equals(result.Reason, "capture-stop-failed", StringComparison.Ordinal) ? "The assistant name could not be changed."
                : "The assistant name could not be saved.", result.Error!,
                [string.Equals(result.Reason, "capture-stop-failed", StringComparison.Ordinal)
                    ? new(ResponseActionKind.OpenSettings, "Review microphone recovery", "settings.speech-audio.input")
                    : new(ResponseActionKind.OpenSettings, "Review my name", "settings.speech-audio.input.name")]);
        }
        else if (result.Changed)
        {
            // Queued after the rename's own hold update, so that update cannot overwrite the resumed state.
            if (resumeListening) { await uiDispatcher.InvokeAsync(() => StartListeningAsync(announceReadiness: false)); }
            if (resumeListening && !IsVoiceEnabled) { return; }
            if (!resumeListening && CompleteSettingsEdit(proposal.Initiator, AssistantNameOption.Id)) { return; }
            ShowSuccess($"My name is now {AssistantName}.", $"Use {AssistantName} when speaking to me."
                + (resumeListening ? " Listening is still on." : string.Empty));
        }
        else
        {
            AssistantNameInput = AssistantName;
            CompleteSettingsEdit(proposal.Initiator, AssistantNameOption.Id);
        }
    }

    internal async Task ExecuteAssistantNameCommandAsync(
        AssistantNameCommand command, SecurityAuditInitiator initiator)
    {
        if (command.Operation == AppearanceCommandOperation.Clarify)
        {
            ShowInformation("Clarify the assistant setting.", command.Error!);
            return;
        }
        var current = assistantNameConfiguration.Get();
        if (command.Operation is AppearanceCommandOperation.List or AppearanceCommandOperation.Get)
        {
            ShowInformation("Assistant display/PTT command-prefix setting.",
                DescribeAssistantName(current) + Environment.NewLine + AssistantNameCommand.Syntax);
            return;
        }
        var proposal = command.Operation == AppearanceCommandOperation.Reset
            ? assistantNameConfiguration.ProposeReset(current.Revision, CallPolicyRevision, OriginalOrigin(initiator), initiator)
            : assistantNameConfiguration.Propose(command.Value!, current.Revision, CallPolicyRevision, OriginalOrigin(initiator), initiator);
        await ApplyAssistantNameProposalAsync(proposal);
    }

    private static string DescribeAssistantName(AssistantNameConfigurationState current) =>
        $"schema {AssistantNameOption.SchemaVersion}; {AssistantNameOption.Id} (spoken: {AssistantNameOption.SpokenName}) = {current.Name ?? "unavailable"}; "
        + $"{AssistantNameOption.Type}; default {AssistantNameOption.Default}; 1-{AssistantNameOption.MaximumWordCount} words, 1-{AssistantNameOption.MaximumLength} UTF-16 characters after whitespace normalization; "
        + $"{AssistantNameOption.Scope}; {AssistantNameOption.Effect}; {AssistantNameOption.Availability}; {AssistantNameOption.Confirmation}; {AssistantNameOption.ApplicationTiming}; reset: {AssistantNameOption.ResetEffect}; revision {current.Revision}; "
        + (current.IsSaved ? "source: saved device-local assistant-name preference. " : "source: unsaved domain default. ") + current.Recovery;
}
