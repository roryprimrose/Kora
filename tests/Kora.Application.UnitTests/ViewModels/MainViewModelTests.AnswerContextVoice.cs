using AwesomeAssertions;

using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("success")]
    [InlineData("unnamed")]
    [InlineData("not-shown")]
    [InlineData("stale-after-read")]
    [InlineData("speech-disabled")]
    [InlineData("speech-failed")]
    [InlineData("stale-readback")]
    [InlineData("stale-after-playback")]
    [InlineData("cancel-after-playback")]
    [InlineData("cancelled")]
    [InlineData("read-cancelled")]
    [InlineData("read-failed")]
    public async Task AnswerContextVoiceReadbackNamesOnlyTheConversationAndAuditsActualDisplay(string scenario)
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        var target = new SessionCommandStore(f).Session;
        if (scenario is not "unnamed")
        { target = target with { Metadata = new(target.Authority.SessionId, new(1), new("Exact conversation")) }; }
        var current = true;
        using var cancellation = new CancellationTokenSource();
        if (scenario is "speech-disabled") { main.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (scenario is "speech-failed") { f.TextToSpeech.SpeakException = new IOException("Synthetic speech failure"); }
        if (scenario is "stale-readback") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        if (scenario is "cancelled") { cancellation.Cancel(); }
        main.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(main.IsSpeaking) && !main.IsSpeaking)
            {
                if (scenario is "stale-after-playback") { current = false; }
                if (scenario is "cancel-after-playback") { cancellation.Cancel(); }
            }
        };
        var shown = 0;
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Desktop, HostOperation.Request);
        Task<bool> Show()
        {
            shown++;
            f.TextToSpeech.IsSpeaking.Should().BeFalse();
            f.TextToSpeech.SpokenText.Should().Be((target.Metadata?.Name.Value ?? "Unnamed conversation")
                + ": showing the context submitted for its latest answer. Source text will not be spoken.");
            HostActivity.RequireCurrent().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            if (scenario is "read-failed") { throw new IOException("Synthetic detail failure"); }
            if (scenario is "read-cancelled") { throw new OperationCanceledException(); }
            if (scenario is "stale-after-read") { current = false; }
            return Task.FromResult(scenario is not "not-shown");
        }
        var operation = () => main.ShowAnswerContextByVoiceAsync(target, () => current, Show, cancellation.Token);
        if (scenario is "cancelled" or "stale-after-playback" or "cancel-after-playback" or "read-cancelled")
        { await operation.Should().ThrowAsync<OperationCanceledException>(); }
        else if (scenario is "speech-disabled" or "stale-readback")
        { await operation.Should().ThrowAsync<InvalidOperationException>(); }
        else if (scenario is "speech-failed" or "read-failed") { await operation.Should().ThrowAsync<IOException>(); }
        else { (await operation()).Should().Be(scenario is "success" or "unnamed"); }
        shown.Should().Be(scenario is "success" or "unnamed" or "not-shown" or "stale-after-read"
            or "read-failed" or "read-cancelled" ? 1 : 0);
        var audits = f.Audit.Events.Where(item => item.ActionId is "session.answer-context.read").ToArray();
        audits.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested,
            scenario is "success" or "unnamed" ? SecurityAuditOutcome.Succeeded
                : scenario is "not-shown" or "stale-after-read" or "cancelled" or "stale-after-playback"
                    or "cancel-after-playback" or "read-cancelled" ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Failed);
        audits.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand
            && item.TargetId == target.Authority.SessionId.Value.ToString("D"));
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("typed")]
    [InlineData("invoked")]
    [InlineData("stale")]
    [InlineData("call")]
    [InlineData("privacy")]
    [InlineData("disposed")]
    [InlineData("pending-review")]
    [InlineData("private-owner")]
    public async Task AnswerContextVoiceRefusesOtherAuthorityAndRetiredAdmissionWithoutDisclosure(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        var target = new SessionCommandStore(f).Session;
        if (boundary is "call") { f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; }
        if (boundary is "privacy") { f.Session.IsUnlocked = false; }
        if (boundary is "disposed") { main.Dispose(); }
        if (boundary is "pending-review") { main.BindRetainedAnswerReadDecisionGate(static () => false); }
        if (boundary is "private-owner") { main.BindCallOwnershipGate(static () => false); }
        var request = new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()),
            boundary is "typed" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice,
            boundary is "invoked" ? new(Guid.NewGuid()) : null);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Desktop, HostOperation.Request);
        var operation = () => main.ShowAnswerContextByVoiceAsync(target, () => boundary is not "stale",
            () => throw new InvalidOperationException("No display may be attempted."), TestContext.Current.CancellationToken);
        await operation.Should().ThrowAsync<InvalidOperationException>();
        f.Audit.Events.Should().NotContain(item => item.ActionId == "session.answer-context.read");
        f.TextToSpeech.SpokenText.Should().BeNullOrEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnswerContextSurfaceDispatchPreservesVoiceOriginAndRefusesCompetingReview(bool pending)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        await main.SetAssistantNameAsync("Nova");
        if (pending) { main.BindRetainedAnswerReadDecisionGate(static () => false); }
        var opened = 0;
        main.WorkspaceSurfaceRequested += navigation =>
        {
            opened++;
            navigation.Target.Should().Be(WorkspaceSurfaceTarget.AnswerContext);
            navigation.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            navigation.IsAdmitted().Should().BeTrue();
            return Task.CompletedTask;
        };
        await f.RaiseActivatedTranscriptAsync("Nova, show answer context", 1);
        opened.Should().Be(pending ? 0 : 1);
        if (pending) { main.ResponseBody.Should().Contain("Finish or close"); }
        f.HostStore.Records.Should().BeEmpty();
    }
}
