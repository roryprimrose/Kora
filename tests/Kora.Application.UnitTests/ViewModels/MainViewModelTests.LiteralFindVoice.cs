using System.Reflection;
using AwesomeAssertions;
using Kora.Application.Presentation;
using Kora.Application.Configuration;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Context;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("find text private-literal", LiteralFindVoiceCommand.Operation.First)]
    [InlineData("find next match", LiteralFindVoiceCommand.Operation.Next)]
    [InlineData("find previous match", LiteralFindVoiceCommand.Operation.Previous)]
    [InlineData("clear find", LiteralFindVoiceCommand.Operation.Clear)]
    public async Task LiteralFindAppliesOnceAfterContentFreeReadbackWithoutChatRetention(
        string input, LiteralFindVoiceCommand.Operation action)
    {
        var f = await ReplyHostAsync();
        var recorder = new RecordingReplies(admit: true);
        f.ViewModel.BindChatReplyRecorder(recorder);
        var calls = 0;
        f.ViewModel.BindLiteralFindVoice(this, new LiteralFindVoiceTarget(() => true, (command, admitted) =>
        {
            admitted().Should().BeTrue();
            command.Action.Should().Be(action);
            command.Literal.Should().Be(action == LiteralFindVoiceCommand.Operation.First ? "private-literal" : null);
            f.TextToSpeech.IsSpeaking.Should().BeFalse();
            f.TextToSpeech.SpokenText.Should().NotBeNullOrEmpty().And.NotContain("private-literal");
            calls++;
            return Task.FromResult(true);
        }));
        await f.RaiseActivatedTranscriptAsync("Kora, " + input, 1);
        calls.Should().Be(1);
        f.ViewModel.Transcript.Should().Contain("completed").And.NotContain("private-literal");
        recorder.Admitted.Should().BeEmpty();
        recorder.Retained.Should().BeEmpty();
        var audits = f.Audit.Events.Where(item => string.Equals(item.ActionId, "literal-find", StringComparison.Ordinal)).ToArray();
        audits.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        audits.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand
            && string.Equals(item.TargetId, "focused-surface", StringComparison.Ordinal) && item.ReasonCode == null);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("none")]
    [InlineData("ambiguous")]
    [InlineData("stale")]
    [InlineData("invalid")]
    [InlineData("unprefixed")]
    [InlineData("output")]
    [InlineData("call")]
    [InlineData("ownership")]
    [InlineData("typed")]
    [InlineData("retired")]
    [InlineData("new-target")]
    [InlineData("apply-false")]
    [InlineData("apply-error")]
    [InlineData("audit-retired")]
    public async Task LiteralFindRefusesInvalidOrChangedAdmissionWithoutOtherDispatch(string boundary)
    {
        var f = await ReplyHostAsync();
        var current = boundary is not "stale";
        var calls = 0;
        var recorder = new RecordingReplies(admit: true);
        f.ViewModel.BindChatReplyRecorder(recorder);
        var target = new LiteralFindVoiceTarget(() => current, (_, admitted) =>
        {
            admitted().Should().BeTrue();
            calls++;
            if (boundary is "apply-error") { throw new IOException("private-literal"); }
            return Task.FromResult(boundary is not "apply-false");
        });
        if (boundary is not "none") { f.ViewModel.BindLiteralFindVoice(this, target); }
        if (boundary is "ambiguous") { f.ViewModel.BindLiteralFindVoice(new object(), target); }
        if (boundary is "output") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        if (boundary is "ownership") { f.ViewModel.BindVoiceOwnershipGate(static () => false); }
        f.Audit.BeforeWrite = item =>
        {
            if (boundary is "audit-retired" && item.Outcome == SecurityAuditOutcome.Requested
                && string.Equals(item.ActionId, "literal-find", StringComparison.Ordinal)) { current = false; }
        };
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "retired") { f.ViewModel.UnbindLiteralFindVoice(this); }
            if (boundary is "new-target") { f.ViewModel.BindLiteralFindVoice(new object(), target); }
        };
        var input = boundary is "invalid" ? "find text" : "find text private-literal";
        if (boundary is "typed") { await f.RunAsync(input); }
        else { await f.RaiseActivatedTranscriptAsync(boundary is "unprefixed" ? input : "Kora, " + input, 1); }
        calls.Should().Be(boundary is "apply-false" or "apply-error" ? 1 : 0);
        f.ViewModel.Transcript.Should().Contain("refused").And.NotContain("private-literal");
        f.TextToSpeech.SpokenText.Should().NotContain("private-literal");
        recorder.Admitted.Should().BeEmpty();
        recorder.Retained.Should().BeEmpty();
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "literal-find", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
        f.Session.LockCalls.Should().Be(0);
        if (boundary is "audit-retired" or "apply-error")
        {
            f.Audit.Events.Where(item => string.Equals(item.ActionId, "literal-find", StringComparison.Ordinal))
                .Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested,
                    boundary is "audit-retired" ? SecurityAuditOutcome.Denied : SecurityAuditOutcome.Failed);
        }
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public void LiteralFindDoesNotShadowAnyFixedPhraseOrDynamicPrefix()
    {
        var others = typeof(LiteralFindVoiceCommand).Assembly.GetTypes().Concat(typeof(MainViewModel).Assembly.GetTypes())
            .Where(type => type != typeof(LiteralFindVoiceCommand))
            .Select(type => type.GetProperty("FixedPhrases", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(property => property is not null && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .SelectMany(property => (IEnumerable<string>)property!.GetValue(null)!).ToArray();
        foreach (var phrase in others)
        {
            LiteralFindVoiceCommand.Parse(phrase, "Kora").Should().BeNull(phrase);
            foreach (var find in LiteralFindVoiceCommand.FixedPhrases)
            {
                phrase.StartsWith(find, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
                find.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
            }
        }
        foreach (var prefix in new[] { "use", "make", "switch this chat to", "pin", "unpin", "allow", "never allow", "deny", "choose another folder" })
        {
            foreach (var find in LiteralFindVoiceCommand.FixedPhrases)
            {
                LiteralFindVoiceCommand.Parse(prefix + " " + find, "Kora").Should().BeNull();
                find.StartsWith(prefix, StringComparison.OrdinalIgnoreCase).Should().BeFalse();
            }
            LiteralFindVoiceCommand.Parse("find text " + prefix, "Kora")!.Literal.Should().Be(prefix);
        }
        foreach (var find in LiteralFindVoiceCommand.FixedPhrases.Concat(["find text use allow make deny"]))
        {
            ModelChangeCommand.Parse(find, "Kora").Should().BeNull();
            ModelSelectionCommand.Parse(find, "Kora").Should().BeNull();
            ModelPinCommand.Parse(find, "Kora").Should().BeNull();
            FileAccessSpokenReply.Parse(find, "Kora").Should().BeNull();
        }
    }
}
