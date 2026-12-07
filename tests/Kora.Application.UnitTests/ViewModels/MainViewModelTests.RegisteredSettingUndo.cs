using AwesomeAssertions;

using Kora.Application.Configuration.RegisteredSettings;
using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Communication;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("set settings.speech-audio.output.summary-words to 40", true)]
    [InlineData("set settings.speech-audio.output.playback-volume to 30", true)]
    [InlineData("set settings.responses.output.default-mode to VisualOnly", true)]
    [InlineData("set settings.appearance.response-window.response-timeout to 15", true)]
    [InlineData("set settings.speech-audio.output.summary-words to 40", false)]
    [InlineData("set settings.speech-audio.output.playback-volume to 30", false)]
    [InlineData("set settings.responses.output.default-mode to VisualOnly", false)]
    [InlineData("set settings.appearance.response-window.response-timeout to 15", false)]
    public async Task NativeAndActivatedVoiceUndoShareOneReviewAndAuthoritativeResult(string setter, bool voiceReview)
    {
        var f = new Fixture(enablePlaybackVolume: true, enableResponseModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        await using var model = f.ViewModel;
        await model.InitializeAsync();
        await f.RunAsync(setter);
        var count = f.Audit.Events.Count;
        var selection = f.Preferences.LoadSelection();
        var provider = model.SelectedSpeechProvider;
        Task Native(RegisteredSettingSuggestionOperation operation) => HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => model.ExecuteSettingsUndoAsync(operation, SecurityAuditInitiator.LocalUser,
                TestContext.Current.CancellationToken, static () => true));
        if (voiceReview) { await f.RaiseActivatedTranscriptAsync("Kora, undo the last settings change", 1); }
        else { await Native(RegisteredSettingSuggestionOperation.Review); }
        model.CanConfirmSettingsUndo.Should().BeTrue();
        model.SettingsUndoDescription.Should().Contain("current").And.Contain("restore").And.Contain("shared device-local");
        f.Audit.Events.Should().HaveCount(count);
        f.TextToSpeech.ClearSpokenResponse();

        if (voiceReview) { await Native(RegisteredSettingSuggestionOperation.Confirm); }
        else { await f.RaiseActivatedTranscriptAsync("Kora, confirm settings undo", 1); }

        model.SettingsUndoDescription.Should().Contain("undone by a new audited write");
        model.ResponseBody.Should().Contain("restored").And.Contain("default").And.Contain("Undo consumed; no redo");
        model.CanConfirmSettingsUndo.Should().BeFalse();
        model.CanReviewSettingsUndo.Should().BeFalse();
        f.Preferences.SummaryLimits.Should().BeNull();
        f.VolumePreferences.Value.Should().BeNull();
        f.OutputPreferences.Mode.Should().BeNull();
        f.AppearancePreferences.LoadResponseTimeoutSeconds().Should().BeNull();
        f.Audit.Events.Skip(count).Select(item => item.Outcome).Should()
            .Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        f.Audit.Events.Skip(count).Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
        f.Preferences.LoadSelection().Should().Be(selection);
        model.SelectedSpeechProvider.Should().BeSameAs(provider);
        f.TextToSpeech.SpokenText.Should().BeNull();

        f.Session.LockCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("set settings.speech-audio.output.summary-words to 40")]
    [InlineData("set settings.speech-audio.output.playback-volume to 30")]
    [InlineData("set settings.responses.output.default-mode to VisualOnly")]
    public async Task OriginalTypedUndoReviewsConfirmsAndConsumesSameAuthoritativePreference(string setter)
    {
        var f = new Fixture(enablePlaybackVolume: true, enableResponseModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        await using var model = f.ViewModel;
        await model.InitializeAsync();
        await f.RunAsync(setter);
        var count = f.Audit.Events.Count;
        var selection = f.Preferences.LoadSelection();
        var consent = model.HasVoiceConsent;
        var provider = model.SelectedSpeechProvider;
        f.TextToSpeech.ClearSpokenResponse();
        await f.RunAsync("undo the last settings change");
        model.CanConfirmSettingsUndo.Should().BeTrue();
        model.SettingsUndoDescription.Should().Contain("current").And.Contain("restore");
        f.Audit.Events.Should().HaveCount(count);
        await f.RunAsync("confirm settings undo");
        model.SettingsUndoDescription.Should().Contain("undone by a new audited write");
        model.CanReviewSettingsUndo.Should().BeFalse();
        model.CanConfirmSettingsUndo.Should().BeFalse();
        f.Preferences.SummaryLimits.Should().BeNull();
        f.VolumePreferences.Value.Should().BeNull();
        f.OutputPreferences.Mode.Should().BeNull();
        f.Audit.Events.Should().HaveCount(count + 2);
        f.Preferences.LoadSelection().Should().Be(selection);
        model.SelectedSpeechProvider.Should().BeSameAs(provider);
        model.HasVoiceConsent.Should().Be(consent);
        model.IsVoiceEnabled.Should().BeFalse();
        f.TextToSpeech.SpokenText.Should().BeNull();

        f.Session.LockCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("hidden")]
    [InlineData("ownership")]
    [InlineData("privacy")]
    [InlineData("drift")]
    [InlineData("failure")]
    public async Task NativeUndoPreservesReviewLifetimeAndExplicitFailure(string loss)
    {
        var f = new Fixture();
        await using var admission = f.OutputAdmission;
        await using var model = f.ViewModel;
        await model.InitializeAsync();
        model.ThemeMode = ApplicationThemeMode.Dark;
        await model.AppearanceUpdate;
        var live = true;
        Task Native(RegisteredSettingSuggestionOperation operation) => HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => model.ExecuteSettingsUndoAsync(operation, SecurityAuditInitiator.LocalUser,
                TestContext.Current.CancellationToken, () => live));
        await Native(RegisteredSettingSuggestionOperation.Review);
        model.CanConfirmSettingsUndo.Should().BeTrue();
        var writes = f.Audit.Events.Count;
        switch (loss)
        {
            case "cancel": await Native(RegisteredSettingSuggestionOperation.Cancel); break;
            case "hidden": live = false; break;
            case "ownership": model.BindCallOwnershipGate(static () => false); break;
            case "privacy": model.CloseForObservedPrivacyEvent("fixture", true); break;
            case "drift": f.AppearancePreferences.Mode = ApplicationThemeMode.Light; break;
            case "failure": f.AppearancePreferences.SaveException = new IOException("fixture save"); break;
        }
        await Native(RegisteredSettingSuggestionOperation.Confirm);
        model.SettingsUndoDescription.Should().Contain(loss is "failure" ? "unconfirmed" : "not confirmed");
        f.AppearancePreferences.Mode.Should().NotBeNull();
        if (loss is not "failure") { f.Audit.Events.Should().HaveCount(writes); }
        f.TextToSpeech.SpokenText.Should().BeNull();

    }

    [Fact]
    public async Task NativeAppearanceUndoUsesTheExistingSetterAndRestoresUnsavedDefault()
    {
        var f = new Fixture();
        await using var admission = f.OutputAdmission;
        await using var model = f.ViewModel;
        await model.InitializeAsync();
        model.ThemeMode = ApplicationThemeMode.Dark;
        await model.AppearanceUpdate;
        var events = f.Audit.Events.Count;
        await f.RunAsync("undo the last settings change");
        model.CanConfirmSettingsUndo.Should().BeTrue();
        foreach (var operation in new[] { RegisteredSettingSuggestionOperation.Review, RegisteredSettingSuggestionOperation.Confirm })
        {
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => model.ExecuteSettingsUndoAsync(operation,
                SecurityAuditInitiator.LocalUser, TestContext.Current.CancellationToken, static () => true));
        }
        f.AppearancePreferences.Mode.Should().BeNull();
        model.ThemeMode.Should().Be(ApplicationThemeMode.System);
        model.SettingsUndoDescription.Should().Contain("undone");
        f.Audit.Events.Should().HaveCount(events + 2);
    }

    [Theory]
    [InlineData("voice")]
    [InlineData("native-review")]
    [InlineData("native-confirm")]
    [InlineData("cancel")]
    [InlineData("typed")]
    public async Task AppearanceUndoUsesExistingCommandsAndExactReadbackBeforeVoiceWrite(string route)
    {
        var f = await ReplyHostAsync();
        await using var admission = f.OutputAdmission;
        await using var model = f.ViewModel;
        model.ThemeMode = ApplicationThemeMode.Dark;
        await model.AppearanceUpdate;
        f.TextToSpeech.ClearSpokenResponse();
        var audits = f.Audit.Events.Count;
        Task Native(RegisteredSettingSuggestionOperation operation) => HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => model.ExecuteSettingsUndoAsync(operation, SecurityAuditInitiator.LocalUser,
                TestContext.Current.CancellationToken, static () => true));
        if (route is "native-review") { await Native(RegisteredSettingSuggestionOperation.Review); }
        else if (route is "typed") { await f.RunAsync("undo the last settings change"); }
        else { await f.RaiseActivatedTranscriptAsync("Kora, undo the last settings change", 1); }
        model.CanConfirmSettingsUndo.Should().BeTrue();
        f.AppearancePreferences.Mode.Should().Be(ApplicationThemeMode.Dark);
        f.Audit.Events.Should().HaveCount(audits);

        if (route is "native-confirm") { await Native(RegisteredSettingSuggestionOperation.Confirm); }
        else if (route is "typed") { await f.RunAsync("confirm settings undo"); }
        else { await f.RaiseActivatedTranscriptAsync("Kora, " + (route is "cancel" ? "cancel settings undo" : "confirm settings undo"), 1); }

        f.AppearancePreferences.Mode.Should().Be(route is "cancel" ? ApplicationThemeMode.Dark : null);
        model.CanConfirmSettingsUndo.Should().BeFalse();
        if (route is "typed") { f.TextToSpeech.SpokenText.Should().BeNull(); }
        else
        {
            f.TextToSpeech.SpokenText.Should().Contain("settings.appearance.theme-and-reading.theme")
                .And.Contain("current dark (saved); restore system (default)");
        }
        f.Audit.Events.Skip(audits).Should().HaveCount(route is "cancel" ? 0 : 2);
        if (route is not "typed")
        { f.Audit.Events.Skip(audits).Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand); }
    }

    [Theory]
    [InlineData("output-disabled")]
    [InlineData("speech-failure")]
    [InlineData("drift")]
    [InlineData("newer-change")]
    [InlineData("privacy")]
    [InlineData("call")]
    public async Task AppearanceVoiceUndoRefusesForbiddenFailedOrStaleReadback(string loss)
    {
        var f = await ReplyHostAsync();
        await using var admission = f.OutputAdmission;
        await using var model = f.ViewModel;
        model.ThemeMode = ApplicationThemeMode.Dark;
        await model.AppearanceUpdate;
        f.TextToSpeech.ClearSpokenResponse();
        if (loss is "output-disabled") { model.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        if (loss is "speech-failure") { f.TextToSpeech.SpeakException = new IOException("Synthetic playback refusal."); }
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (loss is "drift") { f.AppearancePreferences.Mode = ApplicationThemeMode.Light; }
            if (loss is "newer-change") { model.IsReducedMotionEnabled = true; }
            if (loss is "privacy") { model.CloseForObservedPrivacyEvent("fixture", true); }
            if (loss is "call") { f.CallState.SetState(CallState.Active); }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, undo the last settings change", 1);
        await model.AppearanceUpdate;
        model.CanConfirmSettingsUndo.Should().BeFalse();
        await f.RunAsync("confirm settings undo");
        f.AppearancePreferences.Mode.Should().NotBeNull();
    }

    [Fact]
    public async Task AppearanceUndoReadbackIsJoinedAndCannotAdmitAReentrantUndo()
    {
        var f = await ReplyHostAsync();
        await using var admission = f.OutputAdmission;
        var model = f.ViewModel;
        model.ThemeMode = ApplicationThemeMode.Dark;
        await model.AppearanceUpdate;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.TextToSpeech.IgnoreSpeakCancellation = true;
        f.TextToSpeech.BeforeSpeak = () =>
        {
            f.TextToSpeech.SpeakGate = release;
            entered.SetResult();
        };
        var pending = f.RaiseActivatedTranscriptAsync("Kora, undo the last settings change", 1);
        Task closing = Task.CompletedTask;
        try
        {
            await entered.Task.WaitAsync(TestContext.Current.CancellationToken);
            model.CanConfirmSettingsUndo.Should().BeFalse();
            await FluentActions.Awaiting(() => HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
                () => model.ExecuteSettingsUndoAsync(RegisteredSettingSuggestionOperation.Confirm,
                    SecurityAuditInitiator.LocalUser, TestContext.Current.CancellationToken, static () => true)))
                .Should().ThrowAsync<InvalidOperationException>();
            closing = model.DisposeAsync().AsTask();
            closing.IsCompleted.Should().BeFalse();
        }
        finally { release.TrySetResult(); }
        await Task.WhenAll(pending, closing);
        f.AppearancePreferences.Mode.Should().Be(ApplicationThemeMode.Dark);
        model.CanConfirmSettingsUndo.Should().BeFalse();
    }

    [Fact]
    public async Task UndoWithoutAReceiptAndAfterDisposalCannotFallThroughToModel()
    {
        var f = new Fixture();
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        await f.RunAsync("undo the last settings change");
        f.ViewModel.SettingsUndoDescription.Should().Contain("not confirmed");
        await f.RunAsync("cancel settings undo");
        f.ViewModel.SettingsUndoDescription.Should().Contain("cancelled");

        f.ViewModel.Dispose();
        await FluentActions.Awaiting(() => HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () =>
            f.ViewModel.ExecuteSettingsUndoAsync(RegisteredSettingSuggestionOperation.Review,
                SecurityAuditInitiator.LocalUser, TestContext.Current.CancellationToken, static () => true)))
            .Should().ThrowAsync<InvalidOperationException>();
        f.ViewModel.CanReviewSettingsUndo.Should().BeFalse();
        f.ViewModel.CanConfirmSettingsUndo.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActivatedVoiceUndoUsesFreshSeparateUtterancesWithoutReplay(bool confirm)
    {
        var f = new Fixture();
        await using var admission = f.OutputAdmission;
        await using var model = f.ViewModel;
        await model.InitializeAsync();
        await f.RunAsync("set settings.speech-audio.output.summary-words to 40");
        await f.RaiseActivatedTranscriptAsync("Kora, undo the last settings change", 1);
        model.CanConfirmSettingsUndo.Should().BeTrue();
        f.TextToSpeech.ClearSpokenResponse();
        await f.RaiseActivatedTranscriptAsync(confirm ? "Kora, confirm settings undo" : "Kora, cancel settings undo", 1);
        f.Preferences.SummaryLimits.Should().Be(confirm ? null : new SpokenSummaryLimits(3, 40));
        model.CanConfirmSettingsUndo.Should().BeFalse();
        f.TextToSpeech.SpokenText.Should().BeNull();

    }

    [Theory]
    [InlineData("unprefixed")]
    [InlineData("call")]
    [InlineData("consent")]
    public async Task VoiceUndoCannotBypassPrefixCallOrConsent(string denial)
    {
        var f = new Fixture();
        await using var admission = f.OutputAdmission;
        await using var model = f.ViewModel;
        await model.InitializeAsync();
        await f.RunAsync("set settings.speech-audio.output.summary-words to 40");
        await f.RaiseActivatedTranscriptAsync("Kora, undo the last settings change", 1);
        if (denial is "call") { f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; }
        if (denial is "consent") { await model.SetVoiceConsentAsync(false); }
        if (denial is "unprefixed") { await f.RaiseActivatedTranscriptAsync("confirm settings undo", 1); }
        else { await f.RunAsync("confirm settings undo"); }
        f.Preferences.SummaryLimits.Should().Be(new SpokenSummaryLimits(3, 40));

    }

    [Fact]
    public async Task InFlightUndoIsJoinedAndCannotAdmitAnotherNativeOperation()
    {
        var f = new Fixture();
        await using var admission = f.OutputAdmission;
        await using var model = f.ViewModel;
        await model.InitializeAsync();
        model.ThemeMode = ApplicationThemeMode.Dark;
        await model.AppearanceUpdate;
        Task Native(RegisteredSettingSuggestionOperation operation) => HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => model.ExecuteSettingsUndoAsync(operation, SecurityAuditInitiator.LocalUser,
                TestContext.Current.CancellationToken, static () => true));
        await Native(RegisteredSettingSuggestionOperation.Review);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        f.AppearancePreferences.BeforeThemeSave = () =>
        {
            entered.TrySetResult();
            release.Wait(TestContext.Current.CancellationToken);
        };
        // Reset uses the same authoritative store boundary as Save.
        f.AppearancePreferences.BeforeRegisteredReset = f.AppearancePreferences.BeforeThemeSave;
        var pending = Native(RegisteredSettingSuggestionOperation.Confirm);
        try
        {
            await entered.Task.WaitAsync(TestContext.Current.CancellationToken);
            model.CanReviewSettingsUndo.Should().BeFalse();
            model.CanConfirmSettingsUndo.Should().BeFalse();
            await FluentActions.Awaiting(() => Native(RegisteredSettingSuggestionOperation.Review))
                .Should().ThrowAsync<InvalidOperationException>();
        }
        finally { release.Set(); }
        await pending;
        f.AppearancePreferences.Mode.Should().BeNull();
    }

    [Fact]
    public async Task KnownUndoWriteDoesNotPublishLateSuccessAfterOwnerRevocation()
    {
        var f = new Fixture();
        await using var admission = f.OutputAdmission;
        await using var model = f.ViewModel;
        await model.InitializeAsync();
        model.ThemeMode = ApplicationThemeMode.Dark;
        await model.AppearanceUpdate;
        Task Native(RegisteredSettingSuggestionOperation operation) => HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => model.ExecuteSettingsUndoAsync(operation, SecurityAuditInitiator.LocalUser,
                TestContext.Current.CancellationToken, static () => true));
        await Native(RegisteredSettingSuggestionOperation.Review);
        var body = model.ResponseBody;
        f.AppearancePreferences.BeforeRegisteredReset = () => model.BindCallOwnershipGate(static () => false);
        await Native(RegisteredSettingSuggestionOperation.Confirm);
        f.AppearancePreferences.Mode.Should().BeNull();
        model.ResponseBody.Should().Be(body);
        model.CanConfirmSettingsUndo.Should().BeFalse();
    }

    private static IEnumerable<string> WithUndoNotifications(params string[] properties) =>
        new[] { nameof(MainViewModel.SettingsUndoDescription), nameof(MainViewModel.CanReviewSettingsUndo),
            nameof(MainViewModel.CanConfirmSettingsUndo) }.Concat(properties).Concat(
            [nameof(MainViewModel.SettingsUndoDescription), nameof(MainViewModel.CanReviewSettingsUndo),
                nameof(MainViewModel.CanConfirmSettingsUndo)]);
}
