using AwesomeAssertions;
using Kora.Application.UnitTests.Configuration;
using Kora.Application.ViewModels;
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
        main.Transcript.Should().Contain("Main workspace");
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
    public async Task CommandConfirmationWithoutItsOwnCommandReviewSavesNothing()
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        await using var main = f.ViewModel;
        main.BindStartupPresentationNativeLifetime(static () => true);
        var control = typeof(Kora.Application.ViewModels.MainViewModel).GetMethod("ControlStartupPresentationVoiceAsync",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var confirm = Enum.Parse(control.GetParameters()[0].ParameterType, "Confirm");
        using var input = Kora.Core.Diagnostics.HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request);
        await (Task)control.Invoke(main, [confirm, Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand, false])!;
        startup.Preferences.Writes.Should().Be(0);
        main.Transcript.Should().Contain("Review this exact startup change first");
        HasPendingStartupReview(main).Should().BeFalse();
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
        HasPendingStartupReview(main).Should().BeFalse();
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
            HasPendingStartupReview(main).Should().BeFalse();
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
        main.Transcript.Should().Contain("No change yet").And.Contain("Only the next supported manual launch");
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
    public async Task StartupChoiceReadsTheSavedValueAndAppliesEachOptionWithoutOtherWork()
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        startup.Preferences.Value = StartupPresentation.Workspace;
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        f.ViewModel.CanChangeStartupPresentation.Should().BeFalse();
        f.ViewModel.SelectedStartupPresentation.Should().BeNull();
        var events = f.Events.ToArray();
        f.ViewModel.BindStartupPresentationNativeLifetime(static () => true);
        await f.ViewModel.StartupPresentationUpdate;
        f.ViewModel.CanChangeStartupPresentation.Should().BeTrue();
        f.ViewModel.SelectedStartupPresentation!.Label.Should().Be("Expanded window");
        f.ViewModel.StartupPresentationChoices.Select(choice => choice.Label)
            .Should().Equal("Nothing (tray icon only)", "Compact window", "Expanded window");
        f.ViewModel.StartupPresentationChoices.Select(choice => choice.ToString())
            .Should().Equal(f.ViewModel.StartupPresentationChoices.Select(choice => choice.Label));
        startup.Preferences.Writes.Should().Be(0);

        foreach (var choice in f.ViewModel.StartupPresentationChoices)
        {
            f.ViewModel.SelectedStartupPresentation = choice;
            await f.ViewModel.StartupPresentationUpdate;
            startup.Preferences.Value.Should().Be(choice.Value);
            startup.Preferences.Pending.Should().BeFalse();
            f.ViewModel.SelectedStartupPresentation.Should().Be(choice);
        }
        startup.Audit.Events.Should().HaveCount(6).And.OnlyContain(item =>
            string.Equals(item.ActionId, "configuration.manual-startup-presentation", StringComparison.Ordinal));
        await f.ViewModel.ResetStartupPresentationCommand.ExecuteAsync();
        startup.Preferences.Value.Should().BeNull();
        f.ViewModel.SelectedStartupPresentation!.Value.Should().Be(StartupPresentation.Tray);
        f.ViewModel.StartupPresentationNote.Should().BeNull();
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
    [InlineData("call")]
    public async Task StartupChoiceCannotBeSavedAcrossBoundaryChanges(string boundary)
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        long owner = 1;
        var visible = true;
        f.ViewModel.BindCallOwnershipGate(static () => true, () => owner);
        f.ViewModel.BindStartupPresentationNativeLifetime(() => visible);
        await f.ViewModel.StartupPresentationUpdate;
        startup.Audit.BeforeWrite = item =>
        {
            if (item.Outcome != Kora.Core.Auditing.SecurityAuditOutcome.Requested) { return; }
            switch (boundary)
            {
                case "hide": visible = false; break;
                case "owner": owner++; break;
                case "binding": f.ViewModel.BindCallOwnershipGate(static () => true); break;
                case "lock": f.Session.IsUnlocked = false; break;
                case "unknown": f.PrivacyObservation.Current = f.PrivacyObservation.Current with { SessionState = Kora.Core.Platform.WindowsSessionState.Unknown }; break;
                case "call": f.CallState.SetState(Kora.Core.Communication.CallState.Active); break;
            }
        };

        f.ViewModel.SelectedStartupPresentation = StartupPresentationChoice.For(StartupPresentation.Workspace);
        await f.ViewModel.StartupPresentationUpdate;

        startup.Preferences.Writes.Should().Be(0);
        startup.Preferences.Value.Should().BeNull();
        f.ViewModel.SelectedStartupPresentation.Should().NotBe(StartupPresentationChoice.For(StartupPresentation.Workspace));
        f.ViewModel.StartupPresentationNote.Should().Contain("couldn't confirm");
        f.Voice.StartCalls.Should().Be(0);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task MissingServiceOrHiddenSettingsNeverReadsOrWrites()
    {
        var absent = new Fixture();
        absent.ViewModel.BindStartupPresentationNativeLifetime(static () => true);
        absent.ViewModel.CanChangeStartupPresentation.Should().BeFalse();
        absent.ViewModel.StartupPresentationNote.Should().Contain("isn't available");
        absent.ViewModel.SelectedStartupPresentation = StartupPresentationChoice.For(StartupPresentation.Workspace);
        await absent.ViewModel.StartupPresentationUpdate;
        absent.ViewModel.SelectedStartupPresentation.Should().BeNull();
        absent.ViewModel.Dispose();
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        f.ViewModel.BindStartupPresentationNativeLifetime(static () => false);
        await f.ViewModel.StartupPresentationUpdate;
        startup.Service.IsKnown.Should().BeFalse();
        f.ViewModel.SelectedStartupPresentation = StartupPresentationChoice.For(StartupPresentation.Workspace);
        await f.ViewModel.StartupPresentationUpdate;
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
        await f.ViewModel.StartupPresentationUpdate;
        startup.Preferences.AfterConfirm = () => revokeAfterReads = 2;
        f.ViewModel.SelectedStartupPresentation = StartupPresentationChoice.For(StartupPresentation.Workspace);
        await f.ViewModel.StartupPresentationUpdate;
        f.ViewModel.StartupPresentationNote.Should().Contain("couldn't confirm");
        startup.Preferences.Value.Should().Be(StartupPresentation.Workspace);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task StartupChoiceShowsTheValueBeingAppliedAndIgnoresEmptyOrUnchangedSelections()
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        f.ViewModel.BindStartupPresentationNativeLifetime(static () => true);
        await f.ViewModel.StartupPresentationUpdate;
        f.ViewModel.SelectedStartupPresentation = null;
        f.ViewModel.SelectedStartupPresentation = StartupPresentationChoice.For(null);
        startup.Audit.Events.Should().BeEmpty();

        StartupPresentationChoice? shownDuringWrite = null;
        startup.Preferences.AfterSave = () => shownDuringWrite = f.ViewModel.SelectedStartupPresentation;
        f.ViewModel.SelectedStartupPresentation = StartupPresentationChoice.For(StartupPresentation.Compact);
        await f.ViewModel.StartupPresentationUpdate;
        shownDuringWrite!.Value.Should().Be(StartupPresentation.Compact);
        startup.Preferences.Value.Should().Be(StartupPresentation.Compact);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task StartupChoiceReadFailureIsExplainedInPlainLanguage()
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        startup.Preferences.LoadFailure = new IOException();
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        f.ViewModel.BindStartupPresentationNativeLifetime(static () => true);
        await f.ViewModel.StartupPresentationUpdate;
        f.ViewModel.SelectedStartupPresentation.Should().BeNull();
        f.ViewModel.CanChangeStartupPresentation.Should().BeFalse();
        f.ViewModel.StartupPresentationNote.Should().Be("Kora couldn't read this setting. Close and reopen Settings to try again.");
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task StartupChoiceReadSupersededBySettingsRebindReadsAgainWithoutAnError()
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        startup.Preferences.Value = StartupPresentation.Compact;
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        long owner = 1;
        var rebind = true;
        Func<bool> lifetime = static () => true;
        f.ViewModel.BindCallOwnershipGate(static () => true, () =>
        {
            if (rebind && !f.ViewModel.CanControlStartupPresentation)
            {
                rebind = false;
                owner++;
                f.ViewModel.BindStartupPresentationNativeLifetime(lifetime);
            }
            return owner;
        });
        f.ViewModel.BindStartupPresentationNativeLifetime(lifetime);
        await f.ViewModel.StartupPresentationUpdate;
        rebind.Should().BeFalse();
        f.ViewModel.SelectedStartupPresentation!.Value.Should().Be(StartupPresentation.Compact);
        f.ViewModel.StartupPresentationNote.Should().BeNull();
        startup.Preferences.Writes.Should().Be(0);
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

    private static bool HasPendingStartupReview(Kora.Application.ViewModels.MainViewModel main) =>
        typeof(Kora.Application.ViewModels.MainViewModel).GetField("startupPresentationReview",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(main) is not null;
}
