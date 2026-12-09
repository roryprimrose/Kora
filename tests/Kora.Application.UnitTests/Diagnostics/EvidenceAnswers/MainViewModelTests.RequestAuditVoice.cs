using AwesomeAssertions;

using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("read request audit", true)]
    [InlineData("next request audit page", false)]
    public async Task RequestAuditVoiceUsesDedicatedActivatedRouteAndSpeaksOnlyCount(string phrase, bool more)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        await main.SetAssistantNameAsync("Nova");
        var selection = BindEvidenceSelection(main);
        var calls = 0;
        main.EvidenceVoiceRequested += _ => throw new InvalidOperationException("Request audit must not open Evidence.");
        main.RequestAuditVoiceRequested += capture =>
        {
            calls++;
            var root = HostActivity.RequireCurrent();
            root.Request.Should().BeSameAs(capture.Request);
            root.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            root.Request.SessionId.Should().Be(selection.Target.Authority.SessionId);
            capture.TryBindPage(3, more, () => true).Should().BeTrue();
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Nova, " + phrase, 1);
        calls.Should().Be(1, main.Transcript);
        f.TextToSpeech.SpokenText.Should().Be(
            "Nova read committed request-audit records for the latest request on this page: 3 records. "
            + "Details are shown on screen. "
            + (more ? "More pages available. " : "No more pages in this snapshot. ")
            + "Audit content will not be spoken.");
        f.TextToSpeech.SpokenText.Should().NotContain("Selected conversation");
        f.Audit.Events.Where(item => item.ActionId is "session.request-audit.read").Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        f.Audit.Events.Where(item => item.ActionId is "session.request-audit.read")
            .Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("typed")]
    [InlineData("unprefixed")]
    [InlineData("call")]
    [InlineData("speech")]
    [InlineData("privacy")]
    [InlineData("selection")]
    public async Task RequestAuditVoiceRejectsUnadmittedInputWithoutReading(string boundary)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        BindEvidenceSelection(main, () => boundary is not "selection");
        var calls = 0;
        main.RequestAuditVoiceRequested += _ => { calls++; return Task.FromResult(true); };
        if (boundary is "speech") { main.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "privacy") { main.CloseForObservedPrivacyEvent("fixture", true); }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; }
        if (boundary is "typed") { await f.RunAsync("Kora, read request audit"); }
        else { await f.RaiseActivatedTranscriptAsync((boundary is "unprefixed" ? "" : "Kora, ") + "read request audit", 1); }
        calls.Should().Be(0);
        f.TextToSpeech.SpokenText.Should().BeNullOrEmpty();
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "session.request-audit.read", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("refused")]
    [InlineData("stale")]
    [InlineData("cancelled")]
    [InlineData("failed")]
    [InlineData("audit-revoked")]
    public async Task RequestAuditVoiceNeverClaimsAnUnshownOrRetiredPage(string result)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var current = true;
        BindEvidenceSelection(main, () => current);
        f.Audit.BeforeWrite = audit =>
        {
            if (result is "audit-revoked" && audit.ActionId is "session.request-audit.read"
                && audit.Outcome == SecurityAuditOutcome.Requested)
            { current = false; }
        };
        if (result is not "missing")
        {
            main.RequestAuditVoiceRequested += capture =>
            {
                if (result is "cancelled") { throw new OperationCanceledException(); }
                if (result is "failed") { throw new IOException("private audit marker"); }
                capture.TryBindPage(1, false, () => result is not "stale");
                return Task.FromResult(result is not "refused");
            };
        }
        await f.RaiseActivatedTranscriptAsync("Kora, read request audit", 1);
        main.Transcript.Should().NotContain("Details are shown").And.NotContain("private audit marker");
        f.TextToSpeech.SpokenText.Should().BeNullOrEmpty();
        f.Audit.Events.Where(item => item.ActionId is "session.request-audit.read")
            .Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded);
    }
}
