using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Hosting;
using Kora.Core.Configuration;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Application.ViewModels;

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
        BindRecoveryInputProof(fixture);
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, fixture.ViewModel.ExitAsync);
        fixture.ViewModel.CanRevealPrivatePresentation.Should().BeFalse();
        fixture.WindowActions.Contains(Kora.Application.ViewModels.WindowAction.Close).Should().Be(captions);
    }

    [Fact]
    public async Task Recovery_exit_requires_original_unlocked_host_and_rechecks_after_owned_work_joins()
    {
        var fixture = new Fixture();
        fixture.ViewModel.HoldStartupRecovery();
        await fixture.ViewModel.InitializeAsync();
        BindRecoveryInputProof(fixture);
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

    [Fact]
    public async Task Recovery_call_inspection_is_explicitly_unavailable_without_reading_or_saving_its_preference()
    {
        var fixture = new Fixture();
        var preferences = BindCallVoiceEnablement(fixture, enabled: false);
        var reads = 0;
        preferences.BeforeRead = _ => reads++;
        fixture.ViewModel.HoldStartupRecovery();
        await fixture.ViewModel.InitializeAsync();

        fixture.ViewModel.CanInspectCallVoiceActivationVoiceEnablement.Should().BeFalse();
        fixture.ViewModel.CallVoiceActivationVoiceEnablementStatus.Should().Contain("unavailable during startup recovery");
        await FluentActions.Awaiting(() => fixture.ViewModel.ControlCallVoiceActivationVoiceEnablementAsync(false, static () => true))
            .Should().ThrowAsync<InvalidOperationException>();
        reads.Should().Be(0);
        preferences.Values.Should().BeEmpty();
        fixture.Voice.StartCalls.Should().Be(0);
        fixture.CallPreferences.SaveCalls.Should().Be(0);

        fixture.CallState.SetState(CallState.Unknown);
        await fixture.ViewModel.CallClosureTask;
        fixture.ViewModel.ReportPrivateWindowUnavailable("Sessions", ownsInstance: true);
        fixture.ViewModel.ResponseBody.Should().Contain("startup recovery").And.NotContain("You're in a call");
        fixture.ViewModel.IsProtectedCall.Should().BeTrue();
    }

    [Fact]
    public async Task Empty_recovery_exit_joins_normal_shutdown_without_revealing_hidden_presentation()
    {
        var fixture = new Fixture();
        fixture.ViewModel.HoldStartupRecovery();
        await fixture.ViewModel.InitializeAsync();
        var privateReviews = 0;
        var proofs = 0;
        var joined = false;
        fixture.ViewModel.BindConversationShutdown(() =>
        {
            privateReviews++;
            return Task.FromResult(true);
        }, static () => true, () =>
        {
            fixture.ViewModel.CanReviewApplicationExit.Should().BeTrue();
            proofs++;
            return static () => true;
        });
        fixture.ViewModel.BindSubmittedWorkShutdown((operation, origin, current) =>
        {
            operation.Should().Be(ApplicationLifecycleOperation.Exit);
            origin.Should().Be(RequestOrigin.LocalUi);
            return Task.FromResult<ApplicationLifecycleShutdown?>(new(current, () =>
            {
                joined = true;
                return Task.CompletedTask;
            }, static () => { }));
        });
        fixture.ViewModel.CloseForObservedPrivacyEvent("Synthetic locked presentation", hidePresentation: true);
        await fixture.ViewModel.PrivacyClosureTask;
        fixture.WindowActions.Clear();

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, fixture.ViewModel.ExitAsync);

        privateReviews.Should().Be(0);
        proofs.Should().Be(1);
        joined.Should().BeTrue();
        fixture.WindowActions.Should().ContainSingle().Which.Should().Be(WindowAction.Close);
        fixture.ViewModel.IsPrivacyPresentationHeld.Should().BeTrue();
        fixture.ViewModel.CanRevealPrivatePresentation.Should().BeFalse();
        fixture.ViewModel.CanReviewApplicationExit.Should().BeFalse();
        fixture.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("unbound")]
    [InlineData("missing-proof")]
    [InlineData("input-required")]
    [InlineData("work-refused")]
    [InlineData("work-stale")]
    [InlineData("owner")]
    [InlineData("invocation")]
    public async Task Recovery_exit_preserves_input_work_and_original_authority_holds(string boundary)
    {
        var fixture = new Fixture();
        fixture.ViewModel.HoldStartupRecovery();
        await fixture.ViewModel.InitializeAsync();
        if (boundary is not "unbound")
        {
            fixture.ViewModel.BindConversationShutdown(
                () => throw new InvalidOperationException("Recovery must never open a private input review."),
                static () => true,
                boundary is "missing-proof" ? null : () => () => boundary is not "input-required");
        }
        fixture.ViewModel.BindSubmittedWorkShutdown((_, _, current) =>
            Task.FromResult<ApplicationLifecycleShutdown?>(boundary is "work-refused" ? null
                : new(() => boundary is not "work-stale" && current(), () => Task.CompletedTask, static () => { })));
        if (boundary is "owner") { fixture.ViewModel.BindCallOwnershipGate(static () => false); }
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        if (boundary is "invocation")
        { request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid())); }
        using (var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            await fixture.ViewModel.ExitAsync();
        }
        fixture.WindowActions.Should().NotContain(WindowAction.Close);
        fixture.Voice.StartCalls.Should().Be(0);
    }

    private static void BindRecoveryInputProof(Fixture fixture) =>
        fixture.ViewModel.BindConversationShutdown(
            () => throw new InvalidOperationException("Recovery must never open a private input review."),
            static () => true, static () => static () => true);
}
