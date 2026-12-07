using AwesomeAssertions;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using System.Text;
using Kora.Application.Diagnostics;
using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Context.EvidenceAnswers;
using Kora.Core.Communication;
using Kora.Core.Voice;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private static MainViewModel.EvidenceConversationCapture BindEvidenceSelection(MainViewModel host,
        Func<bool>? current = null, bool named = true)
    {
        var id = new HostId<SessionIdentity>(Guid.NewGuid());
        var selected = new MainViewModel.EvidenceConversationCapture(
            new SessionWorkspaceEntry(new(id, new(1), true), named ? new(id, new(1), new("Selected conversation")) : null),
            current ?? (() => true));
        host.BindEvidenceVoiceSelection(() => selected);
        return selected;
    }

    private static EvidenceAnswerReview VoiceEvidenceReview(MainViewModel.EvidenceVoiceCapture capture)
    {
        var now = DateTimeOffset.UtcNow;
        var record = new EvidenceRecord(new(EvidenceSource.Log, new(Guid.NewGuid())), now, now.AddHours(1),
            EvidenceSegmentStatus.Present, null, null, null, null, "Information", "Example", 42,
            "private diagnostic marker", new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), null, null, []);
        return new(Encoding.UTF8.GetString(DurableEvidenceQuery.Serialize(
            new(EvidencePageStatus.Available, [record], null, [], EvidencePage.StorageDisclosure))),
            capture.Command.Question!, capture.Request, now);
    }

    [Theory]
    [InlineData("confirm evidence answer", 1)]
    [InlineData("cancel evidence answer", 0)]
    [InlineData("yes", 0)]
    public async Task EvidenceVoiceRequiresExactReplyAndNeverSpeaksPageQuestionOrAnswer(string reply, int expected)
    {
        var f = await AutomaticConfirmationHost();
        await using var host = f.ViewModel;
        BindEvidenceSelection(host);
        var calls = 0;
        var cancelled = false;
        Func<bool>? admission = null;
        host.EvidenceVoiceRequested += capture =>
        {
            var review = VoiceEvidenceReview(capture);
            capture.IsAdmitted.Should().BeTrue();
            admission = host.CaptureEvidenceAnswerAdmission();
            admission().Should().BeTrue();
            capture.TryBindReview(review, () => !cancelled, () =>
            {
                HostActivity.RequireCurrent().Request.Should().BeSameAs(review.Original);
                admission().Should().BeTrue();
                calls++;
                return Task.FromResult<EvidenceAnswerOutcome?>(EvidenceAnswerOutcome.Succeeded);
            }, () => cancelled = true).Should().BeTrue();
            capture.TryBindReview(review, () => true, () => throw new InvalidOperationException(), () => { }).Should().BeFalse();
            return Task.FromResult(true);
        };
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        await f.RaiseActivatedTranscriptAsync("Kora, evidence question Private question?", 1);
        calls.Should().Be(expected, host.Transcript);
        f.TextToSpeech.SpokenText.Should().Contain("1 records").And.Contain("NEW Local context conversation")
            .And.Contain("retains the question and validated final answer")
            .And.NotContain("Private question?").And.NotContain("private diagnostic marker").And.NotContain("Succeeded");
        f.Voice.StartedPhrases.Should().Equal("confirm evidence answer", "cancel evidence answer");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        await f.RaiseActivatedTranscriptAsync("Kora, confirm evidence answer", 1);
        calls.Should().Be(expected);
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("stale")]
    [InlineData("input")]
    [InlineData("owner")]
    [InlineData("name")]
    [InlineData("speech")]
    [InlineData("privacy")]
    [InlineData("typed")]
    [InlineData("unprefixed")]
    public async Task ExplicitEvidenceVoiceConfirmationRevalidatesOriginalReview(string change)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var host = f.ViewModel;
        BindEvidenceSelection(host);
        var current = true;
        var calls = 0;
        host.EvidenceVoiceRequested += capture =>
        {
            capture.TryBindReview(VoiceEvidenceReview(capture), () => current, () =>
            {
                calls++;
                return Task.FromResult<EvidenceAnswerOutcome?>(EvidenceAnswerOutcome.Unavailable);
            }, () => current = false);
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, evidence question Private question?", 1);
        host.Transcript.Should().Contain("Readback complete");
        switch (change)
        {
            case "stale": current = false; break;
            case "input": await f.RunAsync("evidence trace help"); break;
            case "owner": host.BindVoiceOwnershipGate(() => false); break;
            case "name": await host.SetAssistantNameAsync("Nova"); break;
            case "speech": host.DefaultResponseMode = ResponseOutputMode.VisualOnly; break;
            case "privacy": host.CloseForObservedPrivacyEvent("fixture", true); break;
        }
        if (change is "typed") { await f.RunAsync("confirm evidence answer"); }
        else { await f.RaiseActivatedTranscriptAsync((change is "unprefixed" ? "" : "Kora, ")
            + (change is "cancel" ? "cancel evidence answer" : "confirm evidence answer"), 1); }
        calls.Should().Be(change is "confirm" ? 1 : 0, host.Transcript);
    }

    [Theory]
    [InlineData("search evidence log", true)]
    [InlineData("next evidence page", false)]
    public async Task EvidenceLogReadSpeaksOnlyBoundedCountAndContinuation(string phrase, bool more)
    {
        var f = await AutomaticConfirmationHost();
        await using var host = f.ViewModel;
        BindEvidenceSelection(host);
        host.EvidenceVoiceRequested += capture =>
        {
            capture.TryBindPage(3, more, () => true).Should().BeTrue();
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1);
        f.TextToSpeech.SpokenText.Should().Be("Evidence log: 3 records. "
            + (more ? "More bounded pages available." : "No more pages in this snapshot."));
        f.Voice.StartedPhrases.Should().NotContain("confirm evidence answer");
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("binding")]
    [InlineData("input")]
    public async Task EvidenceSelectionRevocationPreventsLatePageBindingAndDisclosure(string change)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var host = f.ViewModel;
        var current = true;
        BindEvidenceSelection(host, () => current);
        var entered = new TaskCompletionSource<MainViewModel.EvidenceVoiceCapture>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Func<bool>? admitted = null;
        host.EvidenceVoiceRequested += async capture =>
        {
            admitted = host.CaptureEvidenceAnswerAdmission();
            entered.TrySetResult(capture);
            await release.Task;
            capture.TryBindPage(1, false, () => true).Should().BeFalse();
            return false;
        };
        var pending = f.RaiseActivatedTranscriptAsync("Kora, search evidence log", 1);
        var active = await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        if (change is "selection") { current = false; }
        if (change is "binding") { host.BindEvidenceVoiceSelection(null); }
        if (change is "input")
        {
            await f.RunAsync("search evidence log");
            current = false;
        }
        active.IsAdmitted.Should().BeFalse();
        admitted!().Should().BeFalse();
        release.TrySetResult();
        await pending;
        host.Transcript.Should().NotContain("Evidence log:");
    }

    [Theory]
    [InlineData("unsupported")]
    [InlineData("failed")]
    [InlineData("null")]
    [InlineData("selection")]
    [InlineData("input")]
    public async Task EvidenceAnswerTerminalStatusNeverClaimsAStaleOrAbsentAnswer(string outcome)
    {
        var f = await AutomaticConfirmationHost();
        await using var host = f.ViewModel;
        var current = true;
        BindEvidenceSelection(host, () => current, named: false);
        var calls = 0;
        host.EvidenceVoiceRequested += capture =>
        {
            var review = VoiceEvidenceReview(capture);
            var wrongOriginal = new EvidenceAnswerReview(review.Page, review.Question,
                HostRequest.Create(RequestOrigin.ActivatedVoice), DateTimeOffset.UtcNow);
            capture.TryBindReview(wrongOriginal, () => true, () => throw new InvalidOperationException(),
                () => { }).Should().BeFalse();
            capture.TryBindPage(1, false, () => false).Should().BeFalse();
            capture.TryBindReview(review, () => current, async () =>
            {
                calls++;
                if (outcome is "selection") { current = false; }
                if (outcome is "input") { await f.RunAsync("help"); }
                return outcome is "null" ? null : outcome is "unsupported"
                    ? EvidenceAnswerOutcome.Unsupported : EvidenceAnswerOutcome.Unavailable;
            }, () => { }).Should().BeTrue();
            return Task.FromResult(true);
        };
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = "confirm evidence answer";
        await f.RaiseActivatedTranscriptAsync("Kora, evidence question Original question?", 1);
        calls.Should().Be(1);
        host.Transcript.Should().Contain(outcome is "unsupported" ? "does not support an answer" : outcome is "failed"
            ? "couldn't complete the answer" : "No answer claimed");
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("readback")]
    public async Task EvidenceReviewChangedDuringReadbackNeverConfirms(string change)
    {
        var f = await AutomaticConfirmationHost();
        await using var host = f.ViewModel;
        var current = true;
        BindEvidenceSelection(host, () => current);
        var calls = 0;
        var native = true;
        host.EvidenceVoiceRequested += capture =>
        {
            capture.TryBindReview(VoiceEvidenceReview(capture), () => native, () =>
            {
                calls++;
                return Task.FromResult<EvidenceAnswerOutcome?>(EvidenceAnswerOutcome.Succeeded);
            }, () => { });
            return Task.FromResult(true);
        };
        f.TextToSpeech.BeforeSpeak = () =>
        {
            f.Voice.EarlyTranscript = "confirm evidence answer";
            f.Voice.BeforeStopFailure = () =>
            {
                if (change is "selection") { current = false; }
                else { native = false; }
            };
        };
        await f.RaiseActivatedTranscriptAsync("Kora, evidence question Question?", 1);
        calls.Should().Be(0);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("unbound")]
    [InlineData("stale")]
    [InlineData("prepare-fault")]
    [InlineData("retire-fault")]
    [InlineData("playback")]
    [InlineData("speech")]
    [InlineData("invalid")]
    public async Task EvidenceVoiceUnavailablePreparationCannotLeaveConfirmableReview(string boundary)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var host = f.ViewModel;
        BindEvidenceSelection(host);
        var calls = 0;
        if (boundary is not "missing")
        {
            host.EvidenceVoiceRequested += capture =>
            {
                if (boundary is "prepare-fault") { throw new IOException("private marker"); }
                if (boundary is not "unbound")
                {
                    capture.TryBindReview(VoiceEvidenceReview(capture), () => boundary is not "stale", () =>
                    {
                        calls++;
                        return Task.FromResult<EvidenceAnswerOutcome?>(EvidenceAnswerOutcome.Succeeded);
                    }, () =>
                    {
                        if (boundary is "retire-fault") { throw new IOException("private marker"); }
                    });
                }
                return Task.FromResult(boundary is not "retire-fault");
            };
        }
        if (boundary is "playback") { f.TextToSpeech.SpeakException = new IOException("private marker"); }
        if (boundary is "speech") { host.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        await f.RaiseActivatedTranscriptAsync("Kora, evidence question " + (boundary is "invalid" ? "!!!" : "Question?"), 1);
        await f.RaiseActivatedTranscriptAsync("Kora, confirm evidence answer", 1);
        calls.Should().Be(0);
        host.Transcript.Should().NotContain("private marker");
    }

    [Fact]
    public async Task UnexpectedNativePreparationFailureIsSurfacedAndDoesNotStrandVoiceOwnership()
    {
        var f = await AutomaticConfirmationHost(false);
        await using var host = f.ViewModel;
        BindEvidenceSelection(host);
        var preparations = 0;
        host.EvidenceVoiceRequested += capture =>
        {
            preparations++;
            if (preparations == 1) { throw new NotSupportedException("private marker"); }
            capture.TryBindPage(1, false, () => true).Should().BeTrue();
            return Task.FromResult(true);
        };
        var attempt = () => f.RaiseActivatedTranscriptAsync("Kora, search evidence log", 1);
        await attempt.Should().ThrowAsync<NotSupportedException>();
        host.Transcript.Should().NotContain("private marker").And.NotContain("Evidence log:");
        await f.RaiseActivatedTranscriptAsync("Kora, search evidence log", 1);
        preparations.Should().Be(2);
        host.Transcript.Should().StartWith("Evidence log:");
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("call")]
    public async Task CapturedEvidenceAdmissionDoesNotSurviveOwnerOrCallRevisionChanges(string change)
    {
        var fixture = new Fixture();
        var admitted = fixture.ViewModel.CaptureEvidenceAnswerAdmission();
        admitted().Should().BeTrue();
        if (change is "owner") { fixture.ViewModel.BindClipboardOwnershipGate(() => false); }
        else
        {
            await fixture.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi,
                fixture.ViewModel.CallPolicyRevision, TestContext.Current.CancellationToken);
        }
        admitted().Should().BeFalse();
        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("none", true)]
    [InlineData("local", true)]
    [InlineData("voice", false)]
    [InlineData("system", false)]
    [InlineData("invocation", false)]
    [InlineData("completed", false)]
    [InlineData("stopped", false)]
    public void EvidenceAnswerAdmissionRequiresCurrentOrdinaryOriginalInput(string origin, bool expected)
    {
        var fixture = new Fixture();
        var request = HostRequest.Create(origin is "voice" ? RequestOrigin.ActivatedVoice
            : origin is "system" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi);
        if (origin is "invocation") { request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid())); }
        using var root = origin is "none" ? null : HostActivity.BeginRoot(request,
            HostActivityLayer.Application, HostOperation.Request);
        if (origin is "completed") { root!.Complete(HostOperationOutcome.Completed); }
        if (origin is "stopped") { root!.Activity!.Stop(); }
        var admitted = fixture.ViewModel.CaptureEvidenceAnswerAdmission();
        admitted().Should().Be(expected);
        fixture.ViewModel.CloseForObservedPrivacyEvent("fixture", hidePresentation: true);
        admitted().Should().BeFalse();
        fixture.ViewModel.Dispose();
        admitted().Should().BeFalse();
    }
}
