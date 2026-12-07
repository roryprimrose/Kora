using AwesomeAssertions;
using Kora.Application.KnowledgeSources;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SourceManagementDispatchPreservesOriginAndSpeaksOnlyTheReview(bool voice)
    {
        var f = await ReplyHostAsync();
        var operations = new List<string>();
        KnowledgeSourceManageCommand.Authority? retained = null;
        f.ViewModel.KnowledgeSourceManageRequested += async (command, authority) =>
        {
            authority.IsCurrent().Should().BeTrue();
            authority.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            HostActivity.RequireCurrent().Request.Origin.Should().Be(authority.Origin);
            operations.Add(command.Operation);
            retained = authority;
            if (command.Operation is "remove")
            { await authority.Readback("Remove Team notes? Saved copy 100 bytes. Originals unchanged. No undo.", () => true, TestContext.Current.CancellationToken); }
        };
        foreach (var phrase in new[] { "source turn off \"Team\"", "source remove \"Team notes\"", "source manage confirm", "source manage cancel" })
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1); }
            else { await f.RunAsync(phrase); }
        }
        operations.Should().Equal("disable", "remove", "confirm", "cancel");
        if (voice) { f.TextToSpeech.SpokenText.Should().Contain("Saved copy 100 bytes").And.NotContain(@"C:\"); }
        else { f.TextToSpeech.SpokenText.Should().BeNull(); }
        f.ViewModel.RevokeSessionPresentation(new(Guid.NewGuid()));
        retained!.IsCurrent().Should().BeFalse();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("unactivated")]
    [InlineData("malformed")]
    [InlineData("owner")]
    [InlineData("output")]
    [InlineData("call")]
    public async Task SourceManagementRejectsInvalidOrForbiddenVoiceBeforeDispatch(string boundary)
    {
        var f = await ReplyHostAsync();
        var calls = 0;
        f.ViewModel.KnowledgeSourceManageRequested += (_, _) => { calls++; return Task.CompletedTask; };
        if (boundary is "owner") { f.ViewModel.BindVoiceOwnershipGate(() => false); }
        if (boundary is "output") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; }
        await f.RaiseActivatedTranscriptAsync((boundary is "unactivated" ? "" : "Kora, ")
            + (boundary is "malformed" ? "source remove Team" : "source remove \"Team\""), 1);
        calls.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task SourceManagementUnavailableRouteAndPendingQuestionCannotStartReview()
    {
        var f = await ReplyHostAsync();
        await f.RunAsync("source remove \"Team\"");
        f.ViewModel.ResponseBody.Should().Contain("Source management isn't open");
        await using var pending = new PendingDetailsQuestion(f);
        await pending.PresentAsync();
        var calls = 0;
        f.ViewModel.KnowledgeSourceManageRequested += (_, _) => { calls++; return Task.CompletedTask; };
        await f.RunAsync("source manage confirm");
        calls.Should().Be(0);
        f.ViewModel.IsResponseInteractionPending.Should().BeTrue();
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task SourceManagementUnavailableAssistantNameCannotSupplyActivationAuthority()
    {
        var f = new Fixture();
        f.NamePreferences.Name = "Supported Commands";
        await f.ViewModel.InitializeAsync();
        var calls = 0;
        f.ViewModel.KnowledgeSourceManageRequested += (_, _) => { calls++; return Task.CompletedTask; };
        await f.RunAsync("Kora, source turn off \"Team\"");
        calls.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("source manage confirm", true)]
    [InlineData("source manage cancel", false)]
    [InlineData("yes", null)]
    public async Task SourceManagementAutomaticReplyAcceptsOnlyTheExactSeparateChoice(string phrase, bool? expected)
    {
        var f = await AutomaticConfirmationHost();
        bool? reply = null;
        f.ViewModel.KnowledgeSourceManageRequested += async (_, authority) =>
        {
            reply = await authority.Readback("Turn off Team? Copy kept. Refresh turns it back on.",
                authority.IsCurrent, TestContext.Current.CancellationToken);
        };
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = phrase;
        await f.RaiseActivatedTranscriptAsync("Kora, source turn off \"Team\"", 1);
        reply.Should().Be(expected);
        f.Voice.StartedPhrases.Should().Equal("source manage confirm", "source manage cancel");
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SourceManagementDuringProtectedCallRequiresVoiceAndSpokenApproval(bool voice)
    {
        var f = new Fixture(enableQuestionReplies: true, enableInCallFeedback: true);
        f.CallPreferences.Settings = new(false, true, AllowSpokenApprovalsDuringCalls: true);
        f.FeedbackPreferences.Value = InCallFeedbackMode.Inherit;
        f.VoiceConsent.Consent = true;
        f.Voice.Microphones = [new("mic", "Synthetic headset")];
        f.Voice.DefaultMicrophoneId = "mic";
        f.ViewModel.BindVoiceOwnershipGate(static () => true);
        await f.ViewModel.InitializeAsync();
        f.ViewModel.BindInCallFeedbackNativeLifetime(static () => true);
        await f.RunAsync("get settings.calls.output.feedback-mode");
        f.TextToSpeech.ClearSpokenResponse();
        BindCallVoiceEnablement(f);
        f.CallState.SetState(CallState.Active);
        await f.ViewModel.CallClosureTask;
        f.ViewModel.CallObservation.AllowActivation.Should().BeTrue();
        f.ViewModel.IsSpeechResponseEnabled.Should().BeTrue(f.ViewModel.ResponseOutputStatus);
        var reviews = 0;
        f.ViewModel.KnowledgeSourceManageRequested += async (_, authority) =>
        {
            authority.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            authority.IsCurrent().Should().BeTrue();
            await authority.Readback("Turn off Team? The saved copy is kept. Refresh turns it back on.",
                authority.IsCurrent, TestContext.Current.CancellationToken);
            reviews++;
        };
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, source turn off \"Team\"", 1); }
        else { await f.RunAsync("source turn off \"Team\""); }
        reviews.Should().Be(voice ? 1 : 0, f.ViewModel.Transcript + "; " + f.ViewModel.ResponseBody);
        if (voice) { f.TextToSpeech.SpokenText.Should().Contain("saved copy is kept"); }
        else { f.TextToSpeech.SpokenText.Should().BeNull(); }
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("binding")]
    [InlineData("output")]
    [InlineData("call")]
    [InlineData("privacy")]
    public async Task SourceManagementSeparateConfirmationCannotReuseChangedReviewAuthority(string boundary)
    {
        var f = await ReplyHostAsync();
        KnowledgeSourceManageCommand.Authority? retained = null;
        f.ViewModel.KnowledgeSourceManageRequested += (_, authority) =>
        {
            retained = authority;
            return Task.CompletedTask;
        };
        await f.RaiseActivatedTranscriptAsync("Kora, source remove \"Team\"", 1);
        retained!.IsCurrent().Should().BeTrue();
        switch (boundary)
        {
            case "owner": f.ViewModel.BindVoiceOwnershipGate(static () => false); break;
            case "binding": f.ViewModel.BindVoiceOwnershipGate(static () => true); break;
            case "output":
                f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly;
                await f.ViewModel.ResponseOutputUpdate;
                break;
            case "call":
                f.CallState.SetState(CallState.Active);
                await f.Dispatcher.LastInvocation;
                break;
            case "privacy": f.ViewModel.RevokeSessionPresentation(new(Guid.NewGuid())); break;
        }
        retained.IsCurrent().Should().BeFalse();
        await f.ViewModel.DisposeAsync();
    }
}
