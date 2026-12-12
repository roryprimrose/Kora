using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Core.Auditing;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Communication;
using Kora.Core.Configuration;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

// Each Settings row's actions menu offers Reset; these restore settings that had no reset of their own.
public sealed partial class MainViewModel
{
    public AsyncCommand ResetForegroundPttCommand { get; private set; } = null!;
    public AsyncCommand ResetGlobalPttCommand { get; private set; } = null!;
    public AsyncCommand ResetQueueResponseModeCommand { get; private set; } = null!;
    public AsyncCommand ResetTaskResponseModeCommand { get; private set; } = null!;
    public AsyncCommand ResetMutedOutputFallbackCommand { get; private set; } = null!;
    public AsyncCommand ResetNewSessionPermissionCommand { get; private set; } = null!;
    public AsyncCommand ResetCallQuietCommand { get; private set; } = null!;
    public AsyncCommand ResetCallVoiceActivationCommand { get; private set; } = null!;
    public AsyncCommand ResetSpokenApprovalsCommand { get; private set; } = null!;
    public AsyncCommand ResetLocalModelsCommand { get; private set; } = null!;
    public AsyncCommand ResetHostedModelsCommand { get; private set; } = null!;
    public AsyncCommand ResetAutomaticVoiceRepliesCommand { get; private set; } = null!;
    public AsyncCommand ResetResponseVisibilityCommand { get; private set; } = null!;
    public AsyncCommand ResetPromptSubmissionCommand { get; private set; } = null!;
    public AsyncCommand ResetEnterSubmitsCommand { get; private set; } = null!;
    public AsyncCommand ResetRoutingAdviceCommand { get; private set; } = null!;

    private void InitializeSettingResets()
    {
        ResetForegroundPttCommand = CreateSettingCommand(() => ExecuteForegroundPttCommandAsync(
            new(AppearanceCommandOperation.Reset, ForegroundPttShortcut.Unassigned), SecurityAuditInitiator.LocalUser));
        ResetGlobalPttCommand = CreateSettingCommand(() => ExecuteForegroundPttCommandAsync(
            new(AppearanceCommandOperation.Reset, GlobalShortcut: GlobalPttShortcut.Unassigned, IsGlobal: true),
            SecurityAuditInitiator.LocalUser));
        ResetQueueResponseModeCommand = CreateSettingCommand(() =>
        {
            QueueResponseModeOption = ResponseModeOverrideOptions[0];
            return Task.CompletedTask;
        });
        ResetTaskResponseModeCommand = CreateSettingCommand(() =>
        {
            TaskResponseModeOption = ResponseModeOverrideOptions[0];
            return Task.CompletedTask;
        });
        ResetMutedOutputFallbackCommand = CreateSettingCommand(() =>
        {
            FallbackToVisualWhenOutputMuted = true;
            return Task.CompletedTask;
        });
        ResetNewSessionPermissionCommand = CreateSettingCommand(() =>
        {
            NewSessionPermission = (int)SessionPermissionLevel.ReviewAll;
            return Task.CompletedTask;
        });
        ResetCallQuietCommand = CreateSettingCommand(() => ShowVisualTextDuringCalls == CallAwareSettings.Default.ShowVisualTextDuringCalls
            ? Task.CompletedTask
            : SetShowVisualTextDuringCallsAsync(CallAwareSettings.Default.ShowVisualTextDuringCalls));
        // Voice activation is on by default, and turning it on runs its review and confirmation.
        ResetCallVoiceActivationCommand = CreateSettingCommand(() =>
            AllowVoiceActivationDuringCalls ? Task.CompletedTask : TurnCallVoiceActivationOnAsync());
        ResetSpokenApprovalsCommand = CreateSettingCommand(() =>
            AreSpokenApprovalsAllowedDuringCalls ? ApplySpokenApprovalsAsync() : Task.CompletedTask);
        ResetLocalModelsCommand = CreateSettingCommand(() =>
        {
            LocalModelsEnabled = ModelExecutionSettings.Default.LocalModelsEnabled;
            return Task.CompletedTask;
        });
        ResetHostedModelsCommand = CreateSettingCommand(() =>
        {
            HostedModelsEnabled = ModelExecutionSettings.Default.HostedModelsEnabled;
            return Task.CompletedTask;
        });
        // These settings bind their services later, so their resets exist from the start and do nothing until then.
        // Automatic voice replies, which include spoken send or cancel, are on by default.
        ResetAutomaticVoiceRepliesCommand = CreateSettingCommand(() =>
            CanChangeConversationalReplies ? SetConversationalRepliesAsync(true) : Task.CompletedTask);
        ResetRoutingAdviceCommand = CreateSettingCommand(() =>
            CanChangeRoutingAdvice ? SetRoutingAdviceAsync(false) : Task.CompletedTask);
        // Visibility and its hide delay share one Settings row, so its reset restores both.
        ResetResponseVisibilityCommand = CreateSettingCommand(async () =>
        {
            await ResetResponseAlwaysVisibleCommand.ExecuteAsync();
            await ResetResponseTimeoutCommand.ExecuteAsync();
        });
        ResetPromptSubmissionCommand = CreateSettingCommand(() => promptSubmission is null
            || PromptSubmissionDefaults is { Send: Kora.Core.Conversation.PromptSubmissionMode.Queue,
                Voice: Kora.Core.Conversation.PromptSubmissionMode.Queue }
            ? Task.CompletedTask : SetPromptSubmissionAsync(defaults => defaults with
            {
                Send = Kora.Core.Conversation.PromptSubmissionMode.Queue,
                Voice = Kora.Core.Conversation.PromptSubmissionMode.Queue,
            }));
        ResetEnterSubmitsCommand = CreateSettingCommand(() =>
            CanChangePromptSubmission ? SetEnterSubmitsAsync(true) : Task.CompletedTask);
        InitializeModelReplySizeResets();
    }
}
