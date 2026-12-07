using AwesomeAssertions;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Dependencies;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task LogonStartupCheckboxReadsAndAppliesTheRegistrationWithAuditAndWithoutAudioOrModelWork()
    {
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        var f = new Fixture(logonStartupConfiguration: startup.Service);
        f.ViewModel.CanChangeLogonStartup.Should().BeFalse();
        var events = f.Events.ToArray();
        f.ViewModel.BindLogonStartupNativeLifetime(static () => true);
        await f.ViewModel.LogonStartupUpdate;
        f.ViewModel.CanChangeLogonStartup.Should().BeTrue();
        f.ViewModel.IsLogonStartupEnabled.Should().BeFalse();
        f.ViewModel.LogonStartupNote.Should().BeNull();
        startup.Registration.Writes.Should().Be(0);

        f.ViewModel.IsLogonStartupEnabled = true;
        await f.ViewModel.LogonStartupUpdate;
        startup.Preferences.Value.Should().BeTrue();
        startup.Registration.State.Enabled.Should().BeTrue();
        f.ViewModel.IsLogonStartupEnabled.Should().BeTrue();
        startup.Audit.Events.Select(item => item.Outcome).Should().Equal(
            Kora.Core.Auditing.SecurityAuditOutcome.Requested, Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
        f.ViewModel.IsLogonStartupEnabled = false;
        await f.ViewModel.LogonStartupUpdate;
        startup.Preferences.Value.Should().BeFalse();
        startup.Registration.State.Enabled.Should().BeFalse();
        await f.ViewModel.ResetLogonStartupCommand.ExecuteAsync();
        startup.Preferences.Value.Should().BeNull();
        f.ViewModel.IsLogonStartupEnabled.Should().BeFalse();
        f.ViewModel.LogonStartupNote.Should().BeNull();
        f.Events.Should().Equal(events);

        f.Voice.StartedMicrophone.Should().BeNull();
        f.ViewModel.HasVoiceConsent.Should().BeFalse();
        f.ViewModel.IsVoiceEnabled.Should().BeFalse();
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("hidden")]
    [InlineData("unavailable")]
    [InlineData("failure")]
    [InlineData("hidden-during-write")]
    [InlineData("call-during-write")]
    public async Task LogonStartupCheckboxNeverWritesOutsideVisibleSettingsAndRevertsOnFailure(string boundary)
    {
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        var f = new Fixture(logonStartupConfiguration: startup.Service);
        var visible = boundary is not "hidden";
        if (boundary is "unavailable")
        {
            startup.Registration.State = startup.Registration.State with { Available = false, UnavailableReason = "Install Kora first." };
        }
        if (boundary is "failure") { startup.Registration.BeforeWrite = () => throw new IOException(); }
        if (boundary is "hidden-during-write" or "call-during-write")
        {
            startup.Audit.BeforeWrite = item =>
            {
                if (item.Outcome != Kora.Core.Auditing.SecurityAuditOutcome.Requested) { return; }
                if (boundary is "hidden-during-write") { visible = false; }
                else { f.CallState.SetState(Kora.Core.Communication.CallState.Active); }
            };
        }
        f.ViewModel.BindLogonStartupNativeLifetime(() => visible);
        await f.ViewModel.LogonStartupUpdate;

        f.ViewModel.IsLogonStartupEnabled = true;
        await f.ViewModel.LogonStartupUpdate;

        startup.Preferences.Value.Should().BeNull();
        startup.Registration.State.Enabled.Should().NotBe(true);
        f.ViewModel.IsLogonStartupEnabled.Should().BeFalse();
        f.ViewModel.LogonStartupNote.Should().Be(boundary switch
        {
            "hidden" => null,
            "unavailable" => "Install Kora first.",
            _ => "Kora couldn't confirm this change. Close and reopen Settings to check it.",
        });
    }

    [Fact]
    public async Task LogonStartupCheckboxShowsTheValueBeingAppliedAndIgnoresUnchangedOrHiddenRequests()
    {
        new Fixture().ViewModel.IsLogonStartupEnabled.Should().BeFalse();
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        var f = new Fixture(logonStartupConfiguration: startup.Service);
        var visible = false;
        f.ViewModel.BindLogonStartupNativeLifetime(() => visible);
        await f.ViewModel.ResetLogonStartupCommand.ExecuteAsync();
        f.ViewModel.IsLogonStartupEnabled.Should().BeFalse();
        startup.Preferences.Writes.Should().Be(0);

        visible = true;
        f.ViewModel.BindLogonStartupNativeLifetime(() => visible);
        await f.ViewModel.LogonStartupUpdate;
        f.ViewModel.IsLogonStartupEnabled = false;
        startup.Audit.Events.Should().BeEmpty();
        bool? shownDuringWrite = null;
        startup.Registration.BeforeWrite = () => shownDuringWrite = f.ViewModel.IsLogonStartupEnabled;
        f.ViewModel.IsLogonStartupEnabled = true;
        await f.ViewModel.LogonStartupUpdate;
        shownDuringWrite.Should().BeTrue();
        startup.Registration.Writes.Should().Be(1);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task LogonStartupUnavailableWithoutAReasonShowsNoNote()
    {
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        startup.Registration.State = startup.Registration.State with { Available = false, UnavailableReason = null };
        var f = new Fixture(logonStartupConfiguration: startup.Service);
        f.ViewModel.BindLogonStartupNativeLifetime(static () => true);
        await f.ViewModel.LogonStartupUpdate;
        f.ViewModel.CanChangeLogonStartup.Should().BeFalse();
        f.ViewModel.LogonStartupNote.Should().BeNull();
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task LogonStartupCheckboxDoesNotPresentLateSuccessAfterOwnershipChanges()
    {
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        var f = new Fixture(logonStartupConfiguration: startup.Service);
        long owner = 1;
        var revokeAfterReads = 0;
        f.ViewModel.BindCallOwnershipGate(static () => true, () =>
        {
            var observed = owner;
            if (revokeAfterReads > 0 && --revokeAfterReads == 0) { owner++; }
            return observed;
        });
        f.ViewModel.BindLogonStartupNativeLifetime(static () => true);
        await f.ViewModel.LogonStartupUpdate;
        startup.Preferences.AfterConfirm = () => revokeAfterReads = 2;
        f.ViewModel.IsLogonStartupEnabled = true;
        await f.ViewModel.LogonStartupUpdate;
        f.ViewModel.LogonStartupNote.Should().Be("Kora couldn't confirm this change. Close and reopen Settings to check it.");
        startup.Registration.Writes.Should().Be(1);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task LogonStartupReadSupersededBySettingsRebindReadsAgainWithoutAnError()
    {
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        startup.Registration.State = startup.Registration.State with { Enabled = true };
        var f = new Fixture(logonStartupConfiguration: startup.Service);
        long owner = 1;
        var rebind = true;
        Func<bool> lifetime = static () => true;
        f.ViewModel.BindCallOwnershipGate(static () => true, () =>
        {
            if (rebind && !f.ViewModel.CanControlLogonStartup)
            {
                rebind = false;
                owner++;
                f.ViewModel.BindLogonStartupNativeLifetime(lifetime);
            }
            return owner;
        });
        f.ViewModel.BindLogonStartupNativeLifetime(lifetime);
        await f.ViewModel.LogonStartupUpdate;
        rebind.Should().BeFalse();
        f.ViewModel.IsLogonStartupEnabled.Should().BeTrue();
        f.ViewModel.LogonStartupNote.Should().BeNull();
        startup.Registration.Writes.Should().Be(0);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task LogonStartupTypedCommandsCheckCancelDisableAndResetWithSeparateConfirmation()
    {
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        var f = new Fixture(logonStartupConfiguration: startup.Service);
        await f.RunAsync("check start at logon");
        f.ViewModel.Transcript.Should().Contain("registered for next logon: False");
        await f.RunAsync("enable start at logon");
        await f.RunAsync("cancel start at logon review");
        f.ViewModel.Transcript.Should().StartWith("Startup review cancelled");
        await f.RunAsync("confirm start at logon change");
        startup.Registration.Writes.Should().Be(0);

        await f.RunAsync("enable start at logon");
        await f.RunAsync("confirm start at logon change");
        await f.RunAsync("disable start at logon");
        f.ViewModel.Transcript.Should().StartWith("Review: disable");
        await f.RunAsync("confirm start at logon change");
        startup.Registration.State.Enabled.Should().BeFalse();
        startup.Preferences.Value.Should().BeFalse();
        await f.RunAsync("reset start at logon");
        f.ViewModel.Transcript.Should().StartWith("Review: reset to Off and remove saved intent");
        await f.RunAsync("confirm start at logon change");
        startup.Preferences.Value.Should().BeNull();
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("rebind")]
    [InlineData("lock")]
    [InlineData("unrelated")]
    [InlineData("invalid")]
    [InlineData("review call speech")]
    [InlineData("confirm call speech")]
    [InlineData("cancel call speech")]
    [InlineData("call speech status")]
    public async Task LogonStartupReviewCannotSurviveAdmissionOrInputChanges(string boundary)
    {
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        var f = new Fixture(logonStartupConfiguration: startup.Service);
        long owner = 1;
        f.ViewModel.BindCallOwnershipGate(static () => true, () => owner);
        await f.RunAsync("enable start at logon");
        f.ViewModel.Transcript.Should().Contain("No change yet");
        switch (boundary)
        {
            case "owner": owner++; break;
            case "rebind": f.ViewModel.BindCallOwnershipGate(static () => true); break;
            case "lock": f.Session.IsUnlocked = false; break;
            case "unrelated": await f.RunAsync("show settings"); break;
            case "invalid": await f.RunAsync("enable start at logon and listen"); break;
            case "review call speech":
            case "confirm call speech":
            case "cancel call speech":
            case "call speech status": await f.RunAsync(boundary); break;
        }
        await f.RunAsync("confirm start at logon change");
        startup.Registration.Writes.Should().Be(0);
        startup.Preferences.Writes.Should().Be(0);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task LogonStartupUnavailableAndMissingReviewAreExplicit()
    {
        var missing = new Fixture();
        missing.ViewModel.CanControlLogonStartupNative.Should().BeFalse();
        missing.ViewModel.LogonStartupNote.Should().Contain("isn't available");
        await missing.RunAsync("enable start at logon");
        missing.ViewModel.Transcript.Should().Contain("unavailable");
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        var f = new Fixture(logonStartupConfiguration: startup.Service);
        await f.RunAsync("confirm start at logon change");
        f.ViewModel.Transcript.Should().Contain("Review this exact change first");
        startup.Registration.Writes.Should().Be(0);
    }

    [Fact]
    public async Task LogonStartupCallDriftAtRequestedAuditIsDeniedWithoutAWrite()
    {
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        var f = new Fixture(logonStartupConfiguration: startup.Service);
        await f.RunAsync("enable start at logon");
        startup.Audit.BeforeWrite = item =>
        {
            if (item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Requested)
            { f.CallState.SetState(Kora.Core.Communication.CallState.Active); }
        };
        await f.RunAsync("confirm start at logon change");
        f.ViewModel.Transcript.Should().Contain("call rules denied").And.Contain("review and confirm");
        startup.Registration.Writes.Should().Be(0);
    }

    [Fact]
    public async Task LogonStartupDoesNotPresentLateSuccessAfterFinalReceiptLosesOwnership()
    {
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        var f = new Fixture(logonStartupConfiguration: startup.Service);
        long owner = 1;
        var revokeAfterReads = 0;
        f.ViewModel.BindCallOwnershipGate(static () => true, () =>
        {
            var observed = owner;
            if (revokeAfterReads > 0 && --revokeAfterReads == 0) { owner++; }
            return observed;
        });
        await f.RunAsync("enable start at logon");
        startup.Preferences.AfterConfirm = () => revokeAfterReads = 2;
        await f.RunAsync("confirm start at logon change");
        f.ViewModel.Transcript.Should().Contain("access changed before the result could be shown").And.Contain("saved outcome is uncertain");
        startup.Registration.Writes.Should().Be(1);
        startup.Preferences.Value.Should().BeTrue();
    }

    [Theory]
    [InlineData("no-consent")]
    [InlineData("locked")]
    [InlineData("unknown")]
    [InlineData("owner")]
    public async Task LogonStartupSavedOptInCannotBypassFreshLaunchPrivacyConsentOrAudioGates(string boundary)
    {
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        startup.Preferences.Value = true;
        startup.Registration.State = startup.Registration.State with { Enabled = true };
        var f = new Fixture(logonStartupConfiguration: startup.Service);
        f.Voice.Microphones = [new("fixture-only", "Fake microphone")];
        f.Voice.DefaultMicrophoneId = "fixture-only";
        f.VoiceConsent.Consent = boundary is not "no-consent";
        switch (boundary)
        {
            case "locked": f.Session.IsUnlocked = false; break;
            case "unknown": f.PrivacyObservation.Current = f.PrivacyObservation.Current with { SessionState = Kora.Core.Platform.WindowsSessionState.Unknown }; break;
            case "owner": f.ViewModel.BindVoiceOwnershipGate(static () => false); break;
        }
        await f.ViewModel.InitializeAsync();
        f.Voice.StartCalls.Should().Be(0);
        f.Voice.StartedMicrophone.Should().BeNull();
        if (boundary is not "owner") { f.ViewModel.IsVoiceEnabled.Should().BeFalse(); }

        startup.Registration.Writes.Should().Be(0);
        startup.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task LogonStartupActivatedVoiceRequiresCurrentPrefixAndSharesSeparateConfirmation()
    {
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        var f = new Fixture(logonStartupConfiguration: startup.Service);
        await f.RaiseActivatedTranscriptAsync("Kora, enable start at logon", 0.99f);
        startup.Registration.Writes.Should().Be(0);
        f.ViewModel.Transcript.Should().Contain("No change yet");
        await f.ViewModel.BeginPushToTalkAsync();
        await f.ViewModel.EndPushToTalkAsync();
        await f.Voice.RaiseTranscriptAsync("Kora, confirm start at logon change", 0.99f);
        startup.Preferences.Value.Should().BeTrue(f.ViewModel.Transcript);
        await f.ViewModel.BeginPushToTalkAsync();
        await f.ViewModel.EndPushToTalkAsync();
        await f.Voice.RaiseTranscriptAsync("disable start at logon", 0.99f);
        await f.ViewModel.BeginPushToTalkAsync();
        await f.ViewModel.EndPushToTalkAsync();
        await f.Voice.RaiseTranscriptAsync("Kora, confirm start at logon change", 0.99f);
        startup.Registration.Writes.Should().Be(1);

    }
}
