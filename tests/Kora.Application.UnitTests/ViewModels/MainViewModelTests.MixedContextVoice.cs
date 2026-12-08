using AwesomeAssertions;
using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Communication;
using Kora.Core.Voice;
using Operation = Kora.Core.Commands.MixedContextVoiceCommand.OperationKind;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("context answer open", "confirm context answer", 1)]
    [InlineData("context answer open", "cancel context answer", 0)]
    [InlineData("context answer open", "yes", 0)]
    [InlineData("context advisory open", "confirm context answer", 1)]
    [InlineData("context advisory open", "cancel context answer", 0)]
    [InlineData("context advisory open", "yes", 0)]
    [InlineData("context follow-up open", "confirm context answer", 1)]
    [InlineData("context follow-up open", "cancel context answer", 0)]
    [InlineData("context follow-up open", "yes", 0)]
    public async Task MixedContextReadbackRequiresExactReplyAndNeverSpeaksTheQuestion(string opening, string reply, int expected)
    {
        var f = await AutomaticConfirmationHost();
        await using var main = f.ViewModel;
        await main.SetAssistantNameAsync("Nova");
        main.BindMixedContextVoiceSelection(() => BindEvidenceSelection(main));
        var confirmed = 0;
        var retired = false;
        main.MixedContextVoiceRequested += capture =>
        {
            capture.OpeningOperation.Should().Be(opening switch
            {
                "context advisory open" => Operation.AdvisoryOpen,
                "context follow-up open" => Operation.FollowUpOpen,
                _ => Operation.Open,
            });
            capture.TryBind(() => !retired, command =>
            {
                HostActivity.RequireCurrent().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                if (command.Operation is Operation.Question) { command.Body.Should().Be(" PRIVATE_QUESTION  "); }
                if (command.Operation is Operation.Confirm) { confirmed++; }
                return Task.FromResult(new MainViewModel.MixedContextVoiceResult("Done.",
                    command.Operation is Operation.Review ? "Selected conversation. 1 earlier message, 1 session memory. Instruction policy. LOCAL ONLY, NO TOOLS. 200 of 32768 bytes; 3 of 16 items. Single use within two minutes. An answer is not guaranteed." : null,
                    command.Operation is Operation.Review));
            }, () => retired = true).Should().BeTrue();
            capture.TryBind(static () => true, _ => throw new InvalidOperationException(), static () => { }).Should().BeFalse();
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Nova, " + opening, 1);
        main.Transcript.Should().Contain(opening switch
        {
            "context advisory open" => "Advisory context selection opened",
            "context follow-up open" => "History follow-up selection opened",
            _ => "Context selection opened",
        });
        await f.RaiseActivatedTranscriptAsync("Nova, context question  PRIVATE_QUESTION  ", 1);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        await f.RaiseActivatedTranscriptAsync("Nova, review context answer", 1);
        confirmed.Should().Be(expected);
        retired.Should().BeTrue();
        f.TextToSpeech.SpokenText.Should().NotContain("PRIVATE_QUESTION").And.NotContain("Kora");
        f.Voice.StartedPhrases.Should().Equal("confirm context answer", "cancel context answer");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        await f.RaiseActivatedTranscriptAsync("Nova, confirm context answer", 1);
        confirmed.Should().Be(expected, "confirmation is single-use");
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("native-review")]
    [InlineData("stale-readback")]
    [InlineData("input")]
    [InlineData("selection")]
    [InlineData("binding")]
    [InlineData("owner")]
    [InlineData("privacy")]
    [InlineData("name")]
    [InlineData("speech")]
    [InlineData("typed")]
    [InlineData("unprefixed")]
    public async Task MixedContextExplicitConfirmationRevalidatesOriginalReadbackAndAdmission(string change)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var selected = true;
        var selection = BindEvidenceSelection(main, () => selected);
        main.BindMixedContextVoiceSelection(() => selection);
        var current = true;
        var reviewed = true;
        var confirmed = 0;
        MainViewModel.MixedContextVoiceCapture? observed = null;
        main.MixedContextVoiceRequested += capture =>
        {
            observed = capture;
            capture.TryBind(() => current, command =>
            {
                if (command.Operation is Operation.Confirm) { confirmed++; }
                return Task.FromResult(new MainViewModel.MixedContextVoiceResult("Done.",
                    command.Operation is Operation.Review ? "Content-free review." : null, true)
                    { ReviewCurrent = () => reviewed });
            }, () => current = false).Should().BeTrue();
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, context answer open", 1);
        if (change is not "native-review") { await f.RaiseActivatedTranscriptAsync("Kora, review context answer", 1); }
        switch (change)
        {
            case "stale-readback": reviewed = false; break;
            case "input": await f.RunAsync("help"); break;
            case "selection": selected = false; break;
            case "binding": main.BindMixedContextVoiceSelection(null); break;
            case "owner": main.BindVoiceOwnershipGate(static () => false); break;
            case "privacy": main.CloseForObservedPrivacyEvent("fixture", true); break;
            case "name": await main.SetAssistantNameAsync("Nova"); break;
            case "speech": main.DefaultResponseMode = ResponseOutputMode.VisualOnly; break;
        }
        if (change is "typed") { await f.RunAsync("Kora, confirm context answer"); }
        else { await f.RaiseActivatedTranscriptAsync((change is "unprefixed" ? "" : "Kora, ")
            + (change is "cancel" ? "cancel context answer" : "confirm context answer"), 1); }
        confirmed.Should().Be(change is "confirm" ? 1 : 0);
        observed!.IsCurrent.Should().BeFalse();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("no-selection")]
    [InlineData("unbound")]
    [InlineData("stale")]
    [InlineData("invalid")]
    [InlineData("speech")]
    [InlineData("prepare-fault")]
    [InlineData("execute-fault")]
    [InlineData("playback-fault")]
    [InlineData("review-drift")]
    [InlineData("selection-drift")]
    [InlineData("retire-before-dispatch")]
    [InlineData("speech-drift")]
    [InlineData("cancel-fault")]
    [InlineData("unexpected-fault")]
    public async Task MixedContextFailuresNeverLeaveConfirmableAuthorityOrExposePrivateErrors(string fault)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var selected = true;
        var selection = BindEvidenceSelection(main, () => selected);
        var current = true;
        var selections = 0;
        main.BindMixedContextVoiceSelection(() =>
        {
            if (++selections == 2 && fault is "retire-before-dispatch") { current = false; }
            return fault is "no-selection" ? null : selection;
        });
        var confirmed = 0;
        if (fault is not "missing")
        {
            main.MixedContextVoiceRequested += capture =>
            {
                if (fault is "prepare-fault") { throw new IOException("PRIVATE_ERROR"); }
                if (fault is not "unbound")
                {
                    capture.TryBind(() => current && fault is not "stale", command =>
                    {
                        if (fault is "execute-fault" or "cancel-fault") { throw new IOException("PRIVATE_ERROR"); }
                        if (fault is "unexpected-fault") { throw new NotSupportedException("PRIVATE_ERROR"); }
                        if (command.Operation is Operation.Confirm) { confirmed++; }
                        if (fault is "selection-drift") { selected = false; }
                        return Task.FromResult(new MainViewModel.MixedContextVoiceResult("Reviewed.",
                            "Content-free sources.", true) { ReviewCurrent = () => fault is not "review-drift" });
                    }, () =>
                    {
                        current = false;
                        if (fault is "cancel-fault") { throw new IOException("PRIVATE_ERROR"); }
                    });
                }
                return Task.FromResult(true);
            };
        }
        if (fault is "speech") { main.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (fault is "playback-fault") { f.TextToSpeech.SpeakException = new IOException("PRIVATE_ERROR"); }
        if (fault is "speech-drift") { f.TextToSpeech.BeforeSpeak = () => main.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        await f.RaiseActivatedTranscriptAsync("Kora, context answer open" + (fault is "invalid" ? " now" : ""), 1);
        if (fault is "unexpected-fault")
        {
            await ((Func<Task>)(() => f.RaiseActivatedTranscriptAsync("Kora, review context answer", 1)))
                .Should().ThrowAsync<NotSupportedException>();
            main.Transcript.Should().StartWith("Context answer was not confirmed.");
        }
        else { await f.RaiseActivatedTranscriptAsync("Kora, review context answer", 1); }
        await f.RaiseActivatedTranscriptAsync("Kora, confirm context answer", 1);
        confirmed.Should().Be(0);
        main.Transcript.Should().NotContain("PRIVATE_ERROR");
    }

    [Fact]
    public async Task MixedContextBudgetRecoveryRequiresNewReadbackAndNeverAutomaticallyConfirmsOverBudget()
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var selection = BindEvidenceSelection(main);
        main.BindMixedContextVoiceSelection(() => selection);
        var current = true;
        var confirmed = 0;
        main.MixedContextVoiceRequested += capture =>
        {
            capture.TryBind(() => current, command =>
            {
                if (command.Operation is Operation.Confirm) { confirmed++; }
                return Task.FromResult(command.Operation switch
                {
                    Operation.Review => new MainViewModel.MixedContextVoiceResult("Reviewed.", "OVER BUDGET: 40000 of 32768 bytes.", false),
                    Operation.Omit => new MainViewModel.MixedContextVoiceResult("Reviewed.", "30000 of 32768 bytes.", true),
                    _ => new MainViewModel.MixedContextVoiceResult("Done."),
                });
            }, () => current = false);
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, context answer open", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, context history 1,2", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, context memories 1", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, context instruction 1", 1);
        var captures = f.Voice.StartedPhrases.ToArray();
        await f.RaiseActivatedTranscriptAsync("Kora, review context answer", 1);
        main.Transcript.Should().Contain("Over budget");
        f.Voice.StartedPhrases.Should().Equal(captures);
        await f.RaiseActivatedTranscriptAsync("Kora, omit context item 1", 1);
        main.Transcript.Should().Contain("Readback complete");
        await f.RaiseActivatedTranscriptAsync("Kora, confirm context answer", 1);
        confirmed.Should().Be(1);
        current.Should().BeFalse();
    }

    [Fact]
    public async Task MixedContextNewOpenRetiresPreviousSelectionAndPreparationCannotBeReentered()
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var selection = BindEvidenceSelection(main);
        main.BindMixedContextVoiceSelection(() => selection);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        main.MixedContextVoiceRequested += async capture =>
        {
            calls++;
            if (calls == 1)
            {
                entered.TrySetResult();
                await release.Task;
            }
            var current = true;
            capture.TryBind(() => current, _ => Task.FromResult(new MainViewModel.MixedContextVoiceResult("Done.")),
                () => current = false);
            return true;
        };
        var opening = f.RaiseActivatedTranscriptAsync("Kora, context answer open", 1);
        await entered.Task.WaitAsync(TestContext.Current.CancellationToken);
        await f.RunAsync("Kora, context answer open");
        release.TrySetResult();
        await opening;
        await f.RaiseActivatedTranscriptAsync("Kora, context answer open", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, context answer open", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, cancel context answer", 1);
        calls.Should().Be(3);
    }
}
