using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Configuration.RegisteredSettings;
using Kora.Core.Configuration;
using Kora.Core.Configuration.RegisteredSettings;
using Kora.Core.Presentation;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.Configuration;

public sealed class RegisteredSettingsTests
{
    [Theory]
    [InlineData("set appearance.theme to dark")]
    [InlineData("set appearance.presence-display to true")]
    [InlineData("set speech.playback-volume to 50")]
    [InlineData("set responses.default-mode to UI")]
    public void OldIdsCannotBecomeRegisteredSettingProposals(string answer) =>
        FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse(answer)).Should().Throw<InvalidDataException>();

    [Theory]
    [InlineData("missing")]
    [InlineData("empty")]
    [InlineData("stale-before")]
    [InlineData("stale-after")]
    [InlineData("cancelled")]
    public async Task ExactSettingReadbackRequiresCompleteTextAndCurrentAdmissionBeforeAndAfterPlayback(string failure)
    {
        using var cancellation = new CancellationTokenSource();
        var current = failure is not "stale-before";
        var played = false;
        RegisteredSettingSuggestions.SettingSuggestionReadback? playback = failure is "missing" ? null : (_, _, _) =>
        {
            played = true;
            if (failure is "stale-after") { current = false; }
            if (failure is "cancelled") { cancellation.Cancel(); }
            return Task.CompletedTask;
        };
        Task Run() => RegisteredSettingSuggestions.ReadBackAsync(playback, Kora.Core.Hosting.RequestOrigin.ActivatedVoice,
            failure is "empty" ? " \t" : "Current, proposed, default and scope.", () => current, cancellation.Token);
        if (failure is "cancelled") { await Assert.ThrowsAnyAsync<OperationCanceledException>(Run); }
        else { await Assert.ThrowsAsync<InvalidOperationException>(Run); }
        played.Should().Be(failure is "stale-after" or "cancelled");
    }

    [Fact]
    public void ExactSelectedSettingGrammarCannotGuessOrConfirmAnotherMember()
    {
        foreach (var descriptor in RegisteredSettingRegistry.Settings.Where(item => RegisteredSettingSuggestionCommand.Supports(item.Setting)))
        {
            foreach (var (prefix, operation) in new[]
            {
                ("review setting suggestion ", RegisteredSettingSuggestionOperation.Review),
                ("confirm setting change ", RegisteredSettingSuggestionOperation.Confirm),
                ("cancel setting review ", RegisteredSettingSuggestionOperation.Cancel),
            })
            {
                RegisteredSettingSuggestionCommand.ParseSetting("Nova, " + prefix + descriptor.Id, "Nova")
                    .Should().Be((descriptor.Setting, operation));
                RegisteredSettingSuggestionCommand.ParseSetting(prefix + descriptor.Id + " extra", "Nova").Should().BeNull();
            }
        }
        RegisteredSettingSuggestionCommand.ParseSetting("confirm setting change settings.speech-audio.output.voice", "Kora").Should().BeNull();
        RegisteredSettingSuggestionCommand.ParseSetting("confirm all setting changes", "Kora").Should().BeNull();
        RegisteredSettingSuggestionCommand.ParseSetting("Other, review setting suggestion settings.appearance.theme-and-reading.theme", "Nova").Should().BeNull();
    }

    [Fact]
    public void NewSettingStartupAndMicrophonePhrasesAreDisjointFromEveryFixedCommandGrammarInBothDirections()
    {
        var added = RegisteredSettingSuggestionCommand.SettingPhrases.Concat(MicrophoneVoiceCommand.FixedPhrases)
            .Concat(Kora.Application.ViewModels.MainViewModel.StartupVoicePhrases).ToArray();
        added.Should().OnlyHaveUniqueItems();
        static void RequireNoExecutableMatch(object? parsed, string because)
        {
            if (parsed is null) { return; }
            parsed.GetType().GetProperty("Operation")?.GetValue(parsed)?.ToString()
                .Should().BeOneOf(["Invalid", "Clarify"], because);
        }
        var assemblies = new[] { typeof(MicrophoneVoiceCommand).Assembly, typeof(RegisteredSettingSuggestionCommand).Assembly };
        foreach (var type in assemblies.SelectMany(assembly => assembly.GetTypes()))
        {
            if (type == typeof(MicrophoneVoiceCommand)) { continue; }
            if (type.GetProperty("FixedPhrases", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?
                .GetValue(null) is not IEnumerable<string> phrases) { continue; }
            var parse = type.GetMethod("Parse", [typeof(string), typeof(string)]);
            foreach (var phrase in phrases)
            {
                added.Should().NotContain(phrase);
                MicrophoneVoiceCommand.Parse(phrase, "Kora").Should().BeNull();
                RegisteredSettingSuggestionCommand.ParseSetting(phrase, "Kora").Should().BeNull();
            }
            if (parse is null) { continue; }
            foreach (var phrase in added)
            {
                RequireNoExecutableMatch(parse.Invoke(null, [phrase, "Kora"]), type.FullName + " must not execute " + phrase);
                RequireNoExecutableMatch(parse.Invoke(null, ["Kora, " + phrase, "Kora"]), type.FullName + " must not execute activated " + phrase);
            }
        }
    }

    [Fact]
    public void CaptureTimingAppendsToShippedRegisteredSettingIdentities()
    {
        RegisteredSettingRegistry.Settings.Select(item => item.Id).Should().Equal(
            "settings.appearance.theme-and-reading.theme", "settings.appearance.theme-and-reading.reader-text-scale", "settings.speech-audio.output.summary-words",
            "settings.speech-audio.output.summary-sentences", "settings.speech-audio.output.playback-volume", "settings.responses.output.default-mode",
            "settings.appearance.presence.show", "settings.appearance.presence.presence-timeout", "settings.appearance.presence.presence-size",
            "settings.appearance.presence.dot-size", "settings.appearance.presence.dot-density", "settings.appearance.presence.movement-speed",
            "settings.appearance.presence.speech-scaling", "settings.appearance.presence.speech-scale-amount", "settings.speech-audio.output.windows-rate",
            "settings.appearance.response-window.response-timeout", "settings.appearance.theme-and-reading.reduced-motion", "settings.speech-audio.output.voice",
            "settings.speech-audio.input.command-start-wait", "settings.speech-audio.input.reply-start-wait", "settings.speech-audio.input.trailing-silence",
            "settings.speech-audio.quiet-hours.quiet-hours", "settings.responses.presentation.detail-presentation", "settings.speech-audio.input.maximum-capture", "settings.sessions.execution.active-deadline-minutes");
        RegisteredSettingRegistry.Settings.Select(item => (int)item.Setting).Should().Equal(Enumerable.Range(0, 25));
    }

    [Fact]
    public void ClosedRegistryInspectionAndPolicyDeclareOnlyTheExistingAdmittedSubset()
    {
        RegisteredSettingRegistry.Settings.Select(item => item.Setting).Should().Equal(Enum.GetValues<RegisteredSetting>());
        RegisteredSettingRegistry.Settings.Select(item => item.Id).Should().OnlyHaveUniqueItems().And.HaveCount(25);
        foreach (var descriptor in RegisteredSettingRegistry.Settings)
        {
            RegisteredSettingRegistry.Get(descriptor.Setting).Should().BeSameAs(descriptor);
            descriptor.Scope.Should().Be("shared device-local");
            RegisteredSettingSuggestions.ModelPolicy.Should().Contain(descriptor.Id).And.Contain(descriptor.Description);
            descriptor.SuggestedValues.Should().NotBeNullOrWhiteSpace();
            RegisteredSettingSuggestions.ModelPolicy.Should().Contain(descriptor.SuggestedValues);
            RegisteredSettingSuggestions.ModelPolicy.Should().Contain(
                $"'{descriptor.Id}' ({descriptor.Description}; {descriptor.SuggestedValues}"
                + (descriptor.RequiresNativeReview ? "; native-only)" : ")"));
            descriptor.RequiresNativeReview.Should().BeFalse();
            if (descriptor.Id.StartsWith("settings.appearance.", StringComparison.Ordinal))
            {
                var appearance = AppearanceOptionRegistry.Options.Single(item => string.Equals(item.Id, descriptor.Id, StringComparison.Ordinal));
                descriptor.Description.Should().Be(appearance.Description);
                descriptor.Units.Should().Be(appearance.Units);
                descriptor.Minimum.Should().Be(appearance.Minimum);
                descriptor.Maximum.Should().Be(appearance.Maximum);
                if (appearance.Type == AppearanceValueType.Toggle)
                { descriptor.SuggestedValues.Should().Be("true/false"); }
            }
        }
        RegisteredSettingRegistry.Get(RegisteredSetting.ReaderTextScale).Minimum.Should().Be(ReaderTextScaleSettings.MinimumPercent);
        RegisteredSettingRegistry.Get(RegisteredSetting.ReaderTextScale).Maximum.Should().Be(ReaderTextScaleSettings.MaximumPercent);
        RegisteredSettingSuggestions.ModelPolicy.Should().Contain("never write authority").And.Contain("separately confirm or cancel")
            .And.Contain("Native-only entries require original local UI and separate native confirmation only")
            .And.Contain("companion cap").And.Contain("desired/effective").And.Contain("zero blocks future synthesis")
            .And.Contain("native/authentication exceptions");
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("10", 10)]
    [InlineData("60", 60)]
    public void OrdinaryTurnDeadlineSuggestionsUseOnlyExactWholeMinutesAndNativeReview(string literal, int minutes)
    {
        RegisteredSettingSuggestions.Parse("set settings.sessions.execution.active-deadline-minutes to " + literal)
            .Should().Be(new RegisteredSettingProposal.OrdinaryDeadline(new(minutes)));
        RegisteredSettingSuggestions.Parse("reset settings.sessions.execution.active-deadline-minutes")
            .Should().Be(new RegisteredSettingProposal.Reset(RegisteredSetting.OrdinaryTurnDeadline));
        var descriptor = RegisteredSettingRegistry.Get(RegisteredSetting.OrdinaryTurnDeadline);
        descriptor.RequiresNativeReview.Should().BeFalse();
        descriptor.Minimum.Should().Be(1);
        descriptor.Maximum.Should().Be(60);
        RegisteredSettingSuggestions.ModelPolicy.Should().Contain("No deadline undo").And.Contain("ordinary-turn check-in interval");
    }

    [Theory]
    [InlineData("set settings.sessions.execution.active-deadline-minutes to 0")]
    [InlineData("set settings.sessions.execution.active-deadline-minutes to 61")]
    [InlineData("set settings.sessions.execution.active-deadline-minutes to 01")]
    [InlineData("set settings.sessions.execution.active-deadline-minutes to +10")]
    [InlineData("set settings.sessions.execution.active-deadline-minutes to 1.5")]
    [InlineData("set settings.sessions.execution.active-deadline-minutes to 10 minutes")]
    [InlineData("set settings.sessions.execution.active-deadline-minutes to 10 ")]
    [InlineData("set settings.sessions.execution.active-deadline-minutes to 10\nreset settings.sessions.execution.active-deadline-minutes")]
    [InlineData("Set settings.sessions.execution.active-deadline-minutes to 10")]
    [InlineData("reset settings.sessions.execution.active-deadline-minutes to 5")]
    [InlineData("extend the running task to 10 minutes")]
    public void OrdinaryTurnDeadlineRejectsAliasesBatchCommentaryAndInvalidRanges(string answer) =>
        FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse(answer)).Should().Throw<InvalidDataException>();

    [Theory]
    [InlineData("Offer", DetailPresentationMode.Offer)]
    [InlineData("LinkOnly", DetailPresentationMode.LinkOnly)]
    [InlineData("OpenAutomatically", DetailPresentationMode.OpenAutomatically)]
    public void DetailsSuggestionsUseOnlyExactExistingModesAndNativeReview(string literal, DetailPresentationMode mode)
    {
        RegisteredSettingSuggestions.Parse("set settings.responses.presentation.detail-presentation to " + literal)
            .Should().Be(new RegisteredSettingProposal.DetailPresentation(mode));
        RegisteredSettingRegistry.Get(RegisteredSetting.DetailPresentation).RequiresNativeReview.Should().BeFalse();
        RegisteredSettingSuggestions.Parse("reset settings.responses.presentation.detail-presentation")
            .Should().Be(new RegisteredSettingProposal.Reset(RegisteredSetting.DetailPresentation));
        foreach (var invalid in new[] { literal.ToLowerInvariant(), literal + " ", " " + literal, "0",
            literal + "\nconfirm detail presentation change", literal + "\nset settings.speech-audio.output.playback-volume to 0" })
        {
            FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse("set settings.responses.presentation.detail-presentation to " + invalid))
                .Should().Throw<InvalidDataException>();
        }
        foreach (var invalid in new[] { "always open detailed results", "offer detailed results", "stop asking about details",
            "Set settings.responses.presentation.detail-presentation to " + literal, "Kora, set settings.responses.presentation.detail-presentation to " + literal })
        { FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse(invalid)).Should().Throw<InvalidDataException>(); }
    }

    [Fact]
    public void QuietHoursExtendsShippedRegistryWithoutReassigningInstalledVoiceIdentity()
    {
        ((int)RegisteredSetting.SpeechVoice).Should().Be(17);
        ((int)RegisteredSetting.CommandStartWait).Should().Be(18);
        ((int)RegisteredSetting.ReplyStartWait).Should().Be(19);
        ((int)RegisteredSetting.TrailingSilence).Should().Be(20);
        ((int)RegisteredSetting.QuietHours).Should().Be(21);
        RegisteredSettingRegistry.Get(RegisteredSetting.SpeechVoice).Id.Should().Be("settings.speech-audio.output.voice");
        RegisteredSettingRegistry.Get(RegisteredSetting.QuietHours).Id.Should().Be("settings.speech-audio.quiet-hours.quiet-hours");
        RegisteredSettingSuggestions.Parse("set settings.speech-audio.output.voice to windows-sapi / installed")
            .Should().BeOfType<RegisteredSettingProposal.InstalledVoice>();
        RegisteredSettingSuggestions.Parse("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon,Fri 22:00 06:00 UTC")
            .Should().BeOfType<RegisteredSettingProposal.QuietHours>().Which.Value.ToString()
            .Should().Be("weekly Mon,Fri 22:00 06:00 UTC");
    }

    [Theory]
    [InlineData("set settings.appearance.theme-and-reading.theme to system", RegisteredSetting.Theme)]
    [InlineData("set settings.appearance.theme-and-reading.reduced-motion to true", RegisteredSetting.ReducedMotion)]
    [InlineData("set settings.appearance.theme-and-reading.reduced-motion to false", RegisteredSetting.ReducedMotion)]
    [InlineData("set settings.appearance.theme-and-reading.theme to light", RegisteredSetting.Theme)]
    [InlineData("set settings.appearance.theme-and-reading.theme to dark", RegisteredSetting.Theme)]
    [InlineData("set settings.appearance.theme-and-reading.reader-text-scale to 75", RegisteredSetting.ReaderTextScale)]
    [InlineData("set settings.appearance.theme-and-reading.reader-text-scale to 200", RegisteredSetting.ReaderTextScale)]
    [InlineData("set settings.appearance.presence.show to false", RegisteredSetting.PresenceDisplay)]
    [InlineData("set settings.appearance.presence.show to true", RegisteredSetting.PresenceDisplay)]
    [InlineData("set settings.appearance.presence.presence-timeout to 1", RegisteredSetting.PresenceTimeout)]
    [InlineData("set settings.appearance.presence.presence-timeout to 60", RegisteredSetting.PresenceTimeout)]
    [InlineData("set settings.appearance.response-window.response-timeout to 1", RegisteredSetting.ResponseTimeout)]
    [InlineData("set settings.appearance.response-window.response-timeout to 5", RegisteredSetting.ResponseTimeout)]
    [InlineData("set settings.appearance.response-window.response-timeout to 10", RegisteredSetting.ResponseTimeout)]
    [InlineData("set settings.appearance.response-window.response-timeout to 60", RegisteredSetting.ResponseTimeout)]
    [InlineData("set settings.appearance.presence.presence-size to 240", RegisteredSetting.PresenceSize)]
    [InlineData("set settings.appearance.presence.presence-size to 600", RegisteredSetting.PresenceSize)]
    [InlineData("set settings.appearance.presence.dot-size to 50", RegisteredSetting.DotSize)]
    [InlineData("set settings.appearance.presence.dot-size to 200", RegisteredSetting.DotSize)]
    [InlineData("set settings.appearance.presence.dot-density to 25", RegisteredSetting.DotDensity)]
    [InlineData("set settings.appearance.presence.dot-density to 200", RegisteredSetting.DotDensity)]
    [InlineData("set settings.appearance.presence.movement-speed to 25", RegisteredSetting.MovementSpeed)]
    [InlineData("set settings.appearance.presence.movement-speed to 200", RegisteredSetting.MovementSpeed)]
    [InlineData("set settings.appearance.presence.speech-scaling to false", RegisteredSetting.SpeechScaling)]
    [InlineData("set settings.appearance.presence.speech-scaling to true", RegisteredSetting.SpeechScaling)]
    [InlineData("set settings.appearance.presence.speech-scale-amount to 0", RegisteredSetting.SpeechScaleAmount)]
    [InlineData("set settings.appearance.presence.speech-scale-amount to 200", RegisteredSetting.SpeechScaleAmount)]
    [InlineData("set settings.speech-audio.output.summary-words to 1", RegisteredSetting.SummaryWords)]
    [InlineData(" SET settings.speech-audio.output.summary-words to 80 ", RegisteredSetting.SummaryWords)]
    [InlineData("set settings.speech-audio.output.summary-sentences to 1", RegisteredSetting.SummarySentences)]
    [InlineData("set settings.speech-audio.output.summary-sentences to 3", RegisteredSetting.SummarySentences)]
    [InlineData("set settings.speech-audio.output.playback-volume to 0", RegisteredSetting.PlaybackVolume)]
    [InlineData("set settings.speech-audio.output.playback-volume to 100", RegisteredSetting.PlaybackVolume)]
    [InlineData("set settings.responses.output.default-mode to Hybrid", RegisteredSetting.ResponseMode)]
    [InlineData("set settings.responses.output.default-mode to VoiceOnly", RegisteredSetting.ResponseMode)]
    [InlineData("set settings.responses.output.default-mode to VisualOnly", RegisteredSetting.ResponseMode)]
    [InlineData("set settings.speech-audio.output.windows-rate to -10", RegisteredSetting.WindowsSpeechRate)]
    [InlineData("set settings.speech-audio.output.windows-rate to -1", RegisteredSetting.WindowsSpeechRate)]
    [InlineData("set settings.speech-audio.output.windows-rate to 0", RegisteredSetting.WindowsSpeechRate)]
    [InlineData("set settings.speech-audio.output.windows-rate to 10", RegisteredSetting.WindowsSpeechRate)]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to Off", RegisteredSetting.QuietHours)]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon,Fri 22:00 06:00 UTC", RegisteredSetting.QuietHours)]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon,Tue,Wed,Thu,Fri,Sat,Sun 00:00 23:59 AUS Eastern Standard Time", RegisteredSetting.QuietHours)]
    [InlineData("set settings.speech-audio.input.command-start-wait to 2", RegisteredSetting.CommandStartWait)]
    [InlineData("set settings.speech-audio.input.command-start-wait to 10", RegisteredSetting.CommandStartWait)]
    [InlineData("set settings.speech-audio.input.reply-start-wait to 5", RegisteredSetting.ReplyStartWait)]
    [InlineData("set settings.speech-audio.input.reply-start-wait to 60", RegisteredSetting.ReplyStartWait)]
    [InlineData("set settings.speech-audio.input.trailing-silence to 0.5", RegisteredSetting.TrailingSilence)]
    [InlineData("set settings.speech-audio.input.trailing-silence to 3", RegisteredSetting.TrailingSilence)]
    [InlineData("set settings.speech-audio.input.trailing-silence to 0.5000001", RegisteredSetting.TrailingSilence)]
    [InlineData("set settings.speech-audio.input.maximum-capture to 10", RegisteredSetting.MaximumCapture)]
    [InlineData("set settings.speech-audio.input.maximum-capture to 60", RegisteredSetting.MaximumCapture)]
    [InlineData("set settings.speech-audio.input.maximum-capture to 40.0000001", RegisteredSetting.MaximumCapture)]
    public void SharedParserReturnsTypedInertProposalAndExactDescriptor(string text, RegisteredSetting setting)
    {
        var proposal = RegisteredSettingSuggestions.Parse(text);
        proposal.Setting.Should().Be(setting);
        proposal.Descriptor.Should().BeSameAs(RegisteredSettingRegistry.Get(setting));
        switch (proposal)
        {
            case RegisteredSettingProposal.CaptureTiming timing:
                VoiceCaptureTiming.Default.With(timing.Descriptor.Id, VoiceCaptureTiming.Format(timing.Seconds)).Validate();
                timing.Descriptor.RequiresNativeReview.Should().BeFalse();
                timing.Descriptor.Units.Should().Be("seconds");
                break;
            case RegisteredSettingProposal.Appearance appearance:
                AppearanceOptionRegistry.Validate(appearance.Option, appearance.Value);
                break;
            case RegisteredSettingProposal.Summary summary:
                SpokenSummaryLimits.Default.With(summary.Option, summary.Value).Validate();
                break;
            case RegisteredSettingProposal.Volume volume:
                volume.Value.Percent.Should().BeInRange(0, 100);
                break;
            case RegisteredSettingProposal.ResponseMode mode:
                Enum.IsDefined(mode.Value).Should().BeTrue();
                mode.Descriptor.SuggestedValues.Should().Be("Hybrid/VoiceOnly/VisualOnly");
                mode.Descriptor.Id.Should().Be(ResponseModeCommand.OptionId);
                break;
            case RegisteredSettingProposal.WindowsRate rate:
                rate.Value.Value.Should().BeInRange(WindowsSpeechRate.Minimum, WindowsSpeechRate.Maximum);
                rate.Descriptor.Units.Should().Be("Windows native units");
                break;
            case RegisteredSettingProposal.QuietHours quiet:
                QuietHoursSchedule.Parse(quiet.Value.ToString()).Should().Be(quiet.Value);
                break;
        }
    }

    [Theory]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to off")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon 09:00 17:00 utc")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon 09:00 17:00")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon,Mon 09:00 17:00 UTC")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Fri,Mon 09:00 17:00 UTC")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Monday 09:00 17:00 UTC")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon 9:00 17:00 UTC")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon 09:00 09:00 UTC")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon 24:00 17:00 UTC")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon 09:00 17:00 Local")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon 09:00 17:00 UTC extra")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon 09:00 17:00 UTC UTC")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon 09:00 17:00 UTC ")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon 09:00 17:00 UTC\nconfirm settings.speech-audio.quiet-hours.quiet-hours")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to Off and confirm")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to {\"days\":\"Mon\",\"start\":\"09:00\",\"end\":\"17:00\",\"zone\":\"UTC\"}")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to Off\nset settings.speech-audio.output.playback-volume to 0")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to Off ")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to Off for this session")]
    [InlineData("SET settings.speech-audio.quiet-hours.quiet-hours to Off")]
    [InlineData("reset settings.speech-audio.quiet-hours.quiet-hours to Off")]
    public void QuietHoursRejectsIncompleteNoncanonicalAndExtraFields(string text) =>
        FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse(text)).Should().Throw<InvalidDataException>();

    [Theory]
    [InlineData("")]
    [InlineData("set settings.speech-audio.input.command-start-wait to 1.9999999")]
    [InlineData("set settings.speech-audio.input.command-start-wait to 10.0000001")]
    [InlineData("set settings.speech-audio.input.reply-start-wait to 4.9999999")]
    [InlineData("set settings.speech-audio.input.reply-start-wait to 60.0000001")]
    [InlineData("set settings.speech-audio.input.trailing-silence to 0.4999999")]
    [InlineData("set settings.speech-audio.input.trailing-silence to 3.0000001")]
    [InlineData("set settings.speech-audio.input.trailing-silence to 0.50000001")]
    [InlineData("set settings.speech-audio.input.trailing-silence to 0.50000000000000000000000000001")]
    [InlineData("set settings.speech-audio.input.trailing-silence to NaN")]
    [InlineData("set settings.speech-audio.input.trailing-silence to Infinity")]
    [InlineData("set settings.speech-audio.input.trailing-silence to 1.0")]
    [InlineData("set settings.speech-audio.input.trailing-silence to .5")]
    [InlineData("set settings.speech-audio.input.trailing-silence to 01")]
    [InlineData("set settings.speech-audio.input.trailing-silence to 1e0")]
    [InlineData("set settings.speech-audio.input.trailing-silence to +1")]
    [InlineData("set settings.speech-audio.input.trailing-silence to 1 s")]
    [InlineData(" set settings.speech-audio.input.trailing-silence to 1")]
    [InlineData("set settings.speech-audio.input.trailing-silence to 1\nreset settings.speech-audio.input.reply-start-wait")]
    [InlineData("reset settings.speech-audio.input.trailing-silence to 1")]
    [InlineData("reset voice.timing")]
    [InlineData("set settings.speech-audio.input.maximum-capture to 9")]
    [InlineData("set settings.speech-audio.input.maximum-capture to 61")]
    [InlineData("set settings.speech-audio.input.maximum-capture to 40.00000001")]
    [InlineData("set settings.speech-audio.input.maximum-capture to 40.0")]
    [InlineData("set settings.speech-audio.input.maximum-capture to 040")]
    [InlineData("set settings.appearance.theme-and-reading.reduced-motion to system")]
    [InlineData("set settings.appearance.theme-and-reading.reduced-motion to 1")]
    [InlineData("set appearance reduced motion to true")]
    [InlineData("set settings.appearance.theme-and-reading.reduced-motion to True")]
    [InlineData("use reduced motion")]
    [InlineData("set settings.appearance.response-window.response-timeout to 0")]
    [InlineData("set settings.appearance.theme-and-reading.reduced-motion to true\nset settings.appearance.response-window.response-timeout to 10")]
    [InlineData("set settings.appearance.presence.native-presence-renderer to true")]
    [InlineData("set settings.appearance.theme-and-reading.theme to ultraviolet")]
    [InlineData("set settings.appearance.theme-and-reading.reader-text-scale to 999")]
    [InlineData("reset settings.appearance.theme-and-reading.theme to system")]
    [InlineData("set settings.speech-audio.setup.provider to windows-sapi")]
    [InlineData("get settings.speech-audio.output.summary-words")]
    [InlineData("set settings.speech-audio.output.summary-words to 0")]
    [InlineData("set settings.speech-audio.output.summary-words to 81")]
    [InlineData("set settings.speech-audio.output.summary-sentences to 4")]
    [InlineData("set settings.speech-audio.output.summary-words to 040")]
    [InlineData("set settings.speech-audio.output.summary-words to +40")]
    [InlineData("Kora, set settings.speech-audio.output.summary-words to 40")]
    [InlineData("set spoken summary word limit to 40")]
    [InlineData("set settings.speech-audio.output.summary-words to 40\nset settings.speech-audio.output.summary-sentences to 2")]
    [InlineData("set settings.speech-audio.output.playback-volume to 01")]
    [InlineData("set settings.speech-audio.output.playback-volume to 101")]
    [InlineData("set settings.speech-audio.output.playback-volume to -1")]
    [InlineData(" SET settings.speech-audio.output.playback-volume to 30 ")]
    [InlineData("set settings.speech-audio.output.playback-volume to 30 and confirm")]
    [InlineData("I changed your settings.")]
    [InlineData("set settings.responses.output.default-mode to 1")]
    [InlineData("set settings.responses.output.default-mode to 999")]
    [InlineData("set settings.responses.output.default-mode to voiceonly")]
    [InlineData("set settings.responses.output.default-mode to VoiceOnly ")]
    [InlineData("SET settings.responses.output.default-mode to VoiceOnly")]
    [InlineData("set settings.responses.output.default-mode to Hybrid, VoiceOnly")]
    [InlineData("Kora, set settings.responses.output.default-mode to VoiceOnly")]
    [InlineData("set settings.responses.output.default-mode to VoiceOnly\nconfirm")]
    [InlineData("set responses.session-mode to VoiceOnly")]
    [InlineData("set settings.responses.output.default-mode to VoiceOnly\nset settings.speech-audio.output.playback-volume to 30")]
    [InlineData("reset settings.responses.output.default-mode to Hybrid")]
    [InlineData("set settings.speech-audio.output.windows-rate to -11")]
    [InlineData("set settings.speech-audio.output.windows-rate to 11")]
    [InlineData("set settings.speech-audio.output.windows-rate to +1")]
    [InlineData("set settings.speech-audio.output.windows-rate to -0")]
    [InlineData("set settings.speech-audio.output.windows-rate to -01")]
    [InlineData("set settings.speech-audio.output.windows-rate to 01")]
    [InlineData("set settings.speech-audio.output.windows-rate to 1.0")]
    [InlineData("set settings.speech-audio.output.windows-rate to 1 percent")]
    [InlineData(" set settings.speech-audio.output.windows-rate to -1")]
    [InlineData("SET settings.speech-audio.output.windows-rate to -1")]
    [InlineData("set settings.speech-audio.output.windows-rate to -1 ")]
    [InlineData("set settings.speech-audio.output.windows-rate to -1\nconfirm rate change")]
    [InlineData("set settings.speech-audio.output.windows-rate to -1\nset settings.speech-audio.output.playback-volume to 30")]
    [InlineData("reset settings.speech-audio.output.windows-rate to 0")]
    [InlineData("speak slower")]
    public void SharedParserRejectsUnregisteredMixedOrNoncanonicalSuggestionData(string text)
    {
        FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse(text)).Should().Throw<Exception>();
    }

    [Fact]
    public void SharedParserRejectsMissingOrOversizeSuggestionBeforeInterpretation()
    {
        FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse(new string('x', 257))).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => RegisteredSettingRegistry.Get((RegisteredSetting)999)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ResetAcceptsExactlyOneCanonicalRegisteredIdWithoutModelSuppliedDefault()
    {
        foreach (var descriptor in RegisteredSettingRegistry.Settings)
        {
            var text = $"reset {descriptor.Id}";
            if (descriptor.Setting == RegisteredSetting.SpeechVoice)
            {
                FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse(text)).Should().Throw<InvalidDataException>();
                continue;
            }
            var proposal = RegisteredSettingSuggestions.Parse(text).Should().BeOfType<RegisteredSettingProposal.Reset>().Subject;
            proposal.Descriptor.Should().BeSameAs(descriptor);
            foreach (var invalid in new[] { text + " to default", text + " to 0", text + " ", " " + text,
                text.ToUpperInvariant(), text + "\nconfirm", text + "\n" + text, "Kora, " + text, "I suggest " + text })
            {
                FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse(invalid)).Should().Throw<InvalidDataException>();
            }
        }
        foreach (var invalid in new[] { "reset settings.speech-audio.setup.provider", "reset all",
            "reset appearance", "reset security.retention", "reset unknown", "undo settings.appearance.theme-and-reading.theme" })
        { FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse(invalid)).Should().Throw<InvalidDataException>(); }
        RegisteredSettingSuggestions.ModelPolicy.Should().Contain("reset <exact ID>").And.Contain("never supply a default value");
    }

    [Theory]
    [InlineData("set settings.appearance.presence.show to 0")]
    [InlineData("set settings.appearance.presence.show to on")]
    [InlineData("set settings.appearance.presence.show to False")]
    [InlineData("set settings.appearance.presence.speech-scaling to 1")]
    [InlineData("set settings.appearance.presence.speech-scaling to system")]
    [InlineData("set settings.appearance.presence.presence-timeout to 0")]
    [InlineData("set settings.appearance.presence.presence-timeout to 61")]
    [InlineData("set settings.appearance.response-window.response-timeout to 61")]
    [InlineData("set settings.appearance.response-window.response-timeout to -1")]
    [InlineData("set settings.appearance.response-window.response-timeout to +5")]
    [InlineData("set settings.appearance.response-window.response-timeout to 05")]
    [InlineData("set settings.appearance.response-window.response-timeout to 5.0")]
    [InlineData("set settings.appearance.response-window.response-timeout to 5 seconds")]
    [InlineData("set settings.appearance.response-window.response-timeout to false")]
    [InlineData("set settings.appearance.response-window.response-timeout to 5 ")]
    [InlineData(" SET settings.appearance.response-window.response-timeout to 5")]
    [InlineData("reset settings.appearance.response-window.response-timeout to 5")]
    [InlineData("set settings.appearance.response-window.response-timeout to 5\nconfirm response timeout change")]
    [InlineData("set settings.appearance.presence.presence-size to 239")]
    [InlineData("set settings.appearance.presence.presence-size to 601")]
    [InlineData("set settings.appearance.presence.dot-size to 49")]
    [InlineData("set settings.appearance.presence.dot-size to 201")]
    [InlineData("set settings.appearance.presence.dot-density to 24")]
    [InlineData("set settings.appearance.presence.dot-density to 201")]
    [InlineData("set settings.appearance.presence.movement-speed to 24")]
    [InlineData("set settings.appearance.presence.movement-speed to 201")]
    [InlineData("set settings.appearance.presence.speech-scale-amount to -1")]
    [InlineData("set settings.appearance.presence.speech-scale-amount to 201")]
    [InlineData("set settings.appearance.presence.movement-speed to 050")]
    [InlineData("set settings.appearance.presence.movement-speed to +50")]
    [InlineData("set settings.appearance.presence.movement-speed to 50.0")]
    [InlineData("set settings.appearance.presence.movement-speed to false")]
    [InlineData("set settings.appearance.presence.movement-speed to 50 percent")]
    [InlineData("set settings.appearance.presence.movement-speed to 50 ")]
    [InlineData(" set settings.appearance.presence.movement-speed to 50")]
    [InlineData("SET settings.appearance.presence.movement-speed to 50")]
    [InlineData("set Settings.appearance.presence.movement-speed to 50")]
    [InlineData("Kora, set settings.appearance.presence.movement-speed to 50")]
    [InlineData("set appearance movement speed to 50")]
    [InlineData("set appearance.unknown to 50")]
    [InlineData("set settings.appearance.presence.movement-speed to 50\nset settings.appearance.presence.dot-size to 50")]
    [InlineData("set settings.appearance.presence.movement-speed to 50 and confirm")]
    [InlineData("I suggest: set settings.appearance.presence.movement-speed to 50")]
    public void PresenceParserRejectsInvalidOrNoncanonicalDataWithTypedFailure(string text)
    {
        FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse(text)).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("review response mode suggestion", RegisteredSettingSuggestionOperation.Review)]
    [InlineData("Nova, confirm response mode change", RegisteredSettingSuggestionOperation.Confirm)]
    [InlineData("Nova cancel response mode review", RegisteredSettingSuggestionOperation.Cancel)]
    [InlineData("Nova\t REVIEW RESPONSE MODE SUGGESTION", RegisteredSettingSuggestionOperation.Review)]
    [InlineData("Novax review response mode suggestion", null)]
    [InlineData("review response mode suggestion now", null)]
    [InlineData("yes", null)]
    [InlineData("Nova", null)]
    public void ResponseModeSuggestionCommandsAreExactAndCurrentNameAware(string input, RegisteredSettingSuggestionOperation? expected)
    {
        RegisteredSettingSuggestionCommand.Parse(input, "Nova").Should().Be(expected);
        RegisteredSettingSuggestions.ModelPolicy.Should().Contain("including VoiceOnly").And.Contain("future eligible output only");
        RegisteredSettingRegistry.Get(RegisteredSetting.ResponseMode).SuggestedValues.Should()
            .Be(string.Join("/", Enum.GetValues<ResponseOutputMode>()));
    }

    [Theory]
    [InlineData("review rate suggestion", RegisteredSettingSuggestionOperation.Review)]
    [InlineData("Nova, confirm rate change", RegisteredSettingSuggestionOperation.Confirm)]
    [InlineData("Nova cancel rate review", RegisteredSettingSuggestionOperation.Cancel)]
    [InlineData("Nova\t REVIEW RATE SUGGESTION", RegisteredSettingSuggestionOperation.Review)]
    [InlineData("Novax review rate suggestion", null)]
    [InlineData("review rate suggestion now", null)]
    [InlineData("yes", null)]
    [InlineData("Nova", null)]
    public void WindowsRateReviewCommandsAreExactAndCurrentNameAware(string input, RegisteredSettingSuggestionOperation? expected) =>
        WindowsSpeechRateSuggestionCommand.Parse(input, "Nova").Should().Be(expected);

    [Theory]
    [InlineData("review response timeout suggestion", RegisteredSettingSuggestionOperation.Review)]
    [InlineData("Nova, confirm response timeout change", RegisteredSettingSuggestionOperation.Confirm)]
    [InlineData("Nova cancel response timeout review", RegisteredSettingSuggestionOperation.Cancel)]
    [InlineData("Nova\t REVIEW RESPONSE TIMEOUT SUGGESTION", RegisteredSettingSuggestionOperation.Review)]
    [InlineData("Novax review response timeout suggestion", null)]
    [InlineData("review response timeout suggestion now", null)]
    [InlineData("yes", null)]
    [InlineData("Nova", null)]
    public void ResponseTimeoutReviewCommandsAreExactAndCurrentNameAware(string input, RegisteredSettingSuggestionOperation? expected) =>
        RegisteredSettingSuggestionCommand.ParseResponseTimeout(input, "Nova").Should().Be(expected);

    [Theory]
    [InlineData(SpeechProviderIds.Windows)]
    [InlineData(SpeechProviderIds.Kokoro)]
    public void InstalledVoiceParserAcceptsFullDomainIdWithoutRelaxingOtherFamilyBounds(string provider)
    {
        var id = new string('v', SpeechSelection.MaximumVoiceIdLength);
        var proposal = RegisteredSettingSuggestions.Parse($"set settings.speech-audio.output.voice to {provider} / {id}")
            .Should().BeOfType<RegisteredSettingProposal.InstalledVoice>().Subject;
        proposal.Value.Should().Be(new SpeechSelection(provider, id));
        proposal.Descriptor.Setting.Should().Be(RegisteredSetting.SpeechVoice);
        RegisteredSettingSuggestions.ModelPolicy.Should().Contain("supplied by the user").And.Contain("no invented IDs, catalogue discovery");
        FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse($"set settings.speech-audio.output.voice to {provider} / {id}x"))
            .Should().Throw<Exception>();
        FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse("set settings.appearance.theme-and-reading.theme to dark" + new string(' ', 256)))
            .Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("set settings.speech-audio.output.voice to default")]
    [InlineData("set settings.speech-audio.output.voice to kokoro / ")]
    [InlineData("set settings.speech-audio.output.voice to kokoro /  second")]
    [InlineData("set settings.speech-audio.output.voice to kokoro / second ")]
    [InlineData("set settings.speech-audio.output.voice to Kokoro / second")]
    [InlineData("set settings.speech-audio.output.voice to unknown / second")]
    [InlineData("set settings.speech-audio.output.voice to kokoro/second")]
    [InlineData("set settings.speech-audio.output.voice to kokoro / second\nset settings.speech-audio.output.voice to windows-sapi / default")]
    [InlineData("set settings.speech-audio.output.voice to kokoro / sec\tond")]
    [InlineData("set settings.speech-audio.output.voice to kokoro / sec\0ond")]
    [InlineData(" SET settings.speech-audio.output.voice to kokoro / second")]
    [InlineData("I suggest set settings.speech-audio.output.voice to kokoro / second")]
    [InlineData("reset settings.speech-audio.output.voice")]
    public void InstalledVoiceParserRejectsUnqualifiedNoncanonicalAndMixedAnswers(string text) =>
        FluentActions.Invoking(() => RegisteredSettingSuggestions.Parse(text)).Should().Throw<Exception>();

    [Theory]
    [InlineData("review installed voice suggestion", RegisteredSettingSuggestionOperation.Review)]
    [InlineData("Nova, confirm installed voice change", RegisteredSettingSuggestionOperation.Confirm)]
    [InlineData("Nova cancel installed voice review", RegisteredSettingSuggestionOperation.Cancel)]
    [InlineData("Nova\t REVIEW INSTALLED VOICE SUGGESTION", RegisteredSettingSuggestionOperation.Review)]
    [InlineData("Novax review installed voice suggestion", null)]
    [InlineData("review installed voice suggestion now", null)]
    [InlineData("yes", null)]
    [InlineData("Nova", null)]
    public void InstalledVoiceCommandsRequireExactDistinctCurrentNameAwareInput(string input, RegisteredSettingSuggestionOperation? expected) =>
        InstalledSpeechVoiceSuggestionCommand.Parse(input, "Nova").Should().Be(expected);

    [Fact]
    public void InstalledVoiceAndResponseTimeoutSuggestionsKeepDistinctReviewFamilies()
    {
        var voice = RegisteredSettingSuggestions.Parse("set settings.speech-audio.output.voice to windows-sapi / installed")
            .Should().BeOfType<RegisteredSettingProposal.InstalledVoice>().Subject;
        voice.Value.Should().Be(new SpeechSelection(SpeechProviderIds.Windows, "installed"));
        voice.Descriptor.Setting.Should().Be(RegisteredSetting.SpeechVoice);
        voice.Descriptor.RequiresNativeReview.Should().BeFalse();

        var timeout = RegisteredSettingSuggestions.Parse("set settings.appearance.response-window.response-timeout to 15")
            .Should().BeOfType<RegisteredSettingProposal.Appearance>().Subject;
        timeout.Option.Should().Be(AppearanceOption.ResponseTimeout);
        timeout.Descriptor.Setting.Should().Be(RegisteredSetting.ResponseTimeout);
        timeout.Descriptor.RequiresNativeReview.Should().BeFalse();

        InstalledSpeechVoiceSuggestionCommand.Parse("review response timeout suggestion", "Nova").Should().BeNull();
        RegisteredSettingSuggestionCommand.ParseResponseTimeout("review installed voice suggestion", "Nova").Should().BeNull();
    }
}
