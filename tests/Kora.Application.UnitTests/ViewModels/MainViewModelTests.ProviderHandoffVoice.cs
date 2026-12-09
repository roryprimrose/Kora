using AwesomeAssertions;
using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;
using HandoffOperation = Kora.Core.Commands.ProviderHandoffVoiceCommand.OperationKind;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("confirm", HandoffOperation.Confirm)]
    [InlineData("decline", HandoffOperation.Decline)]
    public async Task ProviderHandoffNeedsSeparateReviewAndExactVoiceAnswer(string answer, HandoffOperation expected)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var selected = BindEvidenceSelection(main);
        var operations = new List<HandoffOperation>();
        var retired = false;
        main.ProviderHandoffVoiceRequested += capture =>
        {
            capture.Session.Should().Be(selected.Target.Authority.SessionId);
            capture.TryBind(() => false, _ => throw new InvalidOperationException(), () => { }).Should().BeFalse();
            capture.TryBind(() => !retired, command =>
            {
                HostActivity.RequireCurrent().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                operations.Add(command.Operation);
                return Task.FromResult(command.Operation == HandoffOperation.Review
                    ? new MainViewModel.ProviderHandoffVoiceResult("Reviewed", "Provider Copilot. Model model. Account/profile account. Evidence count 2; kinds: context evidence. Reason: local processing is unavailable.")
                    : new MainViewModel.ProviderHandoffVoiceResult("Exact handoff answer recorded."));
            }, () => retired = true).Should().BeTrue();
            capture.TryBind(() => true, _ => throw new InvalidOperationException(), () => { }).Should().BeFalse();
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, confirm provider handoff", 1);
        operations.Should().BeEmpty();
        await f.RaiseActivatedTranscriptAsync("Kora, review provider handoff", 1);
        main.Transcript.Should().Contain("Readback complete");
        f.TextToSpeech.SpokenText.Should().Contain("Evidence count 2").And.NotContain("PRIVATE_EVIDENCE");
        operations.Should().Equal(HandoffOperation.Review);
        await f.RaiseActivatedTranscriptAsync("Kora, " + answer + " provider handoff", 1);
        operations.Should().Equal(HandoffOperation.Review, expected);
        main.Transcript.Should().Be("Exact handoff answer recorded.");
        retired.Should().BeTrue();
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProviderHandoffRemovalInvalidatesSpokenReviewUntilSeparatelyReviewed(bool rereview)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        BindEvidenceSelection(main);
        var operations = new List<HandoffOperation>();
        main.ProviderHandoffVoiceRequested += capture =>
        {
            capture.TryBind(() => true, command =>
            {
                operations.Add(command.Operation);
                if (command.Operation == HandoffOperation.Remove) { command.Evidence.Should().Equal(1, 2); }
                return Task.FromResult(new MainViewModel.ProviderHandoffVoiceResult("Updated",
                    command.Operation == HandoffOperation.Confirm ? null : "Content-free exact provider handoff readback."));
            }, () => { });
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, review provider handoff", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, remove handoff evidence 1,2", 1);
        main.Transcript.Should().Contain("separately review provider handoff");
        if (rereview)
        {
            await f.RaiseActivatedTranscriptAsync("Kora, confirm provider handoff", 1);
            await f.RaiseActivatedTranscriptAsync("Kora, review provider handoff", 1);
        }
        await f.RaiseActivatedTranscriptAsync("Kora, confirm provider handoff", 1);
        operations.Should().Equal(rereview
            ? [HandoffOperation.Review, HandoffOperation.Remove, HandoffOperation.Review, HandoffOperation.Confirm]
            : [HandoffOperation.Review, HandoffOperation.Remove]);
    }

    [Theory]
    [InlineData("call")]
    [InlineData("selection")]
    [InlineData("speech")]
    [InlineData("owner")]
    [InlineData("input")]
    [InlineData("typed")]
    [InlineData("unactivated")]
    [InlineData("invalid")]
    [InlineData("stale")]
    public async Task ProviderHandoffRefusesChangedAuthorityAndNonvoiceAnswers(string boundary)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var selected = true;
        BindEvidenceSelection(main, () => selected);
        var current = true;
        var operations = new List<HandoffOperation>();
        main.ProviderHandoffVoiceRequested += capture =>
        {
            capture.TryBind(() => current, command =>
            {
                operations.Add(command.Operation);
                return Task.FromResult(new MainViewModel.ProviderHandoffVoiceResult("Reviewed", "Content-free exact handoff readback."));
            }, () => { });
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, review provider handoff", 1);
        switch (boundary)
        {
            case "call": f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; break;
            case "selection": selected = false; break;
            case "speech": main.DefaultResponseMode = ResponseOutputMode.VisualOnly; break;
            case "owner": main.BindVoiceOwnershipGate(() => false); break;
            case "input": await f.RunAsync("help"); break;
            case "stale": current = false; break;
        }
        if (boundary is "typed") { await f.RunAsync("Kora, confirm provider handoff"); }
        else
        {
            await f.RaiseActivatedTranscriptAsync((boundary is "unactivated" ? "" : "Kora, ")
                + (boundary is "invalid" ? "confirm provider handoff now" : "confirm provider handoff"), 1);
        }
        operations.Should().Equal(HandoffOperation.Review);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("unbound")]
    [InlineData("fault")]
    [InlineData("readback")]
    [InlineData("authority")]
    public async Task ProviderHandoffNeverConfirmsUnavailableOrFailedReview(string boundary)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var selected = true;
        BindEvidenceSelection(main, () => selected);
        var decisions = 0;
        if (boundary is not "missing")
        {
            main.ProviderHandoffVoiceRequested += capture =>
            {
                if (boundary is "fault") { throw new IOException("PRIVATE_EVIDENCE"); }
                if (boundary is "authority")
                {
                    selected = false;
                    capture.IsCurrent.Should().BeFalse();
                    capture.TryBind(() => true, _ => throw new InvalidOperationException(), () => { }).Should().BeFalse();
                    return Task.FromResult(false);
                }
                if (boundary is not "unbound")
                {
                    capture.TryBind(() => true, command =>
                    {
                        if (command.Operation == HandoffOperation.Confirm) { decisions++; }
                        return Task.FromResult(new MainViewModel.ProviderHandoffVoiceResult("Not reviewed"));
                    }, () => { });
                }
                return Task.FromResult(true);
            };
        }
        await f.RaiseActivatedTranscriptAsync("Kora, review provider handoff", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, confirm provider handoff", 1);
        decisions.Should().Be(0);
        f.TextToSpeech.SpokenText.Should().BeNull();
    }

    [Theory]
    [InlineData("confirm provider handoff", HandoffOperation.Confirm)]
    [InlineData("decline provider handoff", HandoffOperation.Decline)]
    [InlineData("yes", HandoffOperation.Invalid)]
    public async Task ProviderHandoffAutomaticReplyAcceptsOnlyTheExactSeparateDecision(string reply, HandoffOperation expected)
    {
        var f = await AutomaticConfirmationHost();
        await using var main = f.ViewModel;
        BindEvidenceSelection(main);
        var operations = new List<HandoffOperation>();
        main.ProviderHandoffVoiceRequested += capture =>
        {
            capture.TryBind(() => true, command =>
            {
                operations.Add(command.Operation);
                return Task.FromResult(new MainViewModel.ProviderHandoffVoiceResult("Exact handoff answered",
                    command.Operation == HandoffOperation.Review ? "Content-free exact handoff readback." : null));
            }, () => { });
            return Task.FromResult(true);
        };
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        await f.RaiseActivatedTranscriptAsync("Kora, review provider handoff", 1);
        operations.Should().Equal(expected == HandoffOperation.Invalid
            ? [HandoffOperation.Review] : [HandoffOperation.Review, expected]);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("review provider handoff")]
    [InlineData("decline provider handoff")]
    public async Task ProviderHandoffRemovalReplyPerformsFreshReviewBeforeExactConfirmation(string removalReply)
    {
        var f = await AutomaticConfirmationHost();
        await using var main = f.ViewModel;
        BindEvidenceSelection(main);
        var operations = new List<HandoffOperation>();
        main.ProviderHandoffVoiceRequested += capture =>
        {
            capture.TryBind(() => true, command =>
            {
                operations.Add(command.Operation);
                return Task.FromResult(new MainViewModel.ProviderHandoffVoiceResult("Exact handoff updated",
                    command.Operation is HandoffOperation.Review or HandoffOperation.Remove
                        ? "Content-free exact handoff readback." : null));
            }, () => { });
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, review provider handoff", 1);
        var readbacks = 0;
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = ++readbacks == 1
            ? removalReply : "confirm provider handoff";
        await f.RaiseActivatedTranscriptAsync("Kora, remove handoff evidence 1", 1);
        operations.Should().Equal(removalReply.StartsWith("review", StringComparison.Ordinal)
            ? [HandoffOperation.Review, HandoffOperation.Remove, HandoffOperation.Review, HandoffOperation.Confirm]
            : [HandoffOperation.Review, HandoffOperation.Remove, HandoffOperation.Decline]);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("offer")]
    [InlineData("concurrent")]
    public async Task ProviderHandoffReadbackCannotOutliveSelectionOfferOrConcurrentInput(string boundary)
    {
        var f = await AutomaticConfirmationHost();
        await using var main = f.ViewModel;
        var selected = true;
        var current = true;
        BindEvidenceSelection(main, () => selected);
        var operations = new List<HandoffOperation>();
        Task competing = Task.CompletedTask;
        main.ProviderHandoffVoiceRequested += capture =>
        {
            capture.TryBind(() => current, command =>
            {
                operations.Add(command.Operation);
                return Task.FromResult(new MainViewModel.ProviderHandoffVoiceResult("Reviewed", "Exact handoff readback."));
            }, () => { });
            return Task.FromResult(true);
        };
        f.TextToSpeech.BeforeSpeak = () =>
        {
            f.Voice.EarlyTranscript = "confirm provider handoff";
            if (boundary is "concurrent") { competing = f.RunAsync("Kora, confirm provider handoff"); }
            else
            {
                f.Voice.BeforeStopFailure = () =>
                {
                    if (boundary is "selection") { selected = false; }
                    else { current = false; }
                };
            }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, review provider handoff", 1);
        await competing;
        operations.Should().Equal(HandoffOperation.Review);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("before-execute")]
    [InlineData("after-execute-selection")]
    [InlineData("after-execute-offer")]
    [InlineData("before-answer-selection")]
    [InlineData("before-answer-offer")]
    public async Task ProviderHandoffRevalidatesAcrossUiDispatchAndReadbackCompletion(string boundary)
    {
        var f = await AutomaticConfirmationHost();
        await using var main = f.ViewModel;
        var selected = true;
        var current = true;
        BindEvidenceSelection(main, () => selected);
        var operations = new List<HandoffOperation>();
        main.ProviderHandoffVoiceRequested += capture =>
        {
            capture.TryBind(() => current, command =>
            {
                operations.Add(command.Operation);
                if (boundary is "after-execute-selection") { selected = false; }
                if (boundary is "after-execute-offer") { current = false; }
                return Task.FromResult(new MainViewModel.ProviderHandoffVoiceResult("Reviewed", "Exact handoff readback."));
            }, () => { });
            if (boundary is "before-execute") { f.Dispatcher.BeforePost = () => current = false; }
            return Task.FromResult(true);
        };
        f.TextToSpeech.BeforeSpeak = () =>
        {
            f.Voice.EarlyTranscript = "confirm provider handoff";
            if (boundary.StartsWith("before-answer", StringComparison.Ordinal))
            {
                f.Voice.BeforeStopFailure = () => f.Dispatcher.BeforePost = () =>
                {
                    if (boundary is "before-answer-selection") { selected = false; }
                    else { current = false; }
                };
            }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, review provider handoff", 1);
        operations.Should().Equal(boundary is "before-execute" ? [] : [HandoffOperation.Review]);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task ProviderHandoffRetirementFailureDoesNotLeaveTheVoiceRouteBusy()
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        BindEvidenceSelection(main);
        var fail = true;
        var preparations = 0;
        main.ProviderHandoffVoiceRequested += capture =>
        {
            preparations++;
            capture.TryBind(() => true, _ => Task.FromResult(new MainViewModel.ProviderHandoffVoiceResult("No readback")),
                () => { if (fail) { throw new IOException("Deterministic retirement failure."); } });
            return Task.FromResult(true);
        };
        var first = () => f.RaiseActivatedTranscriptAsync("Kora, review provider handoff", 1);
        await first.Should().ThrowAsync<IOException>();
        fail = false;
        await f.RaiseActivatedTranscriptAsync("Kora, review provider handoff", 1);
        preparations.Should().Be(2);
        main.Transcript.Should().Be("No readback");
    }

}
