using System.Diagnostics;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Application.Catalogues;
using Kora.Application.Hosting;
using Kora.Application.Hosting.SessionRouting;
using Kora.Application.Presentation;
using Kora.Application.UnitTests.Catalogues;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Configuration;
using Kora.Core.Context;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;
using InterpretationFixture = Kora.Application.UnitTests.Catalogues.NaturalLanguageActionMapperTests.InterpretationFixture;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private static async Task<(Fixture View, InterpretationFixture Mapping)> InterpretationHostAsync(bool automatic = false)
    {
        var mapping = new InterpretationFixture();
        var f = new Fixture(enableQuestionReplies: true, enableConversationalReplies: automatic,
            naturalLanguageActions: mapping.Mapper);
        f.ConversationalPreferences.Value = automatic;
        f.ConversationalConfiguration?.Observe();
        f.VoiceConsent.Consent = true;
        f.Voice.Microphones = [new("mic", "Synthetic headset")];
        f.Voice.DefaultMicrophoneId = "mic";
        f.ViewModel.BindVoiceOwnershipGate(static () => true);
        f.ViewModel.BindSessionRoutingCaptureRelease(HandsFreeVoiceContinuation.CaptureRelease.Preserved);
        await f.ViewModel.InitializeAsync();
        f.ViewModel.PublishForegroundConversationTarget(mapping.Target);
        return (f, mapping);
    }

    [Fact]
    public async Task NaturalLanguageVoiceNeedsCompletedReadbackAndExactConfirmationBeforeExistingFindHandler()
    {
        var (f, mapping) = await InterpretationHostAsync();
        await using var model = f.ViewModel;
        var recorder = new RecordingReplies(admit: true);
        model.BindChatReplyRecorder(recorder);
        var calls = 0;
        ActivityLink[] links = [];
        model.BindLiteralFindVoice(this, new LiteralFindVoiceTarget(() => true, (command, admitted) =>
        {
            admitted().Should().BeTrue();
            command.Action.Should().Be(LiteralFindVoiceCommand.Operation.Next);
            f.TextToSpeech.IsSpeaking.Should().BeFalse();
            HostActivity.RequireCurrent().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            links = Activity.Current!.Parent is { } parent ? parent.Links.ToArray() : Activity.Current.Links.ToArray();
            calls++;
            return Task.FromResult(true);
        }));
        await f.RaiseActivatedTranscriptAsync("Kora, move to the next private occurrence", 1);
        calls.Should().Be(0);
        mapping.Contexts.Should().ContainSingle();
        f.TextToSpeech.SpokenText.Should().Contain("find next match").And.NotContain("private occurrence");
        model.ResponseTitle.Should().Be("Confirm the interpreted request.");
        await f.RaiseActivatedTranscriptAsync("Kora, confirm interpreted request", 1);
        calls.Should().Be(1, model.Transcript);
        f.Audit.Events.Should().Contain(item => string.Equals(item.ActionId, "literal-find", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded && item.Initiator == SecurityAuditInitiator.VoiceCommand);
        f.Audit.Events.Should().Contain(item => string.Equals(item.ActionId, "voice.interpretation.confirm", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded && item.Initiator == SecurityAuditInitiator.VoiceCommand);
        links.Should().Contain(item => item.Context == mapping.MappingActivity);
        recorder.Retained.Should().BeEmpty();
        await f.RaiseActivatedTranscriptAsync("Kora, confirm interpreted request", 1);
        calls.Should().Be(1, "an interpretation is single use");
    }

    [Theory]
    [InlineData("typed")]
    [InlineData("fixed")]
    [InlineData("no-foreground")]
    public async Task NaturalLanguageMappingDoesNotReplaceFixedTypedOrUntargetedInput(string input)
    {
        var (f, mapping) = await InterpretationHostAsync();
        await using var model = f.ViewModel;
        if (input is "no-foreground") { model.PublishForegroundConversationTarget(null); }
        if (input is "typed") { await f.RunAsync("please move to the next occurrence"); }
        else
        {
            await f.RaiseActivatedTranscriptAsync(input is "fixed" ? "Kora, find next match"
                : input is "unprefixed" ? "please move to the next occurrence" : "Kora, please move to the next occurrence", 1);
        }
        mapping.Contexts.Should().BeEmpty();
        mapping.Audits.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NaturalLanguageNoneOrUnavailablePreservesOrdinaryFallthroughAndTriesEveryUtterance(bool unavailable)
    {
        var (f, mapping) = await InterpretationHostAsync();
        await using var model = f.ViewModel;
        mapping.Outcome = unavailable ? ModelTurnOutcome.Unavailable : ModelTurnOutcome.Succeeded;
        mapping.Answer = "{\"match\":\"none\",\"action\":null,\"alias\":null,\"confidence\":1}";
        await f.RaiseActivatedTranscriptAsync("Kora, tell me something about clouds", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, now about rain", 1);
        mapping.Contexts.Select(item => item.UserRequest).Should().Equal("Kora, tell me something about clouds", "Kora, now about rain");
        f.TextToSpeech.SpokenText.Should().NotContain("Interpreted action");
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "voice.interpretation.confirm", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("malformed")]
    [InlineData("low-confidence")]
    [InlineData("ambiguous")]
    [InlineData("forbidden")]
    public async Task NaturalLanguageAmbiguityAsksWithoutSendingChatOrExecutingAction(string result)
    {
        var (f, mapping) = await InterpretationHostAsync();
        await using var model = f.ViewModel;
        mapping.Answer = result switch
        {
            "malformed" => "private output",
            "low-confidence" => "{\"match\":\"clear\",\"action\":\"presentation.find\",\"alias\":\"find next match\",\"confidence\":0.89}",
            "forbidden" => "{\"match\":\"clear\",\"action\":\"decisions.answer\",\"alias\":\"approve once\",\"confidence\":1}",
            _ => "{\"match\":\"ambiguous\",\"action\":null,\"alias\":null,\"confidence\":1}",
        };
        var recorder = new RecordingReplies(admit: true);
        model.BindChatReplyRecorder(recorder);
        await f.RaiseActivatedTranscriptAsync("Kora, private ambiguous input", 1);
        mapping.Contexts.Should().ContainSingle();
        model.ResponseTitle.Should().Be("Clarify the request.");
        model.ResponseBody.Should().NotContain("private");
        recorder.Retained.Should().BeEmpty();
        f.Session.LockCalls.Should().Be(0);
        f.TextToSpeech.SpokenText.Should().NotContain("private");
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("typed")]
    [InlineData("unprefixed")]
    [InlineData("near-match")]
    [InlineData("intervening")]
    [InlineData("fixed-intervening")]
    [InlineData("foreground")]
    [InlineData("resource")]
    [InlineData("find-target")]
    [InlineData("model")]
    [InlineData("expiry")]
    [InlineData("metadata")]
    [InlineData("owner")]
    public async Task NaturalLanguageConfirmationCannotReuseRetiredOrDifferentAuthority(string boundary)
    {
        var (f, mapping) = await InterpretationHostAsync();
        await using var model = f.ViewModel;
        var calls = 0;
        model.BindLiteralFindVoice(this, new LiteralFindVoiceTarget(() => true, (_, _) =>
        { calls++; return Task.FromResult(true); }));
        await f.RaiseActivatedTranscriptAsync("Kora, move along the occurrences", 1);
        calls.Should().Be(0);
        model.ResponseTitle.Should().Be("Confirm the interpreted request.");
        if (boundary is "foreground") { model.PublishForegroundConversationTarget(null); }
        if (boundary is "resource") { mapping.Target.Retire(); }
        if (boundary is "find-target") { model.UnbindLiteralFindVoice(this); }
        if (boundary is "model") { mapping.ModelCurrent = false; }
        if (boundary is "expiry") { mapping.Time.Now += TimeSpan.FromMinutes(1); }
        if (boundary is "metadata") { mapping.Store.Entry = mapping.Store.Entry with { Authority = mapping.Store.Entry.Authority with { Generation = new(2) } }; }
        if (boundary is "owner") { model.BindVoiceOwnershipGate(static () => false); }
        if (boundary is "intervening") { await f.RunAsync("version"); }
        if (boundary is "fixed-intervening") { await f.RaiseActivatedTranscriptAsync("Kora, find previous match", 1); calls = 0; }
        if (boundary is "typed") { await f.RunAsync("confirm interpreted request"); }
        else
        {
            await f.RaiseActivatedTranscriptAsync(boundary switch
            {
                "cancel" => "Kora, cancel interpreted request",
                "unprefixed" => "confirm interpreted request",
                "near-match" => "Kora, confirm the interpreted request",
                _ => "Kora, confirm interpreted request",
            }, 1);
        }
        calls.Should().Be(0, model.Transcript);
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "voice.interpretation.confirm", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData("output")]
    [InlineData("playback")]
    [InlineData("readback-retired")]
    [InlineData("find-none")]
    [InlineData("find-ambiguous")]
    [InlineData("mapping-retired")]
    [InlineData("model-error")]
    public async Task NaturalLanguageRequiredReadbackAndCurrentTargetCannotBeBypassed(string boundary)
    {
        var (f, mapping) = await InterpretationHostAsync();
        await using var model = f.ViewModel;
        var calls = 0;
        var target = new LiteralFindVoiceTarget(() => true, (_, _) => { calls++; return Task.FromResult(true); });
        if (boundary is not "find-none") { model.BindLiteralFindVoice(this, target); }
        if (boundary is "find-ambiguous") { model.BindLiteralFindVoice(new object(), target); }
        if (boundary is "output") { model.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "playback") { f.TextToSpeech.SpeakException = new IOException("private output"); }
        if (boundary is "readback-retired") { f.TextToSpeech.BeforeSpeak = () => model.PublishForegroundConversationTarget(null); }
        if (boundary is "mapping-retired") { mapping.BeforeReply = () => model.PublishForegroundConversationTarget(null); }
        if (boundary is "model-error") { mapping.Outcome = ModelTurnOutcome.Unknown; }
        await f.RaiseActivatedTranscriptAsync("Kora, private input", 1);
        model.ResponseTitle.Should().Be("Interpretation stopped.");
        model.ResponseBody.Should().NotContain("private");
        await f.RaiseActivatedTranscriptAsync("Kora, confirm interpreted request", 1);
        calls.Should().Be(0);
    }

    [Theory]
    [InlineData("confirm interpreted request", 1)]
    [InlineData("cancel interpreted request", 0)]
    [InlineData("confirm something else", 0)]
    public async Task NaturalLanguageAutomaticExactReplyUsesTheExistingOneReplyCapture(string reply, int expected)
    {
        var (f, mapping) = await InterpretationHostAsync(automatic: true);
        await using var model = f.ViewModel;
        var calls = 0;
        model.BindLiteralFindVoice(this, new LiteralFindVoiceTarget(() => true, (_, _) =>
        { calls++; return Task.FromResult(true); }));
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        await f.RaiseActivatedTranscriptAsync("Kora, move to another occurrence", 1);
        calls.Should().Be(expected, model.Transcript);
        mapping.Contexts.Should().ContainSingle();
        f.Voice.StartedPhrases.Should().Equal("confirm interpreted request", "cancel interpreted request");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task NaturalLanguageSettingsOnlyPreparesTheExistingSeparateReview()
    {
        var (f, mapping) = await InterpretationHostAsync();
        await using var model = f.ViewModel;
        var alias = VoiceActionCatalogue.MappingAliases.First(item => item.ActionId is "settings.propose_change");
        mapping.Answer = JsonSerializer.Serialize(new { match = "clear", action = alias.ActionId, alias = alias.Alias, confidence = 1 });
        var previous = model.DefaultResponseMode;
        await f.RaiseActivatedTranscriptAsync("Kora, adjust how you reply", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, confirm interpreted request", 1);
        model.DefaultResponseMode.Should().Be(previous);
        model.Transcript.Should().NotContain("No current interpreted request").And.NotContain("Interpretation stopped");
        f.Audit.Events.Should().Contain(item => string.Equals(item.ActionId, "voice.interpretation.confirm", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Fact]
    public async Task NaturalLanguageActivatedDictationWithoutNameStillGetsOneInterpretation()
    {
        var (f, mapping) = await InterpretationHostAsync();
        await using var model = f.ViewModel;
        model.BindLiteralFindVoice(this, new LiteralFindVoiceTarget(() => true, (_, _) => Task.FromResult(true)));
        await f.RaiseActivatedTranscriptAsync("move to the next occurrence", 1);
        mapping.Contexts.Should().ContainSingle().Which.UserRequest.Should().Be("move to the next occurrence");
        model.ResponseTitle.Should().Be("Confirm the interpreted request.");
    }

    [Theory]
    [InlineData("mapping-terminal")]
    [InlineData("reply-retired")]
    [InlineData("confirm-audit")]
    public async Task NaturalLanguageRetirementAtTerminalOrAuditBoundariesCannotDispatch(string boundary)
    {
        var (f, mapping) = await InterpretationHostAsync(automatic: boundary is "reply-retired");
        await using var model = f.ViewModel;
        var calls = 0;
        model.BindLiteralFindVoice(this, new LiteralFindVoiceTarget(() => true, (_, _) =>
        { calls++; return Task.FromResult(true); }));
        if (boundary is "mapping-terminal")
        {
            mapping.BeforeAudit = () =>
            {
                if (mapping.Contexts.Count != 0) { model.PublishForegroundConversationTarget(null); }
            };
        }
        if (boundary is "reply-retired")
        {
            f.TextToSpeech.BeforeSpeak = () =>
            {
                f.Voice.EarlyTranscript = "confirm interpreted request";
                f.Voice.BeforeStopFailure = () => model.PublishForegroundConversationTarget(null);
            };
        }
        await f.RaiseActivatedTranscriptAsync("Kora, move to another occurrence", 1);
        if (boundary is "confirm-audit")
        {
            f.Audit.BeforeWrite = item =>
            {
                if (string.Equals(item.ActionId, "voice.interpretation.confirm", StringComparison.Ordinal)
                    && item.Outcome == SecurityAuditOutcome.Requested) { mapping.Target.Retire(); }
            };
            await f.RaiseActivatedTranscriptAsync("Kora, confirm interpreted request", 1);
        }
        model.ResponseTitle.Should().Be("Interpretation stopped.");
        calls.Should().Be(0);
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "voice.interpretation.confirm", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
    }
}
