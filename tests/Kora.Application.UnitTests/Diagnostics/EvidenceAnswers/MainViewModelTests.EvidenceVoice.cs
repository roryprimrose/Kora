using AwesomeAssertions;
using Kora.Application.ViewModels;
using Kora.Core.Hosting;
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
            capture.IsCurrent.Should().BeFalse("no native page has been bound yet");
            capture.TryBindPage(3, more, () => true).Should().BeTrue();
            capture.IsCurrent.Should().BeTrue();
            capture.TryBindPage(9, !more, () => true).Should().BeFalse("a capture binds only its first native page");
            (capture.RecordCount, capture.HasMore).Should().Be((3, more));
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1);
        f.TextToSpeech.SpokenText.Should().Be("Evidence log: 3 records. "
            + (more ? "More bounded pages available." : "No more pages in this snapshot."));
        f.Voice.StartedPhrases.Should().NotContain("confirm evidence answer");
    }

    [Theory]
    [InlineData("evidence question Private question?")]
    [InlineData("confirm evidence answer")]
    [InlineData("cancel evidence answer")]
    public async Task RetiredEvidenceAnswerCommandsCannotOpenANativeReviewOrStartAReply(string phrase)
    {
        var f = await AutomaticConfirmationHost();
        await using var host = f.ViewModel;
        BindEvidenceSelection(host);
        var preparations = 0;
        host.EvidenceVoiceRequested += _ => { preparations++; return Task.FromResult(true); };
        await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1);
        preparations.Should().Be(0);
        host.Transcript.Should().Contain("not available").And.NotContain("Private question?");
        f.TextToSpeech.SpokenText.Should().NotContain("Private question?").And.NotContain("NEW Local context");
        f.Voice.StartedPhrases.Should().NotContain("confirm evidence answer").And.NotContain("cancel evidence answer");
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
        host.EvidenceVoiceRequested += async capture =>
        {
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
        active.IsCurrent.Should().BeFalse();
        release.TrySetResult();
        await pending;
        host.Transcript.Should().NotContain("Evidence log:");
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
}
