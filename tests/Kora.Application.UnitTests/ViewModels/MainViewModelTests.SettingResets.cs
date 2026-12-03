using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Communication;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Resetting_push_to_talk_shortcuts_unassigns_them()
    {
        await using var foreground = new ForegroundPttConfigurationServiceTests.Fixture();
        await using var global = new GlobalPttConfigurationServiceTests.Fixture();
        var f = new Fixture(foregroundPtt: foreground.Service);
        f.ViewModel.BindGlobalPtt(global.Service, _ => Task.CompletedTask);
        await f.ViewModel.InitializeAsync();
        f.ViewModel.BindForegroundPttNativeLifetime(static () => true);
        f.ViewModel.BindGlobalPttNativeLifetime(static () => true);
        f.ViewModel.SelectedForegroundPttShortcut = ForegroundPttShortcut.ControlShiftSpace;
        await f.ViewModel.SaveForegroundPttCommand.ExecuteAsync();
        f.ViewModel.SelectedGlobalPttShortcut = GlobalPttShortcut.ControlShiftF9;
        await f.ViewModel.SaveGlobalPttCommand.ExecuteAsync();

        await f.ViewModel.ResetForegroundPttCommand.ExecuteAsync();
        await f.ViewModel.ResetGlobalPttCommand.ExecuteAsync();

        f.ViewModel.EffectiveForegroundPttShortcut.Should().Be(ForegroundPttShortcut.Unassigned);
        f.ViewModel.SelectedForegroundPttShortcut.Should().Be(ForegroundPttShortcut.Unassigned);
        f.ViewModel.EffectiveGlobalPttShortcut.Should().Be(GlobalPttShortcut.Unassigned);
        f.ViewModel.SelectedGlobalPttShortcut.Should().Be(GlobalPttShortcut.Unassigned);
        f.Voice.StartCalls.Should().Be(0);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task Resetting_output_choices_restores_their_defaults()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var preferences = new SessionPermissionDefaultPreferences(new PermissionPreferenceMemory());
        fixture.ViewModel.BindSessionPermissionDefaults(preferences);
        fixture.ViewModel.QueueResponseModeOption = fixture.ViewModel.ResponseModeOverrideOptions[1];
        fixture.ViewModel.TaskResponseModeOption = fixture.ViewModel.ResponseModeOverrideOptions[2];
        fixture.ViewModel.FallbackToVisualWhenOutputMuted = false;
        fixture.ViewModel.NewSessionPermission = (int)SessionPermissionLevel.ApproveAll;
        fixture.ViewModel.LocalModelsEnabled = false;
        fixture.ViewModel.HostedModelsEnabled = true;
        await fixture.ViewModel.PreferenceUpdate;

        await fixture.ViewModel.ResetQueueResponseModeCommand.ExecuteAsync();
        await fixture.ViewModel.ResetTaskResponseModeCommand.ExecuteAsync();
        await fixture.ViewModel.ResetMutedOutputFallbackCommand.ExecuteAsync();
        await fixture.ViewModel.ResetNewSessionPermissionCommand.ExecuteAsync();
        // Separate cog actions: the queued model writes otherwise run in either order.
        await fixture.ViewModel.ResetLocalModelsCommand.ExecuteAsync();
        await fixture.ViewModel.PreferenceUpdate;
        await fixture.ViewModel.ResetHostedModelsCommand.ExecuteAsync();
        await fixture.ViewModel.PreferenceUpdate;

        fixture.ViewModel.QueueResponseModeOption.Should().Be(fixture.ViewModel.ResponseModeOverrideOptions[0]);
        fixture.ViewModel.TaskResponseModeOption.Should().Be(fixture.ViewModel.ResponseModeOverrideOptions[0]);
        fixture.OutputPreferences.SavedMutedOutputVisualFallback.Should().BeTrue();
        preferences.Load().Should().Be(SessionPermissionLevel.ReviewAll);
        fixture.ViewModel.LocalModelsEnabled.Should().BeTrue();
        fixture.ViewModel.HostedModelsEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Resetting_call_settings_restores_their_defaults_and_leaves_defaults_unsaved()
    {
        var f = new Fixture();
        f.VoiceConsent.Consent = false;
        f.CallPreferences.Settings = new(false, false);
        await f.ViewModel.InitializeAsync();
        f.ViewModel.BindCallVoiceActivationNativeLifetime(true);
        f.CallState.SetState(CallState.Active);
        await f.ViewModel.CallClosureTask;
        await f.ViewModel.ApplySpokenApprovalsCommand.ExecuteAsync();
        f.CallPreferences.SavedSettings.Should().Be(new CallAwareSettings(false, false, true));

        await f.ViewModel.ResetCallQuietCommand.ExecuteAsync();
        await f.ViewModel.ResetCallVoiceActivationCommand.ExecuteAsync();
        await f.ViewModel.ResetSpokenApprovalsCommand.ExecuteAsync();

        f.CallPreferences.SavedSettings.Should().Be(CallAwareSettings.Default);
        var saved = f.CallPreferences.SavedSettings;
        await f.ViewModel.ResetCallQuietCommand.ExecuteAsync();
        await f.ViewModel.ResetCallVoiceActivationCommand.ExecuteAsync();
        await f.ViewModel.ResetSpokenApprovalsCommand.ExecuteAsync();
        f.CallPreferences.SavedSettings.Should().BeSameAs(saved, "settings already at their defaults are not saved again");
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Resetting_spoken_send_and_routing_advice_turns_them_off_once_they_can_change()
    {
        var f = await ReplyHostAsync();
        await using var send = new SpokenSendReplyConfigurationServiceTests.Fixture();
        await using var advice = new RoutingAdviceConfigurationServiceTests.Fixture();
        await f.ViewModel.ResetSpokenSendRepliesCommand.ExecuteAsync();
        await f.ViewModel.ResetRoutingAdviceCommand.ExecuteAsync();
        f.ViewModel.ResponseTitle.Should().NotContain("unavailable", "an unbound setting's reset does nothing");
        f.ViewModel.BindSpokenSendReplyConfiguration(send.Service);
        f.ViewModel.BindRoutingAdviceConfiguration(advice.Service);
        f.ViewModel.BindSpokenSendReplyNativeLifetime(static () => true);
        f.ViewModel.BindRoutingAdviceNativeLifetime(static () => true);
        await f.ViewModel.EnableSpokenSendRepliesCommand.ExecuteAsync();
        await f.ViewModel.EnableRoutingAdviceCommand.ExecuteAsync();

        await f.ViewModel.ResetSpokenSendRepliesCommand.ExecuteAsync();
        await f.ViewModel.ResetRoutingAdviceCommand.ExecuteAsync();

        f.ViewModel.AreSpokenSendRepliesEnabled.Should().BeFalse();
        f.ViewModel.IsRoutingAdviceEnabled.Should().BeFalse();
        f.Voice.StartCalls.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }
}
