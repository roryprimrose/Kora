using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task RemovedWorkViewVoiceCommandGivesSessionsGuidanceWithoutSearchSpeechOrFallback()
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        var spoken = f.TextToSpeech.SpokenText;
        await f.RaiseActivatedTranscriptAsync("Kora, search all work metadata", 1);
        main.Transcript.Should().Contain("separate work overview was removed")
            .And.Contain("expanded Sessions").And.Contain("No other request was dispatched");
        f.TextToSpeech.SpokenText.Should().Be(spoken);
        f.HostStore.Records.Should().BeEmpty();
        f.Audit.Events.Where(item => item.ActionId is "session.metadata.search").Should().BeEmpty();
    }

    [Theory]
    [InlineData("search session list", SessionMetadataSearchVoiceCommand.Operation.Search, "Sessions list", "sessions-list", 2)]
    [InlineData("next session list search", SessionMetadataSearchVoiceCommand.Operation.Next, "Session management list", "session-management-list", 0)]
    [InlineData("cancel session list search", SessionMetadataSearchVoiceCommand.Operation.Cancel, "Sessions list", "sessions-list", null)]
    [InlineData("clear session list search", SessionMetadataSearchVoiceCommand.Operation.Clear, "Session management list", "session-management-list", null)]
    public async Task SessionListVoiceUsesItsOwnReadbackAuditTargetAndCountWithoutAllWorkOrContent(
        string phrase, SessionMetadataSearchVoiceCommand.Operation action, string display, string target, int? count)
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        var calls = 0;
        main.BindSessionMetadataSearchVoice(this, new SessionMetadataSearchVoiceTarget(() => true, () => () => true,
            (command, origin, admitted) =>
            {
                command.Should().Be(action);
                origin.Should().Be(RequestOrigin.ActivatedVoice);
                admitted().Should().BeTrue();
                f.TextToSpeech.IsSpeaking.Should().BeFalse();
                f.TextToSpeech.SpokenText.Should().Contain("List-specific readback.").And.NotContain("All work");
                calls++;
                return Task.FromResult<SessionMetadataSearchVoiceTarget.Outcome?>(new(count));
            }, SessionMetadataSearchVoiceCommand.Surface.SessionList, target, display,
            _ => "List-specific readback.", _ => null));
        await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1);
        calls.Should().Be(1);
        main.Transcript.Should().StartWith(display + " command completed.").And.NotContain("groups.");
        if (count is { } rows) { main.Transcript.Should().Contain($"Sessions on this page: {rows}."); }
        f.Audit.Events.Where(item => item.ActionId is "session.metadata.search").Should()
            .OnlyContain(item => item.TargetId == target && item.Initiator == SecurityAuditInitiator.VoiceCommand);
        f.Audit.Events.Where(item => item.ActionId is "session.metadata.search").Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData("wrong-surface")]
    [InlineData("unavailable")]
    [InlineData("ambiguous")]
    [InlineData("retired")]
    [InlineData("output")]
    [InlineData("call")]
    [InlineData("terminal-audit")]
    [InlineData("terminal-source")]
    [InlineData("terminal-focus")]
    [InlineData("result-speech")]
    public async Task SessionListVoicePreservesRefusalAndUncertainCompletionBoundaries(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        var current = true;
        var source = 0;
        var calls = 0;
        var target = new SessionMetadataSearchVoiceTarget(() => current, () =>
        {
            var captured = source;
            return () => captured == source;
        }, (_, _, _) =>
        {
            calls++;
            return Task.FromResult<SessionMetadataSearchVoiceTarget.Outcome?>(new(3));
        }, SessionMetadataSearchVoiceCommand.Surface.SessionList, "sessions-list", "Sessions list",
            _ => "Search saved session names.", _ => boundary is "unavailable" ? "Use Cancel on screen." : null);
        main.BindSessionMetadataSearchVoice(this, target);
        if (boundary is "ambiguous") { main.BindSessionMetadataSearchVoice(new object(), target); }
        if (boundary is "output") { main.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        var speaks = 0;
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "retired") { current = false; }
            if (++speaks == 2 && boundary is "result-speech") { throw new IOException("PRIVATE_QUERY"); }
        };
        f.Audit.BeforeWrite = item =>
        {
            if (boundary is "terminal-audit" && item.ActionId is "session.metadata.search"
                && item.Outcome == SecurityAuditOutcome.Succeeded) { throw new IOException("PRIVATE_QUERY"); }
            if (item.ActionId is "session.metadata.search" && item.Outcome == SecurityAuditOutcome.Succeeded)
            {
                if (boundary is "terminal-source") { source++; }
                if (boundary is "terminal-focus") { current = false; }
            }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, " + (boundary is "wrong-surface" ? "search all work metadata" : "search session list"), 1);
        calls.Should().Be(boundary is "terminal-audit" or "terminal-source" or "terminal-focus" or "result-speech" ? 1 : 0);
        main.Transcript.Should().NotContain("PRIVATE_QUERY").And.NotContain("completed.");
        if (boundary is "terminal-source" or "terminal-focus")
        {
            main.Transcript.Should().Contain("ran, but its source changed").And.NotContain("Sessions on this page:");
            f.TextToSpeech.SpokenText.Should().NotContain("Sessions on this page:");
        }
        if (boundary is "unavailable") { main.Transcript.Should().Contain("Use Cancel on screen"); }
        if (boundary is "terminal-audit") { main.Transcript.Should().Contain("couldn't confirm its audit"); }
        if (boundary is "result-speech") { main.Transcript.Should().Contain("couldn't finish its spoken"); }
        f.Audit.BeforeWrite = null;
        f.TextToSpeech.BeforeSpeak = null;
        current = true;
        await f.RaiseActivatedTranscriptAsync("Kora, search session list", 2);
    }

    [Theory]
    [InlineData("clear session list search", null, false, true)]
    [InlineData("clear session list search", null, true, false)]
    [InlineData("cancel session list search", null, false, true)]
    [InlineData("cancel session list search", null, true, false)]
    [InlineData("search session list", null, false, false)]
    [InlineData("next session list search", null, false, false)]
    [InlineData("clear session list search", 3, false, false)]
    public async Task SessionListVoiceCountFreeResetAllowsReloadButOtherCompletionsRequireCurrentSources(
        string phrase, int? count, bool loseFocus, bool completes)
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        var focused = true;
        var source = 0;
        var calls = 0;
        main.BindSessionMetadataSearchVoice(this, new SessionMetadataSearchVoiceTarget(() => focused, () =>
        {
            var captured = source;
            return () => captured == source;
        }, (_, origin, admitted) =>
        {
            origin.Should().Be(RequestOrigin.ActivatedVoice);
            admitted().Should().BeTrue();
            calls++;
            return Task.FromResult<SessionMetadataSearchVoiceTarget.Outcome?>(new(count));
        }, SessionMetadataSearchVoiceCommand.Surface.SessionList, "sessions-list", "Sessions list",
            _ => "Use the visible list search."));
        f.Audit.BeforeWrite = item =>
        {
            if (item.ActionId is "session.metadata.search" && item.Outcome == SecurityAuditOutcome.Succeeded)
            {
                source++;
                focused = !loseFocus;
            }
        };

        await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1);

        calls.Should().Be(1);
        f.Audit.Events.Where(item => item.ActionId is "session.metadata.search").Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        if (!completes)
        {
            main.Transcript.Should().Be("The Sessions list command ran, but its source changed. Check Sessions list for the current state.");
        }
        else
        {
            main.Transcript.Should().Be("Sessions list command completed. Query text, names and result content remain on screen.");
        }
        f.TextToSpeech.SpokenText.Should().Be("Use the visible list search. Query text, names and result content will not be spoken.");
    }

    [Theory]
    [InlineData("search all work metadata", SessionMetadataSearchVoiceCommand.Operation.Search, 3)]
    [InlineData("next all work metadata search", SessionMetadataSearchVoiceCommand.Operation.Next, 0)]
    [InlineData("cancel all work metadata search", SessionMetadataSearchVoiceCommand.Operation.Cancel, null)]
    [InlineData("clear all work metadata search", SessionMetadataSearchVoiceCommand.Operation.Clear, null)]
    public async Task AllWorkMetadataVoiceUsesExactReadbackVoiceOriginAndNoChatRetention(
        string phrase, SessionMetadataSearchVoiceCommand.Operation action, int? count)
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        var recorder = new RecordingReplies(admit: true);
        main.BindChatReplyRecorder(recorder);
        var calls = 0;
        main.BindSessionMetadataSearchVoice(this, new SessionMetadataSearchVoiceTarget(() => true, () => () => true,
            (command, origin, admitted) =>
            {
                command.Should().Be(action);
                origin.Should().Be(RequestOrigin.ActivatedVoice);
                admitted().Should().BeTrue();
                f.TextToSpeech.IsSpeaking.Should().BeFalse();
                f.TextToSpeech.SpokenText.Should().Contain("All work").And.Contain("will not be spoken");
                calls++;
                return Task.FromResult<SessionMetadataSearchVoiceTarget.Outcome?>(new(count));
            }));
        await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1);
        calls.Should().Be(1);
        main.Transcript.Should().Contain("completed");
        if (count is { } groups)
        {
            main.Transcript.Should().Contain($"This page: {groups} groups.");
            f.TextToSpeech.SpokenText.Should().Contain($"This page: {groups} groups.");
        }
        recorder.Admitted.Should().BeEmpty();
        recorder.Retained.Should().BeEmpty();
        f.Audit.Events.Where(item => item.ActionId is "session.metadata.search")
            .Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        f.Audit.Events.Where(item => item.ActionId is "session.metadata.search").Should()
            .OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand
                && string.Equals(item.TargetId, "all-work", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("requested-audit")]
    [InlineData("terminal-audit")]
    [InlineData("terminal-source")]
    [InlineData("terminal-focus")]
    [InlineData("result-speech")]
    public async Task AllWorkMetadataVoiceReportsAuditAndResultRetirementWithoutRetryOrContent(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        var current = true;
        var source = true;
        var calls = 0;
        main.BindSessionMetadataSearchVoice(this, new SessionMetadataSearchVoiceTarget(() => current, () =>
        {
            var captured = source;
            return () => source == captured;
        }, (_, _, _) =>
        {
            calls++;
            return Task.FromResult<SessionMetadataSearchVoiceTarget.Outcome?>(new(42));
        }));
        f.Audit.BeforeWrite = item =>
        {
            if (item.ActionId is not "session.metadata.search") { return; }
            if (boundary is "requested-audit" && item.Outcome == SecurityAuditOutcome.Requested
                || boundary is "terminal-audit" && item.Outcome == SecurityAuditOutcome.Succeeded)
            { throw new IOException("PRIVATE_QUERY_OR_RESULT"); }
            if (item.Outcome != SecurityAuditOutcome.Succeeded) { return; }
            if (boundary is "terminal-source") { source = false; }
            if (boundary is "terminal-focus") { current = false; }
        };
        var speaks = 0;
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (++speaks == 2 && boundary is "result-speech") { throw new IOException("PRIVATE_QUERY_OR_RESULT"); }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, search all work metadata", 1);
        calls.Should().Be(boundary is "requested-audit" ? 0 : 1);
        main.Transcript.Should().NotContain("PRIVATE_QUERY_OR_RESULT").And.NotContain("42");
        f.TextToSpeech.SpokenText.Should().NotContain("PRIVATE_QUERY_OR_RESULT");
        if (boundary is "terminal-audit") { main.Transcript.Should().Contain("couldn't confirm its audit"); }
        if (boundary is "result-speech") { main.Transcript.Should().Contain("couldn't finish its spoken"); }
        if (boundary is "terminal-source" or "terminal-focus")
        { main.Transcript.Should().Contain("ran, but its source changed"); }
        f.Audit.BeforeWrite = null;
        f.TextToSpeech.BeforeSpeak = null;
        current = true;
        await f.RaiseActivatedTranscriptAsync("Kora, search all work metadata", 2);
        calls.Should().Be(boundary is "requested-audit" ? 0 : boundary is "terminal-audit" ? 1 : 2);
        if (boundary is "requested-audit" or "terminal-audit") { main.Transcript.Should().NotContain("completed"); }
        else { main.Transcript.Should().Contain("completed"); }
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
    [InlineData("source-retired")]
    [InlineData("focus-retired")]
    [InlineData("apply-null")]
    [InlineData("apply-error")]
    [InlineData("audit-retired")]
    public async Task AllWorkMetadataVoiceRefusesInvalidOrChangedSourcesWithoutFallback(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        var current = true;
        var source = boundary is not "stale";
        var calls = 0;
        var target = new SessionMetadataSearchVoiceTarget(() => current, () => () => source, (_, _, admitted) =>
        {
            admitted().Should().BeTrue();
            calls++;
            if (boundary is "apply-error") { throw new IOException("PRIVATE_QUERY_OR_RESULT"); }
            return Task.FromResult<SessionMetadataSearchVoiceTarget.Outcome?>(boundary is "apply-null" ? null : new(2));
        });
        if (boundary is not "none") { main.BindSessionMetadataSearchVoice(this, target); }
        if (boundary is "ambiguous") { main.BindSessionMetadataSearchVoice(new object(), target); }
        if (boundary is "output") { main.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        if (boundary is "ownership") { main.BindVoiceOwnershipGate(static () => false); }
        f.Audit.BeforeWrite = item =>
        {
            if (boundary is "audit-retired" && item.Outcome == SecurityAuditOutcome.Requested
                && item.ActionId is "session.metadata.search") { source = false; }
        };
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "retired") { main.UnbindSessionMetadataSearchVoice(this); }
            if (boundary is "new-target") { main.BindSessionMetadataSearchVoice(new object(), target); }
            if (boundary is "source-retired") { source = false; }
            if (boundary is "focus-retired") { current = false; }
        };
        var phrase = "search all work metadata" + (boundary is "invalid" ? " PRIVATE_QUERY_OR_RESULT" : string.Empty);
        if (boundary is "typed") { await f.RunAsync(phrase); }
        else { await f.RaiseActivatedTranscriptAsync(boundary is "unprefixed" ? phrase : "Kora, " + phrase, 1); }
        calls.Should().Be(boundary is "apply-null" or "apply-error" ? 1 : 0);
        main.Transcript.Should().Contain("couldn't").And.NotContain("PRIVATE_QUERY_OR_RESULT");
        f.TextToSpeech.SpokenText.Should().NotContain("PRIVATE_QUERY_OR_RESULT");
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "session.metadata.search", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
        f.Session.LockCalls.Should().Be(0);
        if (boundary is "audit-retired" or "apply-error" or "apply-null")
        {
            f.Audit.Events.Where(item => item.ActionId is "session.metadata.search").Select(item => item.Outcome)
                .Should().Equal(SecurityAuditOutcome.Requested,
                    boundary is "apply-error" ? SecurityAuditOutcome.Failed : SecurityAuditOutcome.Denied);
        }
    }
}
