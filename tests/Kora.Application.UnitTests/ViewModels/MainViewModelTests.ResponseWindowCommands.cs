using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task EscapeCommandWithoutAModeReportsFailureWithoutPersistence()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        await fixture.ViewModel.ExecuteResponseWindowCommandAsync(
            new(AppearanceCommandOperation.Set, ResponseWindowOption.EscapeHides), SecurityAuditInitiator.TypedCommand,
            TestContext.Current.CancellationToken);
        fixture.ViewModel.Transcript.Should().Contain("not confirmed").And.Contain("requires an exact mode");
        fixture.AppearancePreferences.SavedResponseWindowSettings.Should().BeNull();
    }

    [Theory]
    [InlineData("never", EscapeHidesKoraMode.Never)]
    [InlineData("chat-window", EscapeHidesKoraMode.ChatWindow)]
    [InlineData("workbench", EscapeHidesKoraMode.Workbench)]
    [InlineData("both", EscapeHidesKoraMode.Both)]
    public async Task EscapeCommandsSaveOnlyTheModeAndResetToNever(string text, EscapeHidesKoraMode mode)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var model = fixture.ViewModel;
        model.EscapeHidesOptions.Select(choice => choice.ToString()).Should().Equal("Never", "Chat window", "Workbench", "Both");
        model.ShouldHideOnEscape(false).Should().BeFalse();
        model.ShouldHideOnEscape(true).Should().BeFalse();
        await model.SetResponseWindowPositionAsync(new(10, 20));
        fixture.WindowActions.Clear();
        await fixture.RunAsync("set settings.appearance.response-window.escape-hides to " + text);
        model.EscapeHidesKora.Should().Be(mode);
        await fixture.RunAsync("status escape hides kora");
        model.Transcript.Should().Contain("settings.appearance.response-window.escape-hides = " + mode);
        model.ResponseWindowPosition.Should().Be(new ResponseWindowPosition(10, 20));
        model.ResponseWindowTopmostMode.Should().Be(ResponseWindowTopmostMode.CompactOnly);
        model.SelectedEscapeHides.Mode.Should().Be(mode);
        await fixture.RunAsync("reset settings.appearance.response-window.escape-hides");
        model.SelectedEscapeHides.Mode.Should().Be(EscapeHidesKoraMode.Never);
        model.SelectedEscapeHides = model.EscapeHidesOptions.Single(choice => choice.Mode == EscapeHidesKoraMode.Both);
        await model.PreferenceUpdate;
        fixture.WindowActions.Should().BeEmpty();
        fixture.AppearancePreferences.SaveException = new IOException("Escape save failed");
        model.SelectedEscapeHides = model.EscapeHidesOptions.Single(choice => choice.Mode == EscapeHidesKoraMode.Workbench);
        await model.PreferenceUpdate;
        model.SelectedEscapeHides.Mode.Should().Be(EscapeHidesKoraMode.Both);
        model.ResponseBody.Should().Contain("Escape save failed");
        FluentActions.Invoking(() => model.SelectedEscapeHides = null!).Should().Throw<ArgumentNullException>();
        fixture.WindowActions.Should().ContainSingle("the failed native save displays the standard failure notice");
        fixture.WindowActions.Clear();
        fixture.AppearancePreferences.SaveException = null;
        await model.ResetEscapeHidesKoraCommand.ExecuteAsync();
        model.EscapeHidesKora.Should().Be(EscapeHidesKoraMode.Never);
        fixture.WindowActions.Should().BeEmpty();
    }

    [Fact]
    public async Task ResponseWindowSelectionsPersistAndFailedWritesRestoreConfirmedSelections()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var model = fixture.ViewModel;
        model.ResponseVisibilityOptions.Select(choice => choice.ToString()).Should().Equal("Always show", "Hide when idle");
        model.ResponseTopmostOptions.Select(choice => choice.ToString())
            .Should().Equal("Never", "Chat window only", "Workbench only", "Always");
        model.SelectedResponseTopmost = model.ResponseTopmostOptions.Single(
            choice => choice.Mode == ResponseWindowTopmostMode.ExpandedOnly);
        await model.PreferenceUpdate;
        model.SelectedResponseTopmost.Mode.Should().Be(ResponseWindowTopmostMode.ExpandedOnly);
        model.IsResponseTopmost(expanded: true).Should().BeTrue();
        model.IsResponseTopmost(expanded: false).Should().BeFalse();
        model.SelectedResponseVisibility = model.ResponseVisibilityOptions.Single(choice => choice.AlwaysShow);
        await model.PreferenceUpdate;
        model.IsResponseAlwaysVisible.Should().BeTrue();
        fixture.AppearancePreferences.SaveException = new IOException("Cannot save");
        model.SelectedResponseTopmost = model.ResponseTopmostOptions.Single(choice => choice.Mode == ResponseWindowTopmostMode.Always);
        await model.PreferenceUpdate;
        model.SelectedResponseTopmost.Mode.Should().Be(ResponseWindowTopmostMode.ExpandedOnly);
        model.SelectedResponseVisibility.AlwaysShow.Should().BeTrue();
        model.ResponseBody.Should().Contain("Cannot save");
        FluentActions.Invoking(() => model.SelectedResponseTopmost = null!).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => model.SelectedResponseVisibility = null!).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => model.ResponseWindowTopmostMode = (ResponseWindowTopmostMode)99)
            .Should().NotThrow("the UI queue reports failed operations rather than throwing across the dispatcher");
        await model.PreferenceUpdate;
        model.ResponseWindowTopmostMode.Should().Be(ResponseWindowTopmostMode.ExpandedOnly);
    }

    [Theory]
    [InlineData("never", ResponseWindowTopmostMode.Never)]
    [InlineData("compact", ResponseWindowTopmostMode.CompactOnly)]
    [InlineData("expanded", ResponseWindowTopmostMode.ExpandedOnly)]
    [InlineData("always", ResponseWindowTopmostMode.Always)]
    public async Task ResponseTopmostCommandsPersistTheExactModeAndResetToCompact(
        string value, ResponseWindowTopmostMode mode)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        fixture.ViewModel.ResponseWindowTopmostMode.Should().Be(ResponseWindowTopmostMode.CompactOnly);
        await fixture.RunAsync("set settings.appearance.response-window.topmost to " + value);
        fixture.ViewModel.ResponseWindowTopmostMode.Should().Be(mode);
        await fixture.RunAsync("get settings.appearance.response-window.topmost");
        fixture.ViewModel.Transcript.Should().Contain("= " + mode);
        await fixture.RunAsync("reset settings.appearance.response-window.topmost");
        fixture.ViewModel.ResponseWindowTopmostMode.Should().Be(ResponseWindowTopmostMode.CompactOnly);
        fixture.ViewModel.IsResponseAlwaysVisible.Should().BeFalse();
    }

    [Fact]
    public async Task ResponseWindowCommandsPreserveCompanionsPositionTimeoutAndExistingResponseWithoutSpeechOrReveal()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var position = new ResponseWindowPosition(-200, 70);
        await fixture.ViewModel.SetResponseWindowPositionAsync(position);
        fixture.ViewModel.SetResponseTimeoutSeconds(17).Should().BeTrue();
        var title = fixture.ViewModel.ResponseTitle;
        var body = fixture.ViewModel.ResponseBody;
        fixture.WindowActions.Clear();
        fixture.TextToSpeech.ClearSpokenResponse();
        fixture.Audit.Events.Clear();

        foreach (var text in new[]
        {
            "keep responses visible", "stop keeping response window on top",
            "get settings.appearance.response-window.always-show", "status response window topmost",
        })
        {
            await fixture.RunAsync("Kora, " + text);
        }
        fixture.ViewModel.Transcript.Should().Contain("settings.appearance.response-window.topmost = Never");
        fixture.AppearancePreferences.SavedResponseWindowSettings.Should().Be(new ResponseWindowSettings(true, false, position));
        await fixture.RunAsync("reset settings.appearance.response-window.always-show");
        fixture.AppearancePreferences.SavedResponseWindowSettings.Should().Be(new ResponseWindowSettings(false, false, position));
        await fixture.RunAsync("reset response window topmost");
        fixture.AppearancePreferences.SavedResponseWindowSettings.Should().Be(new ResponseWindowSettings(false, ResponseWindowTopmostMode.CompactOnly, position));
        fixture.ViewModel.ResponseTimeoutSeconds.Should().Be(17);
        fixture.ViewModel.ResponseTitle.Should().Be(title);
        fixture.ViewModel.ResponseBody.Should().Be(body);
        fixture.WindowActions.Should().BeEmpty();
        fixture.TextToSpeech.SpokenText.Should().BeNull();

        fixture.Audit.Events.Should().HaveCount(8).And.OnlyContain(item =>
            item.ActionId == "configuration.response-window" && item.Initiator == SecurityAuditInitiator.TypedCommand);
    }

    [Fact]
    public async Task ResponseWindowInspectionAndNoopArePassiveAndDistinguishMissingDefaults()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var events = fixture.Audit.Events.Count;
        fixture.WindowActions.Clear();
        await fixture.RunAsync("list response window settings");
        fixture.ViewModel.Transcript.Should().Contain("declared defaults; no saved preference")
            .And.Contain("settings.appearance.response-window.always-show = false").And.Contain("settings.appearance.response-window.topmost = CompactOnly");
        await fixture.RunAsync("get settings.appearance.response-window.topmost");
        fixture.ViewModel.Transcript.Should().Contain("declared defaults; no saved preference");
        await fixture.RunAsync("reset settings.appearance.response-window.topmost");
        fixture.ViewModel.Transcript.Should().Contain("unchanged; no write or effect");
        fixture.AppearancePreferences.SavedResponseWindowSettings.Should().BeNull();
        fixture.Audit.Events.Should().HaveCount(events);
        fixture.WindowActions.Should().BeEmpty();
        HostActivity.Current.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResponseWindowVoiceCommandsUseCurrentNameAndTheOriginalAdmittedContext(bool topmost)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        fixture.ViewModel.AssistantNameInput = "Nova";
        await fixture.ViewModel.ApplyAssistantNameCommand.ExecuteAsync();
        var request = HostRequest.Create(RequestOrigin.ActivatedVoice);
        var observed = new List<HostRequest>();
        fixture.Audit.BeforeWrite = audit =>
        {
            if (string.Equals(audit.ActionId, "configuration.response-window", StringComparison.Ordinal))
            {
                observed.Add(HostActivity.RequireCurrent().Request);
            }
        };
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await fixture.RaiseActivatedTranscriptAsync(topmost
            ? "Nova, stop keeping response window on top" : "Nova, keep responses visible", 0.95f);
        observed.Should().HaveCount(2).And.OnlyContain(item => item.Origin == RequestOrigin.ActivatedVoice);
        observed[1].Should().BeSameAs(observed[0]);
        observed[0].Should().NotBeSameAs(request, "a newly activated callback owns its own host request");
        fixture.Audit.Events.Where(item => string.Equals(item.ActionId, "configuration.response-window", StringComparison.Ordinal))
            .Should().HaveCount(2).And.OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
        fixture.Voice.StartedPhrases.Should().Contain("Nova keep responses visible")
            .And.Contain("Kora keep responses visible").And.NotContain("Aria keep responses visible");

        activity.Complete(HostOperationOutcome.Completed);
    }

    [Fact]
    public async Task ResponseWindowDispatchedCommandRetainsOriginalVoiceContextAcrossNativeSetterAndAudit()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var request = HostRequest.Create(RequestOrigin.ActivatedVoice);
        var observed = new List<HostRequest>();
        fixture.Audit.BeforeWrite = audit =>
        {
            if (string.Equals(audit.ActionId, "configuration.response-window", StringComparison.Ordinal))
            {
                observed.Add(HostActivity.RequireCurrent().Request);
            }
        };
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await fixture.ViewModel.ExecuteResponseWindowCommandAsync(
            new(AppearanceCommandOperation.Set, ResponseWindowOption.AlwaysShow, true),
            SecurityAuditInitiator.VoiceCommand, TestContext.Current.CancellationToken);
        observed.Should().HaveCount(2).And.OnlyContain(item => item == request);
        HostActivity.RequireCurrent().Request.Should().BeSameAs(request);
        activity.Complete(HostOperationOutcome.Completed);
    }

    [Fact]
    public async Task ResponseWindowCommandsRejectUnavailableNameAndLostOwnerWithoutPersistence()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        fixture.NamePreferences.Name = "Supported Commands";
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("Kora, keep responses visible");
        fixture.ViewModel.Transcript.Should().Be("The assistant's name cannot be used for commands right now; no response-window setting changed. Type the command without the name, or review the assistant name.");
        fixture.ViewModel.BindCallOwnershipGate(() => false);
        await fixture.ViewModel.ExecuteResponseWindowCommandAsync(
            new(AppearanceCommandOperation.Get, ResponseWindowOption.Topmost), SecurityAuditInitiator.TypedCommand,
            TestContext.Current.CancellationToken);
        fixture.ViewModel.Transcript.Should().Contain("owning unlocked host");
        fixture.AppearancePreferences.SavedResponseWindowSettings.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResponseWindowSavedStateMustBeKnownAndMatchTheNativeState(bool malformed)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        if (malformed) { fixture.AppearancePreferences.LoadException = new InvalidDataException("Invalid window state"); }
        else { fixture.AppearancePreferences.ResponseWindowSettings = new(true, false, new(9, 10)); }
        await fixture.RunAsync("set settings.appearance.response-window.topmost to false");
        fixture.ViewModel.Transcript.Should().Contain("not confirmed");
        (await fixture.ViewModel.SetResponseAlwaysVisibleAsync(true)).Should().BeFalse();
        fixture.AppearancePreferences.SavedResponseWindowSettings.Should().BeNull();
        fixture.ViewModel.IsResponseAlwaysVisible.Should().BeFalse();
        fixture.Audit.Events.Should().NotContain(item => item.ActionId == "configuration.response-window");
    }

    [Fact]
    public async Task ResponseWindowCommandsCannotWriteDefaultsAfterFailedInitializationOrCancellation()
    {
        var fixture = new Fixture();
        fixture.AppearancePreferences.LoadException = new InvalidDataException("Invalid saved preferences");
        await fixture.ViewModel.InitializeAsync();
        fixture.AppearancePreferences.LoadException = null;
        await fixture.RunAsync("keep responses visible");
        fixture.ViewModel.Transcript.Should().Contain("unconfirmed");
        (await fixture.ViewModel.SetResponseAlwaysVisibleAsync(true)).Should().BeFalse();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await fixture.ViewModel.ExecuteResponseWindowCommandAsync(
            new(AppearanceCommandOperation.Set, ResponseWindowOption.Topmost, false),
            SecurityAuditInitiator.TypedCommand, cancelled.Token);
        fixture.ViewModel.Transcript.Should().Contain("not confirmed");
        fixture.AppearancePreferences.SavedResponseWindowSettings.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResponseWindowSaveFailureOrUncertainAuditNeverReportsSuccess(bool terminalAuditFailure)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var title = fixture.ViewModel.ResponseTitle;
        var body = fixture.ViewModel.ResponseBody;
        fixture.WindowActions.Clear();
        fixture.TextToSpeech.ClearSpokenResponse();
        if (terminalAuditFailure)
        {
            fixture.Audit.BeforeWrite = audit =>
            {
                if (string.Equals(audit.ActionId, "configuration.response-window", StringComparison.Ordinal)
                    && audit.Outcome == SecurityAuditOutcome.Succeeded)
                {
                    throw new IOException("Terminal receipt failed");
                }
            };
        }
        else { fixture.AppearancePreferences.SaveException = new IOException("Window save failed"); }
        await fixture.RunAsync("keep responses visible");
        fixture.ViewModel.Transcript.Should().Contain("not confirmed").And.NotContain("; saved");
        fixture.ViewModel.IsResponseAlwaysVisible.Should().BeFalse();
        fixture.ViewModel.ResponseTitle.Should().Be(title);
        fixture.ViewModel.ResponseBody.Should().Be(body);
        fixture.WindowActions.Should().BeEmpty();
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        if (terminalAuditFailure)
        {
            fixture.AppearancePreferences.SavedResponseWindowSettings!.AlwaysShow.Should().BeTrue();
            await fixture.RunAsync("get settings.appearance.response-window.always-show");
            fixture.ViewModel.Transcript.Should().Contain("uncertain");
        }
        else { fixture.AppearancePreferences.SavedResponseWindowSettings.Should().BeNull(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResponseWindowPendingWriteRejectsCompetingCommandAndRetiresOriginalAdmission(bool revokeAfterWrite)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var token = TestContext.Current.CancellationToken;
        fixture.Audit.BeforeWrite = audit =>
        {
            if (!string.Equals(audit.ActionId, "configuration.response-window", StringComparison.Ordinal)
                || audit.Outcome != (revokeAfterWrite ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Requested)) { return; }
            entered.SetResult();
            release.Wait(token);
        };
        var first = fixture.RunAsync("keep responses visible");
        try
        {
            await entered.Task.WaitAsync(token);
            await fixture.ViewModel.ExecuteResponseWindowCommandAsync(
                new(AppearanceCommandOperation.Set, ResponseWindowOption.Topmost, false), SecurityAuditInitiator.TypedCommand, token);
            fixture.ViewModel.Transcript.Should().Contain("unavailable");
            fixture.PrivacyObservation.Current = fixture.PrivacyObservation.Current with { TopologyRevision = 123 };
        }
        finally { release.Set(); }
        await first;
        fixture.ViewModel.Transcript.Should().Contain("not confirmed");
        fixture.ViewModel.IsResponseAlwaysVisible.Should().BeFalse();
        fixture.ViewModel.IsResponseWindowTopmost.Should().BeTrue();
        fixture.AppearancePreferences.SavedResponseWindowSettings.Should().Be(
            revokeAfterWrite ? new ResponseWindowSettings(true, ResponseWindowTopmostMode.CompactOnly, null) : null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResponseWindowNaturalOffChangesOnlyAddressedOption(bool alwaysShow)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        await fixture.ViewModel.SetResponseAlwaysVisibleAsync(true);
        await fixture.ViewModel.SetResponseWindowTopmostAsync(true);
        await fixture.RunAsync(alwaysShow ? "allow responses to hide" : "stop keeping response window on top");
        fixture.ViewModel.IsResponseAlwaysVisible.Should().Be(!alwaysShow);
        fixture.ViewModel.IsResponseWindowTopmost.Should().Be(alwaysShow);
    }

    [Theory]
    [InlineData("lock")]
    [InlineData("owner")]
    [InlineData("call")]
    public async Task ResponseWindowNativeCommandCannotPersistAfterOriginalHostAdmissionRetires(string transition)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        fixture.Audit.BeforeWrite = audit =>
        {
            if (!string.Equals(audit.ActionId, "configuration.response-window", StringComparison.Ordinal)
                || audit.Outcome != SecurityAuditOutcome.Requested) { return; }
            switch (transition)
            {
                case "lock": fixture.Session.IsUnlocked = false; break;
                case "owner": fixture.ViewModel.BindCallOwnershipGate(static () => false); break;
                default: fixture.CallState.SetState(Kora.Core.Communication.CallState.Active); break;
            }
        };
        await fixture.RunAsync("keep responses visible");
        await fixture.ViewModel.CallClosureTask;
        fixture.ViewModel.Transcript.Should().Contain("not confirmed");
        fixture.ViewModel.IsResponseAlwaysVisible.Should().BeFalse();
        fixture.AppearancePreferences.SavedResponseWindowSettings.Should().BeNull();
        fixture.Audit.Events.Should().Contain(item => item.ActionId == "configuration.response-window"
            && item.Outcome == SecurityAuditOutcome.Failed);
    }
}
