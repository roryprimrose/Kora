using AwesomeAssertions;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Configuration;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("show settings")]
    [InlineData("review manual startup tray")]
    public async Task StartupCommandReviewIsRetiredOrReplacedByAnUnrelatedFreshInput(string next)
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        await f.RunAsync("review manual startup workspace");
        main.StartupPresentationReviewText.Should().Contain("Main workspace");
        await f.RunAsync(next);
        startup.Preferences.Writes.Should().Be(0);
        await f.RunAsync("confirm manual startup change");
        if (next is "show settings")
        {
            startup.Preferences.Writes.Should().Be(0);
            main.Transcript.Should().Contain("not confirmed");
        }
        else
        {
            startup.Preferences.Value.Should().Be(StartupPresentation.Tray);
            startup.Preferences.Writes.Should().Be(1);
        }
    }

    [Fact]
    public async Task NativeStartupReviewCannotBeReusedAtTheCommandConfirmationBoundary()
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        await using var main = f.ViewModel;
        main.BindStartupPresentationNativeLifetime(static () => true);
        await main.ReviewWorkspaceStartupCommand.ExecuteAsync();
        var control = typeof(Kora.Application.ViewModels.MainViewModel).GetMethod("ControlStartupPresentationVoiceAsync",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var confirm = Enum.Parse(control.GetParameters()[0].ParameterType, "Confirm");
        using var input = Kora.Core.Diagnostics.HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request);
        await (Task)control.Invoke(main, [confirm, Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand, false])!;
        startup.Preferences.Writes.Should().Be(0);
        main.Transcript.Should().Contain("original startup command review is unavailable");
        main.StartupPresentationReviewText.Should().Contain("No manual");
    }

    [Fact]
    public async Task StartupCommandConfirmationRechecksOwnershipAcrossEveryPostSaveObservation()
    {
        var observedRevocations = 0;
        foreach (var cut in Enumerable.Range(1, 16).Append(100))
        {
            await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
            var f = new Fixture(startupPresentationConfiguration: startup.Service);
            await using var main = f.ViewModel;
            long owner = 1;
            var remaining = 0;
            var observedRevocation = false;
            main.BindCallOwnershipGate(static () => true, () =>
            {
                var observed = owner;
                observedRevocation |= observed != 1;
                if (remaining > 0 && --remaining == 0) { owner++; }
                return observed;
            });
            await f.RunAsync("review manual startup workspace");
            startup.Preferences.AfterConfirm = () => remaining = cut;
            await f.RunAsync("confirm manual startup change");
            startup.Preferences.Writes.Should().Be(1);
            startup.Preferences.Value.Should().Be(StartupPresentation.Workspace);
            if (observedRevocation)
            {
                observedRevocations++;
                main.Transcript.Should().Contain("not confirmed", "ownership was observed retired after the durable save");
            }
            else { main.Transcript.Should().Contain("Last confirmed manual startup intent"); }
        }
        observedRevocations.Should().BeGreaterThan(0);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("confirm-first")]
    [InlineData("playback")]
    [InlineData("playback-cancelled")]
    [InlineData("owner")]
    [InlineData("call")]
    [InlineData("missing")]
    [InlineData("after-save")]
    public async Task StartupCommandFailuresNeverLaunchOrPublishUnconfirmedIntent(string failure)
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        var f = new Fixture(startupPresentationConfiguration: failure is "missing" ? null : startup.Service);
        await using var main = f.ViewModel;
        f.Voice.Microphones = [new("0", "Headset")];
        f.Voice.DefaultMicrophoneId = "0";
        await main.InitializeAsync();
        if (!main.IsVoiceEnabled) { await main.ToggleListeningCommand.ExecuteAsync(); }
        long owner = 1;
        var remainingReads = 0;
        main.BindCallOwnershipGate(static () => true, () =>
        {
            var observed = owner;
            if (remainingReads > 0 && --remainingReads == 0) { owner++; }
            return observed;
        });
        if (failure is "owner") { main.BindCallOwnershipGate(static () => false); }
        if (failure is "call") { f.CallState.SetState(Kora.Core.Communication.CallState.Active); }
        var windows = f.WindowActions.ToArray();
        if (failure is "confirm-first") { await f.RunAsync("confirm manual startup change"); }
        else if (failure is "playback" or "playback-cancelled")
        {
            f.TextToSpeech.SpeakCompletionException = failure is "playback"
                ? new IOException("synthetic startup playback failure") : new OperationCanceledException("synthetic startup cancellation");
            await DeliverMicrophoneCommandAsync(f, "review manual startup workspace");
        }
        else
        {
            await f.RunAsync("review manual startup workspace");
            if (failure is "cancel") { await f.RunAsync("cancel manual startup review"); }
            if (failure is "after-save")
            {
                startup.Preferences.AfterConfirm = () => remainingReads = 2;
                await f.RunAsync("confirm manual startup change");
            }
        }
        startup.Preferences.Writes.Should().Be(failure is "after-save" ? 1 : 0);
        main.StartupPresentationReviewText.Should().Contain("No manual");
        if (failure is not "cancel") { main.Transcript.Should().MatchRegex("unavailable|not confirmed"); }
        f.WindowActions.Should().Equal(windows);
    }

    [Fact]
    public async Task StartupCommandReadbackDisposalJoinsWithoutLateReviewOrSave()
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        var main = f.ViewModel;
        f.Voice.Microphones = [new("0", "Headset")];
        f.Voice.DefaultMicrophoneId = "0";
        await main.InitializeAsync();
        if (!main.IsVoiceEnabled) { await main.ToggleListeningCommand.ExecuteAsync(); }
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.TextToSpeech.SpeakGate = gate;
        var work = DeliverMicrophoneCommandAsync(f, "review manual startup workspace");
        try
        {
            await f.TextToSpeech.SpeakStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
            var disposal = main.DisposeAsync().AsTask();
            gate.TrySetResult();
            await work;
            await disposal;
            startup.Preferences.Writes.Should().Be(0);
            main.StartupPresentationReviewText.Should().Contain("No manual");
            main.IsListening.Should().BeFalse();
        }
        finally { gate.TrySetResult(); await main.DisposeAsync(); }
    }

    [Theory]
    [InlineData("tray", StartupPresentation.Tray, false)]
    [InlineData("workspace", StartupPresentation.Workspace, false)]
    [InlineData("reset", null, false)]
    [InlineData("tray", StartupPresentation.Tray, true)]
    [InlineData("workspace", StartupPresentation.Workspace, true)]
    [InlineData("reset", null, true)]
    public async Task StartupCommandReviewCompletesOnlyTheManualPreference(string selected, StartupPresentation? expected, bool voice)
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        f.Voice.Microphones = [new("0", "Headset")];
        f.Voice.DefaultMicrophoneId = "0";
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        if (!main.IsVoiceEnabled) { await main.ToggleListeningCommand.ExecuteAsync(); }
        f.Events.Clear();
        async Task Run(string command)
        {
            if (voice) { await DeliverMicrophoneCommandAsync(f, command); }
            else { await f.RunAsync(command); }
        }
        await Run("review manual startup " + selected);
        main.StartupPresentationReviewText.Should().Contain("No change yet", main.Transcript).And.Contain("Only the next supported manual launch");
        startup.Preferences.Writes.Should().Be(0);
        await Run("confirm manual startup change");
        main.Transcript.Should().Contain("Last confirmed manual startup intent", main.Transcript);
        startup.Preferences.Value.Should().Be(expected);
        startup.Preferences.Writes.Should().Be(1);
        startup.Audit.Events.Should().OnlyContain(item => item.Initiator == (voice
            ? Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand : Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand));
        f.WindowActions.Should().BeEmpty();
        f.TextToSpeech.SpeakCalls.Should().Be(voice ? 2 : 0);
    }

    [Fact]
    public async Task NativeReviewConfirmationResetAndInspectionDoNotEnableOtherWork()
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        f.ViewModel.CanControlStartupPresentation.Should().BeFalse();
        f.ViewModel.BindStartupPresentationNativeLifetime(static () => true);
        var events = f.Events.ToArray();
        await f.ViewModel.InspectStartupPresentationCommand.ExecuteAsync();
        await f.ViewModel.ReviewWorkspaceStartupCommand.ExecuteAsync();
        f.ViewModel.StartupPresentationReviewText.Should().Contain("No change yet");
        startup.Preferences.Writes.Should().Be(0);
        await f.ViewModel.CancelStartupPresentationCommand.ExecuteAsync();
        f.ViewModel.StartupPresentationReviewText.Should().Contain("No manual");
        await f.ViewModel.ReviewWorkspaceStartupCommand.ExecuteAsync();
        await f.ViewModel.ConfirmStartupPresentationCommand.ExecuteAsync();
        startup.Preferences.Value.Should().Be(StartupPresentation.Workspace);
        await f.ViewModel.ReviewTrayStartupCommand.ExecuteAsync();
        await f.ViewModel.ConfirmStartupPresentationCommand.ExecuteAsync();
        startup.Preferences.Value.Should().Be(StartupPresentation.Tray);
        await f.ViewModel.ResetStartupPresentationCommand.ExecuteAsync();
        await f.ViewModel.ConfirmStartupPresentationCommand.ExecuteAsync();
        startup.Preferences.Value.Should().BeNull();
        f.Events.Should().Equal(events);

        f.Voice.StartCalls.Should().Be(0);
        f.ViewModel.HasVoiceConsent.Should().BeFalse();
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("hide")]
    [InlineData("owner")]
    [InlineData("binding")]
    [InlineData("lock")]
    [InlineData("unknown")]
    [InlineData("private")]
    [InlineData("call")]
    [InlineData("input")]
    [InlineData("name")]
    [InlineData("voice")]
    [InlineData("dispose")]
    public async Task OriginalNativeReviewCannotSurviveBoundaryChanges(string boundary)
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        long owner = 1;
        f.ViewModel.BindCallOwnershipGate(static () => true, () => owner);
        f.ViewModel.BindStartupPresentationNativeLifetime(static () => true);
        await f.ViewModel.ReviewWorkspaceStartupCommand.ExecuteAsync();
        switch (boundary)
        {
            case "hide": f.ViewModel.BindStartupPresentationNativeLifetime(static () => false); break;
            case "owner": owner++; break;
            case "binding": f.ViewModel.BindCallOwnershipGate(static () => true); break;
            case "lock": f.Session.IsUnlocked = false; break;
            case "unknown": f.PrivacyObservation.Current = f.PrivacyObservation.Current with { SessionState = Kora.Core.Platform.WindowsSessionState.Unknown }; break;
            case "private": await f.ViewModel.HideApplicationAsync(); break;
            case "call": f.CallState.SetState(Kora.Core.Communication.CallState.Active); break;
            case "input": await f.RunAsync("show settings"); break;
            case "name": await f.RunAsync("set appearance.theme to dark"); break;
            case "dispose": f.ViewModel.Dispose(); break;
        }
        using var origin = boundary is "voice" ? Kora.Core.Diagnostics.HostActivity.BeginRoot(
            HostRequest.Create(RequestOrigin.ActivatedVoice), Kora.Core.Diagnostics.HostActivityLayer.Application,
            Kora.Core.Diagnostics.HostOperation.Request) : null;
        await f.ViewModel.ConfirmStartupPresentationCommand.ExecuteAsync();
        startup.Preferences.Writes.Should().Be(0);

        f.Voice.StartCalls.Should().Be(0);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task MissingServiceAndMissingReviewNeverClaimSuccess()
    {
        var absent = new Fixture();
        absent.ViewModel.StartupPresentationStatus.Should().Contain("unavailable");
        await absent.ViewModel.ReviewWorkspaceStartupCommand.ExecuteAsync();
        absent.ViewModel.Transcript.Should().Contain("requires this native");
        absent.ViewModel.Dispose();
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        f.ViewModel.BindStartupPresentationNativeLifetime(static () => true);
        await f.ViewModel.ConfirmStartupPresentationCommand.ExecuteAsync();
        f.ViewModel.Transcript.Should().Contain("Review this exact");
        startup.Preferences.Writes.Should().Be(0);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task LosingOwnershipAfterDurableConfirmationDoesNotPresentLateSuccess()
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        long owner = 1;
        var revokeAfterReads = 0;
        f.ViewModel.BindCallOwnershipGate(static () => true, () =>
        {
            var observed = owner;
            if (revokeAfterReads > 0 && --revokeAfterReads == 0) { owner++; }
            return observed;
        });
        f.ViewModel.BindStartupPresentationNativeLifetime(static () => true);
        await f.ViewModel.ReviewWorkspaceStartupCommand.ExecuteAsync();
        startup.Preferences.AfterConfirm = () => revokeAfterReads = 2;
        await f.ViewModel.ConfirmStartupPresentationCommand.ExecuteAsync();
        f.ViewModel.Transcript.Should().Contain("not confirmed");
        startup.Preferences.Value.Should().Be(StartupPresentation.Workspace);
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("locked")]
    [InlineData("unknown")]
    [InlineData("owner")]
    [InlineData("call")]
    public void StartupCaptureWhileHeldCannotReviveWhenTheHostBecomesEligible(string hold)
    {
        var f = new Fixture();
        switch (hold)
        {
            case "locked": f.Session.IsUnlocked = false; break;
            case "unknown": f.PrivacyObservation.Current = f.PrivacyObservation.Current with { SessionState = Kora.Core.Platform.WindowsSessionState.Unknown }; break;
            case "owner": f.ViewModel.BindCallOwnershipGate(static () => false); break;
            case "call": f.CallState.SetState(Kora.Core.Communication.CallState.Active); break;
        }
        var eligible = f.ViewModel.CaptureStartupPresentationEligibility();
        eligible().Should().BeFalse();
        f.Session.IsUnlocked = true;
        f.PrivacyObservation.Current = f.PrivacyObservation.Current with { SessionState = Kora.Core.Platform.WindowsSessionState.Unlocked };
        f.ViewModel.BindCallOwnershipGate(static () => true);
        f.CallState.SetState(Kora.Core.Communication.CallState.Clear);
        eligible().Should().BeFalse();
        f.ViewModel.Dispose();
    }
}
