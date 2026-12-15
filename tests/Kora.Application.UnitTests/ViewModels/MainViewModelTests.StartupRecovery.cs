using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Hosting;
using Kora.Core.Configuration;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Recovery_keeps_local_appearance_usable_without_listening_setup_or_command_dispatch(bool captions)
    {
        var fixture = new Fixture(subscribeToWindowActions: captions, enableSpeechText: captions);
        fixture.AppearancePreferences.ResponseWindowSettings = new ResponseWindowSettings(
            AlwaysShow: true, Topmost: false, Position: null);
        fixture.ViewModel.HoldStartupRecovery();
        var rejectedReentry = false;
        fixture.ViewModel.PropertyChanged += (_, args) =>
        {
            if (!string.Equals(args.PropertyName, nameof(fixture.ViewModel.ResponseTitle), StringComparison.Ordinal)) { return; }
            var reenter = fixture.ViewModel.HoldStartupRecovery;
            reenter.Should().Throw<InvalidOperationException>();
            rejectedReentry = true;
        };
        await fixture.ViewModel.InitializeAsync();
        rejectedReentry.Should().BeTrue();
        fixture.ViewModel.IsResponseAlwaysVisible.Should().BeTrue();
        fixture.AppearancePreferences.SavedResponseWindowSettings.Should().BeNull();
        var changeStartupMode = fixture.ViewModel.HoldStartupRecovery;
        changeStartupMode.Should().Throw<InvalidOperationException>();
        fixture.ViewModel.CanRevealPrivatePresentation.Should().BeTrue();
        fixture.ViewModel.IsVoiceEnabled.Should().BeFalse();
        fixture.Voice.StartCalls.Should().Be(0);
        fixture.TextToSpeech.SpeakCalls.Should().Be(0);
        fixture.ViewModel.CanInstallLocalModel.Should().BeFalse();
        fixture.ViewModel.CanInstallPowerShell.Should().BeFalse();
        fixture.ViewModel.CanInstallCopilotCli.Should().BeFalse();
        fixture.ViewModel.CanDownloadSpeechProvider.Should().BeFalse();
        fixture.ViewModel.CanRemoveSpeechProvider.Should().BeFalse();
        await fixture.ViewModel.RefreshCommand.ExecuteAsync();
        await fixture.RunAsync("lock computer");
        fixture.Session.LockCalls.Should().Be(0);
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
        {
            fixture.ViewModel.ReaderTextScalePercent = 125;
            await fixture.ViewModel.AppearanceUpdate;
        });
        fixture.ViewModel.ReaderTextScalePercent.Should().Be(125);
        fixture.ViewModel.StartupRecoveryMessage.Should().NotBeNull();
        fixture.ViewModel.TrayInputStatus.Should().Be(fixture.ViewModel.StartupRecoveryMessage);
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, fixture.ViewModel.ExitAsync);
        fixture.ViewModel.CanRevealPrivatePresentation.Should().BeFalse();
        fixture.WindowActions.Contains(Kora.Application.ViewModels.WindowAction.Close).Should().Be(captions);
    }

    [Fact]
    public async Task Recovery_exit_requires_current_local_presentation_and_rechecks_after_owned_work_joins()
    {
        var fixture = new Fixture();
        fixture.ViewModel.HoldStartupRecovery();
        await fixture.ViewModel.InitializeAsync();
        await HostRequestRunner.RunAsync(RequestOrigin.HostSystem, fixture.ViewModel.ExitAsync);
        fixture.Session.IsUnlocked = false;
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, fixture.ViewModel.ExitAsync);
        fixture.WindowActions.Should().NotContain(Kora.Application.ViewModels.WindowAction.Close);
        fixture.Session.IsUnlocked = true;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var preference = HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => fixture.ViewModel.RunNativeSettingsFeedbackOperationAsync(async () =>
            {
                started.SetResult();
                await release.Task;
            }));
        await started.Task;
        var closing = HostRequestRunner.RunAsync(RequestOrigin.LocalUi, fixture.ViewModel.ExitAsync);
        fixture.Session.IsUnlocked = false;
        release.SetResult();
        await Task.WhenAll(preference, closing);
        fixture.WindowActions.Should().NotContain(Kora.Application.ViewModels.WindowAction.Close);
        fixture.Session.IsUnlocked = true;
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, fixture.ViewModel.ExitAsync);
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, fixture.ViewModel.ExitAsync);
        fixture.WindowActions.Count(action => action == Kora.Application.ViewModels.WindowAction.Close).Should().Be(1);
    }
}
