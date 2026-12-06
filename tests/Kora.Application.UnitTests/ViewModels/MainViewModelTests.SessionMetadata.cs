using AwesomeAssertions;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Application.Tools;
using Kora.Core.Communication;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("")]
    [InlineData("Kora, ")]
    public async Task SessionMetadata_original_typed_and_current_activation_route_exact_ids_and_question(string activation)
    {
        var fixture = new Fixture();
        const string subject = "10000000-0000-0000-0000-000000000001";
        const string caller = "10000000-0000-0000-0000-000000000002";
        var routed = 0;
        fixture.ViewModel.SessionMetadataRequested += (command, origin, authority) =>
        {
            routed++;
            command.Subject.Should().Be(subject);
            command.Caller.Should().Be(caller);
            command.Question.Should().Be("What work remains?");
            origin.Should().Be(RequestOrigin.LocalUi);
            authority.IsCurrent().Should().BeTrue();
            authority.VoiceReply.Should().BeNull();
            return Task.CompletedTask;
        };
        await fixture.RunAsync(activation + $"review session metadata {subject} for {caller}: What work remains?");
        routed.Should().Be(1);
    }

    [Theory]
    [InlineData("review session metadata invalid")]
    [InlineData("review session metadata 10000000-0000-0000-0000-000000000001 for 10000000-0000-0000-0000-000000000002: Original")]
    public async Task SessionMetadata_invalid_or_unavailable_native_owner_reports_failure_without_generic_model_fallback(string text)
    {
        var fixture = new Fixture();
        await fixture.RunAsync(text);
        fixture.ViewModel.ResponseTitle.Should().NotBeNullOrWhiteSpace();
        fixture.ViewModel.ResponseBody.Should().NotContain("Succeeded");
    }

    private const string MetadataVoiceCommand =
        "review session metadata 10000000-0000-0000-0000-000000000001 for 10000000-0000-0000-0000-000000000002: PRIVATE_QUESTION";

    [Theory]
    [InlineData("confirm session metadata disclosure", true)]
    [InlineData("cancel session metadata disclosure", false)]
    [InlineData("yes", null)]
    [InlineData("confirm", null)]
    [InlineData("Kora, confirm session metadata disclosure", null)]
    [InlineData("skill confirm invocation", null)]
    [InlineData("session retention policy confirm", null)]
    public async Task SessionMetadataVoiceHandsOverOnlyOneReplyAndPreservesVoiceOrigin(string reply, bool? expected)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        bool? decision = null;
        SessionMetadataReview.Authority? original = null;
        model.SessionMetadataRequested += async (_, origin, authority) =>
        {
            original = authority;
            origin.Should().Be(RequestOrigin.ActivatedVoice);
            HostActivity.RequireCurrent().Request.Origin.Should().Be(origin);
            authority.IsCurrent().Should().BeTrue();
            f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
            decision = await authority.VoiceReply!("Content-free disclosure readback.", static () => true, TestContext.Current.CancellationToken);
            authority.IsCurrent().Should().Be(expected is not null);
            var again = () => authority.VoiceReply!("Content-free disclosure readback.", static () => true, TestContext.Current.CancellationToken);
            await again.Should().ThrowAsync<InvalidOperationException>();
        };
        await f.RaiseActivatedTranscriptAsync("Kora, " + MetadataVoiceCommand, 1);
        decision.Should().Be(expected);
        f.Voice.StartedPhrases.Should().Equal(SessionMetadataCommand.ConfirmPhrase, SessionMetadataCommand.CancelPhrase);
        f.Voice.StartCalls.Should().Be(2);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        f.Voice.AdvanceGeneration();
        original!.IsCurrent().Should().BeFalse("another capture must not renew the one-reply disclosure");
        f.TextToSpeech.SpokenText.Should().NotContain("PRIVATE_QUESTION");
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("call")]
    [InlineData("owner")]
    [InlineData("privacy")]
    [InlineData("capture")]
    [InlineData("closed")]
    [InlineData("off")]
    [InlineData("speech")]
    public async Task SessionMetadataReplyRefusesLostAuthorityBeforeOrDuringReadback(string boundary)
    {
        var f = await AutomaticConfirmationHost(enabled: boundary is not "off");
        await using var model = f.ViewModel;
        var routed = false;
        bool? answer = null;
        model.SessionMetadataRequested += async (_, _, authority) =>
        {
            routed = true;
            f.TextToSpeech.BeforeSpeak = () =>
            {
                if (boundary is "owner") { model.BindVoiceOwnershipGate(static () => false); }
                if (boundary is "privacy") { model.CloseForObservedPrivacyEvent("fixture", true); }
                if (boundary is "capture") { f.Voice.AdvanceGeneration(); }
            };
            if (boundary is "speech") { f.TextToSpeech.SpeakException = new InvalidOperationException("Synthetic speech refusal"); }
            try
            {
                answer = await authority.VoiceReply!("Content-free disclosure readback.",
                    () => boundary is not "closed", TestContext.Current.CancellationToken);
            }
            catch (InvalidOperationException) { }
            catch (OperationCanceledException) when (boundary is "privacy") { }
            authority.IsCurrent().Should().BeFalse();
        };
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        await f.RaiseActivatedTranscriptAsync("Kora, " + MetadataVoiceCommand, 1);
        routed.Should().Be(boundary is not "call");
        answer.Should().BeNull();
        f.Voice.StartCalls.Should().Be(1);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        f.HostStore.Records.Should().BeEmpty();
    }

}
