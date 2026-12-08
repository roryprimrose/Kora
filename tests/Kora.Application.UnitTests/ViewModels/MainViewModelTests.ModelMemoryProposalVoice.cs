using AwesomeAssertions;
using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Communication;
using Kora.Core.Voice;
using SuggestionOperation = Kora.Core.Commands.ModelMemoryProposalVoiceCommand.OperationKind;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("save")]
    [InlineData("reject")]
    [InlineData("reject-accepted")]
    [InlineData("cancel")]
    [InlineData("early-save")]
    [InlineData("double-accept")]
    [InlineData("replace")]
    [InlineData("fail-manual")]
    public async Task MemorySuggestionRequiresSeparateExactStepsAndNeverGrantsUse(string decision)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var selection = BindEvidenceSelection(main);
        var operations = new List<SuggestionOperation>();
        var requests = new List<HostRequest>();
        var retired = false;
        main.ModelMemoryProposalVoiceRequested += capture =>
        {
            retired = false;
            capture.Conversation.Should().BeSameAs(selection);
            capture.HasAuthority.Should().BeTrue();
            capture.TryBind(() => !retired, operation =>
            {
                requests.Add(HostActivity.RequireCurrent().Request);
                operations.Add(operation);
                return Task.FromResult(decision is not "fail-manual");
            }, () => retired = true, "Selected conversation. Latest answer. ResponsePreference. Session only. "
                + "Value and source on screen, never spoken. Accept saves nothing. Save grants no use.").Should().BeTrue();
            capture.TryBind(() => true, _ => throw new InvalidOperationException(),
                () => { }, string.Empty).Should().BeFalse();
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, review memory suggestion", 1);
        main.Transcript.Should().Contain("Readback complete");
        operations.Should().BeEmpty();
        if (decision is "save" or "reject-accepted" or "double-accept")
        {
            await f.RaiseActivatedTranscriptAsync("Kora, accept memory suggestion", 1);
            main.Transcript.Should().Contain("save memory suggestion");
            operations.Should().Equal(SuggestionOperation.Accept);
        }
        await f.RaiseActivatedTranscriptAsync("Kora, " + (decision switch
        {
            "save" or "early-save" => "save",
            "reject" or "reject-accepted" => "reject",
            "double-accept" => "accept",
            "fail-manual" => "reject",
            "replace" => "review",
            _ => "cancel",
        }) + " memory suggestion", 1);
        operations.Should().Equal(decision switch
        {
            "save" => [SuggestionOperation.Accept, SuggestionOperation.Save],
            "reject" => [SuggestionOperation.Reject],
            "reject-accepted" => [SuggestionOperation.Accept, SuggestionOperation.Reject],
            "double-accept" => [SuggestionOperation.Accept],
            "fail-manual" => [SuggestionOperation.Reject],
            _ => [],
        });
        retired.Should().Be(decision is not "replace");
        requests.Should().OnlyContain(request => request.Origin == RequestOrigin.ActivatedVoice
            && request.SessionId == selection.Target.Authority.SessionId);
        requests.Select(request => request.RequestId).Should().OnlyHaveUniqueItems();
        f.HostStore.Records.Should().BeEmpty();
        f.TextToSpeech.SpokenText.Should().NotContain("PRIVATE_VALUE");
    }

    [Theory]
    [InlineData("save", 2)]
    [InlineData("cancel-first", 0)]
    [InlineData("cancel-second", 1)]
    [InlineData("unknown-first", 0)]
    [InlineData("unknown-second", 1)]
    [InlineData("fail-accept", 1)]
    [InlineData("fail-save", 2)]
    [InlineData("revoke-first", 0)]
    [InlineData("revoke-second", 1)]
    [InlineData("selection-first", 0)]
    [InlineData("speech-first", 0)]
    public async Task AutomaticMemorySuggestionReplyCannotCombineAcceptanceAndSave(string decision, int expected)
    {
        var f = await AutomaticConfirmationHost();
        await using var main = f.ViewModel;
        var selected = true;
        BindEvidenceSelection(main, () => selected);
        var current = true;
        var operations = new List<SuggestionOperation>();
        main.ModelMemoryProposalVoiceRequested += capture =>
        {
            capture.TryBind(() => current, operation =>
            {
                operations.Add(operation);
                return Task.FromResult(!(decision is "fail-accept" && operation == SuggestionOperation.Accept
                    || decision is "fail-save" && operation == SuggestionOperation.Save));
            }, () => current = false, "Selected conversation. Latest answer. ResponsePreference. Session scope. "
                + "Value and source on screen, never spoken. Accept alone saves nothing. Save grants no use.");
            return Task.FromResult(true);
        };
        var spoken = 0;
        f.TextToSpeech.BeforeSpeak = () =>
        {
            spoken++;
            f.Voice.EarlyTranscript = decision switch
            {
                "cancel-first" => "cancel memory suggestion",
                "cancel-second" when spoken == 2 => "cancel memory suggestion",
                "unknown-first" => "yes",
                "unknown-second" when spoken == 2 => "yes",
                _ => spoken == 1 ? "accept memory suggestion" : "save memory suggestion",
            };
            if (decision is "revoke-first" || decision is "revoke-second" && spoken == 2)
            { f.Voice.BeforeStopFailure = () => current = false; }
            if (decision is "selection-first") { f.Voice.BeforeStopFailure = () => selected = false; }
            if (decision is "speech-first") { f.Voice.BeforeStopFailure = () => main.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, review memory suggestion", 1);
        operations.Count.Should().Be(expected, main.Transcript);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        f.HostStore.Records.Should().BeEmpty();
        if (decision is "save") { main.Transcript.Should().Contain("Session memory was saved"); }
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("current")]
    [InlineData("input")]
    [InlineData("binding")]
    [InlineData("owner")]
    [InlineData("speech")]
    [InlineData("name")]
    [InlineData("privacy")]
    [InlineData("typed")]
    [InlineData("unactivated")]
    [InlineData("invalid")]
    public async Task MemorySuggestionRevalidatesOriginalVoiceAndSelectedAnswerBeforeEveryStep(string change)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var selected = true;
        BindEvidenceSelection(main, () => selected);
        var current = true;
        var operations = 0;
        MainViewModel.ModelMemoryProposalVoiceCapture? saved = null;
        main.ModelMemoryProposalVoiceRequested += capture =>
        {
            saved = capture;
            capture.TryBind(() => current, _ =>
            {
                operations++;
                return Task.FromResult(true);
            }, () => current = false, "Current Session suggestion.");
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, review memory suggestion", 1);
        main.Transcript.Should().Contain("Readback complete");
        switch (change)
        {
            case "selection": selected = false; break;
            case "current": current = false; break;
            case "input": await f.RunAsync("help"); break;
            case "binding": main.BindEvidenceVoiceSelection(null); break;
            case "owner": main.BindVoiceOwnershipGate(() => false); break;
            case "speech": main.DefaultResponseMode = ResponseOutputMode.VisualOnly; break;
            case "name": await main.SetAssistantNameAsync("Nova"); break;
            case "privacy": main.CloseForObservedPrivacyEvent("fixture", true); break;
        }
        if (change is "input")
        {
            saved!.HasAuthority.Should().BeTrue();
            saved.IsAdmitted.Should().BeFalse();
            saved.IsCurrent.Should().BeFalse();
        }
        if (change is "selection")
        {
            saved!.HasAuthority.Should().BeFalse();
            saved.IsAdmitted.Should().BeFalse();
            saved.IsCurrent.Should().BeFalse();
        }
        if (change is "typed") { await f.RunAsync("Kora, accept memory suggestion"); }
        else
        {
            await f.RaiseActivatedTranscriptAsync((change is "unactivated" ? "" : "Kora, ")
                + (change is "invalid" ? "accept memory suggestion now" : "accept memory suggestion"), 1);
        }
        operations.Should().Be(0);
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("selection")]
    [InlineData("unbound")]
    [InlineData("stale")]
    [InlineData("fault")]
    [InlineData("playback")]
    [InlineData("speech")]
    public async Task UnavailableMemorySuggestionNeverLeavesDecisionAuthority(string fault)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var selection = BindEvidenceSelection(main);
        if (fault is "selection") { main.BindEvidenceVoiceSelection(() => null); }
        var calls = 0;
        if (fault is not "missing")
        {
            main.ModelMemoryProposalVoiceRequested += capture =>
            {
                if (fault is "fault") { throw new IOException("PRIVATE_VALUE"); }
                if (fault is not "unbound")
                {
                    capture.TryBind(() => fault is not "stale", _ =>
                    {
                        calls++;
                        return Task.FromResult(true);
                    }, () => { }, "Current suggestion.");
                }
                return Task.FromResult(true);
            };
        }
        if (fault is "playback") { f.TextToSpeech.SpeakException = new IOException("PRIVATE_VALUE"); }
        if (fault is "speech") { main.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        await f.RaiseActivatedTranscriptAsync("Kora, review memory suggestion", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, accept memory suggestion", 1);
        calls.Should().Be(0);
        main.Transcript.Should().NotContain("PRIVATE_VALUE");
    }

    [Fact]
    public async Task MemorySuggestionPreparationJoinsWithoutReentrantOrLateAuthority()
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        BindEvidenceSelection(main);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        main.ModelMemoryProposalVoiceRequested += async capture =>
        {
            calls++;
            entered.TrySetResult();
            await release.Task;
            capture.TryBind(() => true, _ => throw new InvalidOperationException(), () => { },
                "Current suggestion.").Should().BeFalse();
            return false;
        };
        var pending = f.RaiseActivatedTranscriptAsync("Kora, review memory suggestion", 1);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await f.RunAsync("Kora, review memory suggestion");
        release.TrySetResult();
        await pending;
        calls.Should().Be(1);
    }

    [Fact]
    public async Task AcceptedMemorySuggestionCanUseOneLaterAutomaticSaveReplyWithoutReaccepting()
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        BindEvidenceSelection(main);
        var operations = new List<SuggestionOperation>();
        main.ModelMemoryProposalVoiceRequested += capture =>
        {
            capture.TryBind(() => true, operation =>
            {
                operations.Add(operation);
                return Task.FromResult(true);
            }, () => { }, "Exact Session suggestion.");
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, review memory suggestion", 1);
        f.ConversationalPreferences.Value = true;
        f.ConversationalConfiguration!.Observe();
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = "save memory suggestion";
        await f.RaiseActivatedTranscriptAsync("Kora, accept memory suggestion", 1);
        operations.Should().Equal(SuggestionOperation.Accept, SuggestionOperation.Save);
        main.Transcript.Should().Contain("Session memory was saved");
    }

    [Fact]
    public async Task UnexpectedMemorySuggestionFailureReleasesOwnedBusyStateWithoutSpeakingDetails()
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        BindEvidenceSelection(main);
        var calls = 0;
        main.ModelMemoryProposalVoiceRequested += _ =>
        {
            calls++;
            if (calls == 1) { throw new NotSupportedException("PRIVATE_FAILURE"); }
            return Task.FromResult(false);
        };
        var first = () => f.RaiseActivatedTranscriptAsync("Kora, review memory suggestion", 1);
        await first.Should().ThrowAsync<NotSupportedException>();
        main.Transcript.Should().NotContain("PRIVATE_FAILURE");
        await f.RaiseActivatedTranscriptAsync("Kora, review memory suggestion", 1);
        calls.Should().Be(2);
        main.Transcript.Should().Contain("Memory suggestion was not confirmed");
        f.TextToSpeech.SpokenText.Should().NotContain("PRIVATE_FAILURE");
    }
}
