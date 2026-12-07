using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Configuration.RegisteredSettings;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Presentation;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("settings.responses.presentation.detail-presentation", "LinkOnly")]
    [InlineData("settings.speech-audio.quiet-hours.quiet-hours", "Off")]
    [InlineData("settings.sessions.execution.active-deadline-minutes", "10")]
    [InlineData("settings.speech-audio.input.maximum-capture", "50")]
    public async Task AReadbackCallbackCannotPromoteHostSystemInputToSettingReviewAuthority(string id, string value)
    {
        await using var details = new DetailPresentationConfigurationServiceTests.Fixture();
        await using var quiet = new QuietHoursConfigurationServiceTests.Fixture();
        await using var deadline = new OrdinaryDeadlineConfigurationFixture();
        var f = new Fixture(enableCaptureTiming: true);
        await using var main = f.ViewModel;
        var message = AppearanceSuggestionMessage();
        message = message with { AssistantResponse = new(message.Execution!, $"set {id} to {value}") };
        var played = false;
        RegisteredSettingSuggestions.SettingSuggestionReadback readback = (_, _, _) =>
        { played = true; return Task.CompletedTask; };
        using var input = HostActivity.BeginRoot(new(new(Guid.NewGuid()), message.Request.SessionId,
            new(Guid.NewGuid()), RequestOrigin.HostSystem), HostActivityLayer.Application, HostOperation.Request);
        Task Review() => id switch
        {
            "settings.responses.presentation.detail-presentation" => DetailPresentationSuggestionReview.ReviewAsync(details.Service,
                details.Policy, details.Time, message, static () => true, static _ => Task.CompletedTask,
                CancellationToken.None, readback: readback),
            "settings.speech-audio.quiet-hours.quiet-hours" => QuietHoursSuggestionReview.ReviewAsync(quiet.Service,
                details.Policy, message, static () => true, static _ => Task.CompletedTask,
                CancellationToken.None, readback: readback),
            "settings.sessions.execution.active-deadline-minutes" => OrdinaryTurnDeadlineSuggestionReview.ReviewAsync(deadline.Service,
                details.Policy, details.Time, message, static () => true, static _ => Task.CompletedTask,
                CancellationToken.None, readback: readback),
            _ => VoiceCaptureTimingSuggestionReview.ReviewAsync(f.CaptureTimingConfiguration!, details.Policy,
                details.Time, message, static () => true, static _ => Task.CompletedTask,
                CancellationToken.None, readback: readback),
        };
        await Assert.ThrowsAsync<InvalidOperationException>(Review);
        played.Should().BeFalse();
        details.Preferences.Writes.Should().Be(0);
        quiet.Preferences.Writes.Should().Be(0);
        deadline.Preferences.Load().Should().BeNull();
        f.CaptureTimingPreferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task ExactSettingReviewRefusesUnavailableOwnersAndFailedOrCancelledPlayback(bool unavailable, bool cancellation)
    {
        foreach (var (id, value) in new (string, string)[]
        {
            ("settings.appearance.theme-and-reading.theme", "dark"), ("settings.responses.presentation.detail-presentation", "LinkOnly"),
            ("settings.speech-audio.quiet-hours.quiet-hours", "Off"), ("settings.sessions.execution.active-deadline-minutes", "10"),
            ("settings.speech-audio.input.maximum-capture", "50"),
        })
        {
            if (unavailable && id is "settings.appearance.theme-and-reading.theme") { continue; }
            await using var details = new DetailPresentationConfigurationServiceTests.Fixture();
            await using var quiet = new QuietHoursConfigurationServiceTests.Fixture();
            await using var deadline = new OrdinaryDeadlineConfigurationFixture();
            details.Time.Now = DateTimeOffset.UtcNow;
            quiet.Time.Now = DateTimeOffset.UtcNow;
            var f = new Fixture(detailPresentationConfiguration: unavailable ? null : details.Service,
                quietHoursConfiguration: unavailable ? null : quiet.Service,
                ordinaryDeadlineConfiguration: unavailable ? null : deadline.Service, enableCaptureTiming: !unavailable);
            await using var main = f.ViewModel;
            f.Voice.Microphones = [new("0", "Headset")];
            f.Voice.DefaultMicrophoneId = "0";
            await main.InitializeAsync();
            if (!main.IsVoiceEnabled) { await main.ToggleListeningCommand.ExecuteAsync(); }
            var (store, adapter) = BindSpeechSuggestions(f);
            adapter.Answer = $"set {id} to {value}";
            await SubmitSpeechSuggestion(f, store, voice: false);
            var before = f.Audit.Events.Count;
            if (unavailable) { await f.RunAsync("review setting suggestion " + id); }
            else
            {
                f.TextToSpeech.SpeakCompletionException = cancellation
                    ? new OperationCanceledException("synthetic cancelled readback") : new IOException("synthetic failed readback");
                await DeliverMicrophoneCommandAsync(f, "review setting suggestion " + id);
            }
            main.ResponseTitle.Should().Be("Setting not confirmed.", id + ": " + main.ResponseBody);
            f.Audit.Events.Should().HaveCount(before);
            details.Preferences.Writes.Should().Be(0);
            quiet.Preferences.Writes.Should().Be(0);
            deadline.Preferences.Load().Should().BeNull();
            f.CaptureTimingPreferences.Writes.Should().Be(0);
            f.AppearancePreferences.LoadThemeMode().Should().BeNull();
            adapter.Calls.Should().Be(1);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task EveryRemainingSettingFamilyUsesExactCommandReadbackAndItsExistingWriter(bool voice, bool reset)
    {
        foreach (var (id, value) in new (string, string)[]
        {
            ("settings.responses.presentation.detail-presentation", "LinkOnly"),
            ("settings.speech-audio.quiet-hours.quiet-hours", "weekly Mon,Fri 22:00 06:00 UTC"),
            ("settings.sessions.execution.active-deadline-minutes", "10"),
            ("settings.speech-audio.input.command-start-wait", "2"),
            ("settings.speech-audio.input.reply-start-wait", "10"),
            ("settings.speech-audio.input.trailing-silence", "0.5000001"),
            ("settings.speech-audio.input.maximum-capture", "50"),
        })
        {
            await using var details = new DetailPresentationConfigurationServiceTests.Fixture();
            await using var quiet = new QuietHoursConfigurationServiceTests.Fixture();
            await using var deadline = new OrdinaryDeadlineConfigurationFixture();
            details.Time.Now = DateTimeOffset.UtcNow;
            quiet.Time.Now = DateTimeOffset.UtcNow;
            var f = new Fixture(detailPresentationConfiguration: details.Service, quietHoursConfiguration: quiet.Service,
                ordinaryDeadlineConfiguration: deadline.Service, enableCaptureTiming: true);
            await using var main = f.ViewModel;
            f.Voice.Microphones = [new("0", "Headset")];
            f.Voice.DefaultMicrophoneId = "0";
            await main.InitializeAsync();
            if (voice && !main.IsVoiceEnabled) { await main.ToggleListeningCommand.ExecuteAsync(); }
            var (store, adapter) = BindSpeechSuggestions(f);
            adapter.Answer = reset ? "reset " + id : $"set {id} to {value}";
            await SubmitSpeechSuggestion(f, store, voice);
            var before = f.Audit.Events.Count;
            f.TextToSpeech.ClearSpokenResponse();
            if (voice) { await DeliverMicrophoneCommandAsync(f, "review setting suggestion " + id); }
            else { await f.RunAsync("review setting suggestion " + id); }
            main.ResponseTitle.Should().Be("Review exact setting suggestion.", id + ": " + main.ResponseBody);
            var readback = main.ResponseBody;
            readback.Should().Contain("Default").And.Contain("shared device-local");
            if (voice) { f.TextToSpeech.SpokenText.Should().Be(readback); }
            details.Preferences.Writes.Should().Be(0);
            quiet.Preferences.Writes.Should().Be(0);
            deadline.Preferences.Load().Should().BeNull();
            f.CaptureTimingPreferences.Writes.Should().Be(0);
            if (voice) { await DeliverMicrophoneCommandAsync(f, "confirm setting change " + id); }
            else { await f.RunAsync("confirm setting change " + id); }
            main.ResponseTitle.Should().Be("Setting saved.", id + ": " + main.ResponseBody);
            if (id is "settings.responses.presentation.detail-presentation")
            { details.Preferences.Value.Should().Be(reset ? DetailPresentationMode.Offer : DetailPresentationMode.LinkOnly); }
            else if (id is "settings.speech-audio.quiet-hours.quiet-hours")
            { quiet.Preferences.Value.Should().Be(reset ? null : Kora.Core.Configuration.QuietHoursSchedule.Parse(value)); }
            else if (id is "settings.sessions.execution.active-deadline-minutes")
            { deadline.Preferences.Load().Should().Be(reset ? null : new Kora.Core.Configuration.OrdinaryTurnDeadline(10)); }
            else
            {
                f.CaptureTimingPreferences.Value.Should().Be(Kora.Core.Voice.VoiceCaptureTiming.Default.With(id, reset ? null : value));
            }
            var audits = f.Audit.Events.Skip(before).Concat(details.Audit.Events).Concat(quiet.Audit.Records).Concat(deadline.Audit.Events).ToArray();
            audits.Select(item => item.Outcome).Should().Equal(Kora.Core.Auditing.SecurityAuditOutcome.Requested,
                Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
            audits.Should().OnlyContain(item => item.Initiator == (voice
                ? Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand : Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand));
            adapter.Calls.Should().Be(1);
        }
    }

    [Theory]
    [InlineData("Offer")]
    [InlineData("LinkOnly")]
    [InlineData("OpenAutomatically")]
    [InlineData(null)]
    public async Task GenuineRetainedDetailsAdviceCompletesNativeReviewSeparateConfirmationAndActualAtomicFileReadback(string? value)
    {
        var root = Path.Combine(Path.GetTempPath(), "Kora.DetailSuggestionTests." + Guid.NewGuid().ToString("N"));
        try
        {
            await using var settings = new DetailPresentationConfigurationServiceTests.Fixture();
            var paths = new DetailSuggestionPaths(root);
            var preferences = new LocalDetailPresentationPreferences(paths);
            preferences.Save(DetailPresentationMode.LinkOnly);
            var service = new DetailPresentationConfigurationService(preferences, settings.Admission, settings.Audit, TimeProvider.System);
            var f = new Fixture(detailPresentationConfiguration: service);
            await using var main = f.ViewModel;
            await main.InitializeAsync();
            var (store, adapter) = BindSpeechSuggestions(f);
            adapter.Answer = value is null ? "reset settings.responses.presentation.detail-presentation" : "set settings.responses.presentation.detail-presentation to " + value;
            await SubmitSpeechSuggestion(f, store, voice: false);
            var message = store.RequestMessage!;
            var validations = 0;
            DetailPresentationSuggestionReview review;
            using (DetailPresentationSuggestionReviewTests.Input(message))
            {
                review = await main.ReviewDetailPresentationSuggestionAsync(message, static () => true,
                    _ => { validations++; store.RequestMessage.Should().BeSameAs(message); return Task.CompletedTask; },
                    TestContext.Current.CancellationToken);
                review.Description.Should().Contain("LinkOnly -> " + (value ?? "Offer"));
                new LocalDetailPresentationPreferences(paths).Load().Should().Be(DetailPresentationMode.LinkOnly);
                settings.Audit.Events.Should().BeEmpty();
            }
            using (review)
            using (DetailPresentationSuggestionReviewTests.Input(message))
            { (await main.ConfirmDetailPresentationSuggestionAsync(review, TestContext.Current.CancellationToken)).Should().BeTrue(); }
            var expected = DetailPresentationPreference.Parse(value) ?? DetailPresentationMode.Offer;
            new LocalDetailPresentationPreferences(paths).Load().Should().Be(expected);
            service.Description.Should().Contain(expected + " (saved)");
            validations.Should().Be(3);
            settings.Audit.Events.Select(item => item.Outcome).Should().Equal(
                Kora.Core.Auditing.SecurityAuditOutcome.Requested, Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
            Directory.GetFiles(Path.Combine(root, "Preferences")).Should().ContainSingle()
                .Which.Should().EndWith("detail-presentation.txt");
            adapter.Calls.Should().Be(1);
            store.RequestMessage.Should().BeSameAs(message);

            f.TextToSpeech.SpeakCalls.Should().Be(0);
            f.Voice.StartCalls.Should().Be(0);
        }
        finally { if (Directory.Exists(root)) { Directory.Delete(root, recursive: true); } }
    }

    private sealed record DetailSuggestionPaths(string LocalRoot) : IApplicationDataPaths
    {
        public string RoamingRoot => LocalRoot;
    }

    [Theory]
    [InlineData("save")]
    [InlineData("privacy")]
    [InlineData("source")]
    [InlineData("owner")]
    [InlineData("name")]
    [InlineData("call")]
    [InlineData("dispose")]
    public async Task RetainedDetailsAdviceUsesNativeOwnerAndRejectsChangedHostBindingsWithoutOpeningOrSpeech(string transition)
    {
        await using var settings = new DetailPresentationConfigurationServiceTests.Fixture();
        settings.Time.Now = DateTimeOffset.UtcNow;
        var f = new Fixture(detailPresentationConfiguration: settings.Service);
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        var (store, adapter) = BindSpeechSuggestions(f);
        adapter.Answer = "set settings.responses.presentation.detail-presentation to OpenAutomatically";
        await SubmitSpeechSuggestion(f, store, voice: false);
        var message = store.RequestMessage!;
        var current = true;
        var starts = f.Voice.StartCalls;
        DetailPresentationSuggestionReview review;
        using (DetailPresentationSuggestionReviewTests.Input(message))
        {
            review = await main.ReviewDetailPresentationSuggestionAsync(message, () => current, _ => Task.CompletedTask,
                TestContext.Current.CancellationToken);
        }
        settings.Preferences.Writes.Should().Be(0);
        using (review)
        {
            switch (transition)
            {
                case "privacy": f.PrivacyObservation.Current = f.PrivacyObservation.Current with { TopologyRevision = 2 }; break;
                case "source": current = false; break;
                case "owner": main.BindCallOwnershipGate(static () => false); break;
                case "name": await main.SetAssistantNameAsync("Nova"); break;
                case "call": f.CallState.SetState(Kora.Core.Communication.CallState.Active); break;
                case "dispose": main.Dispose(); break;
            }
            using var input = DetailPresentationSuggestionReviewTests.Input(message);
            if (transition is "save")
            {
                (await main.ConfirmDetailPresentationSuggestionAsync(review, TestContext.Current.CancellationToken)).Should().BeTrue();
                settings.Preferences.Value.Should().Be(DetailPresentationMode.OpenAutomatically);
                main.DetailPresentationStatus.Should().Contain("OpenAutomatically (saved)");
            }
            else
            {
                await main.Invoking(vm => vm.ConfirmDetailPresentationSuggestionAsync(review, TestContext.Current.CancellationToken))
                    .Should().ThrowAsync<InvalidOperationException>();
                settings.Preferences.Writes.Should().Be(0);
            }
        }
        f.Voice.StartCalls.Should().Be(starts);
        adapter.Calls.Should().Be(1);

        f.TextToSpeech.SpeakCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DetailsSuggestionWorkRejectsOverlapAndDisposalJoinsAwaitedSourceCheck(bool confirming)
    {
        await using var settings = new DetailPresentationConfigurationServiceTests.Fixture();
        settings.Time.Now = DateTimeOffset.UtcNow;
        var f = new Fixture(detailPresentationConfiguration: settings.Service);
        var main = f.ViewModel;
        await main.InitializeAsync();
        var (store, adapter) = BindSpeechSuggestions(f);
        adapter.Answer = "set settings.responses.presentation.detail-presentation to LinkOnly";
        await SubmitSpeechSuggestion(f, store, voice: false);
        var message = store.RequestMessage!;
        using var input = DetailPresentationSuggestionReviewTests.Input(message);
        var waiting = false;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task Validate(CancellationToken _)
        {
            if (waiting) { entered.TrySetResult(); await release.Task; }
        }
        using var review = await main.ReviewDetailPresentationSuggestionAsync(message, static () => true, Validate,
            TestContext.Current.CancellationToken);
        using var confirmation = DetailPresentationSuggestionReviewTests.Input(message);
        waiting = true;
        Task work = confirming ? main.ConfirmDetailPresentationSuggestionAsync(review, TestContext.Current.CancellationToken)
            : main.ReviewDetailPresentationSuggestionAsync(message, static () => true, Validate, TestContext.Current.CancellationToken);
        await entered.Task;
        await main.Invoking(vm => vm.ReviewDetailPresentationSuggestionAsync(message, static () => true, Validate,
            TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
        await main.Invoking(vm => vm.ConfirmDetailPresentationSuggestionAsync(review, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<InvalidOperationException>();
        main.BindDetailPresentationNativeLifetime(static () => true);
        await main.LinkOnlyDetailPresentationCommand.ExecuteAsync();
        main.Transcript.Should().Be("To change extra-details settings, use the unlocked window that owns this request. Finish the current task, dictation, question or approval first. Nothing was answered or cancelled.");
        var disposal = main.DisposeAsync().AsTask();
        work.IsCompleted.Should().BeFalse();
        disposal.IsCompleted.Should().BeFalse();
        release.SetResult();
        await FluentActions.Awaiting(() => work).Should().ThrowAsync<InvalidOperationException>();
        await disposal;
        settings.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task DetailsSuggestionsRequireAvailableMatchingOwnerWithoutSpeechBinding()
    {
        await using var settings = new DetailPresentationConfigurationServiceTests.Fixture();
        await using var foreignSettings = new DetailPresentationConfigurationServiceTests.Fixture();
        settings.Time.Now = DateTimeOffset.UtcNow;
        var f = new Fixture(detailPresentationConfiguration: settings.Service);
        var foreign = new Fixture(detailPresentationConfiguration: foreignSettings.Service);
        var unavailable = new Fixture();
        await using var main = f.ViewModel;
        await using var foreignMain = foreign.ViewModel;
        await using var unavailableMain = unavailable.ViewModel;
        await main.InitializeAsync();
        await foreignMain.InitializeAsync();
        await unavailableMain.InitializeAsync();
        var message = DetailPresentationSuggestionReviewTests.Answer("reset settings.responses.presentation.detail-presentation");
        using var input = DetailPresentationSuggestionReviewTests.Input(message);
        await unavailableMain.Invoking(vm => vm.ReviewDetailPresentationSuggestionAsync(message, static () => true,
            _ => Task.CompletedTask, TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
        using var review = await main.ReviewDetailPresentationSuggestionAsync(message, static () => true,
            _ => Task.CompletedTask, TestContext.Current.CancellationToken);
        await foreignMain.Invoking(vm => vm.ConfirmDetailPresentationSuggestionAsync(review, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<InvalidOperationException>();
        await unavailableMain.Invoking(vm => vm.ConfirmDetailPresentationSuggestionAsync(review, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => main.ConfirmDetailPresentationSuggestionAsync(null!, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<ArgumentNullException>();
        main.Dispose();
        await main.Invoking(vm => vm.ReviewDetailPresentationSuggestionAsync(message, static () => true,
            _ => Task.CompletedTask, TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
    }
}
