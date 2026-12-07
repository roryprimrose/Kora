using AwesomeAssertions;
using Kora.Application.Network.ExternalBrowser;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Network.ExternalBrowser;
using Kora.Core.Presentation;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.HostSystem)]
    public async Task BrowserVoiceInitiatorLabelCannotReplaceTheActualHostOrigin(RequestOrigin origin)
    {
        var f = await ReplyHostAsync();
        var launch = new BrowserLauncher();
        f.ViewModel.BindExternalBrowserWorkflow(BrowserWorkflow(launch));
        f.ViewModel.BindFinalExternalBrowserVoice(new object(), () => [BrowserFinalVoiceTarget(f)]);
        using var request = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Application, HostOperation.Request);
        // Public entry points own this label; reflection exercises a forged label at the private dispatch boundary.
        var dispatch = typeof(MainViewModel).GetMethod("ExecuteExternalBrowserVoiceCommandAsync",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        await (Task)dispatch.Invoke(f.ViewModel,
            [new ExternalBrowserVoiceCommand(ExternalBrowserVoiceCommand.Operation.Review),
                "Kora, review external browser", SecurityAuditInitiator.VoiceCommand])!;
        f.ViewModel.Transcript.Should().Contain("refused");
        launch.Calls.Should().Be(0);
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "network.open-external-browser", StringComparison.Ordinal));
        await f.ViewModel.DisposeAsync();
    }

    private static MainViewModel.ExternalBrowserVoiceTarget BrowserFinalVoiceTarget(
        Fixture fixture, Func<bool>? current = null, Action<ExternalBrowserReview>? show = null)
    {
        const string text = "[site](https://example.com/final)";
        var original = HostRequest.Create(RequestOrigin.ActivatedVoice);
        var content = new AdmittedDetailContent(new(new(Guid.NewGuid()), 1), DetailContentKind.Markdown,
            DetailContentOrigin.FinalizedResponse, DetailSensitivity.DisclosureConfirmationRequired,
            "Final answer", "Exact source", text, new(original.SessionId, original.RequestId, original.TaskId));
        var state = new DetailViewerState(content, static () => true);
        state.CompleteRender(state.Generation, text, "Rendered", false);
        var source = state.CaptureFinalDocument();
        bool Current() => source.IsCurrent && (current?.Invoke() ?? true);
        return new(Current, () => Task.FromResult(fixture.ViewModel.PrepareExternalBrowser(
            source.CaptureNavigation(0, text.Length, "https://example.com/final"), Current)),
            show ?? (_ => { }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BrowserVoiceReadsCompleteDestinationThenRequiresSeparateOneShotConfirmOrCancel(bool cancel)
    {
        var f = await ReplyHostAsync();
        var launch = new BrowserLauncher();
        f.ViewModel.BindExternalBrowserWorkflow(new(launch, new BrowserNetwork(), f.Audit, TimeProvider.System));
        ExternalBrowserReview? shown = null;
        var owner = new object();
        f.ViewModel.BindFinalExternalBrowserVoice(owner, () => [BrowserFinalVoiceTarget(f, show: review => shown = review)]);
        await f.RaiseActivatedTranscriptAsync("Kora, review external browser", 1);
        shown.Should().NotBeNull();
        f.TextToSpeech.SpokenText.Should().Be(shown!.VoiceReadback);
        f.ViewModel.IsExternalBrowserReviewCurrent(shown).Should().BeTrue(f.ViewModel.Transcript);
        shown.VoiceReadbackAction.Should().NotBeNull(f.ViewModel.Transcript);
        f.TextToSpeech.SpokenText.Should().Contain("https://example.com/final").And.Contain("Host: example.com")
            .And.Contain("Opens outside this app.").And.Contain("I cannot stop or close the external browser or its background requests, including on lock, cancellation or privacy closure.");
        launch.Calls.Should().Be(0);
        await f.ViewModel.RefreshMicrophonesAsync();
        f.ViewModel.IsExternalBrowserReviewCurrent(shown).Should().BeTrue("catalog refresh alone does not replace the exact source");
        f.Voice.StartGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var opening = f.ViewModel.BeginPushToTalkAsync();
        f.ViewModel.IsBusy.Should().BeTrue();
        f.ViewModel.IsExternalBrowserReviewCurrent(shown).Should().BeTrue("separate confirmation capture keeps the original review");
        f.Voice.StartGate.SetResult();
        await opening;
        await f.ViewModel.EndPushToTalkAsync();
        f.ViewModel.IsExternalBrowserReviewCurrent(shown).Should().BeTrue("ending capture keeps the original review");
        await f.Voice.RaiseTranscriptAsync(cancel ? "Kora, cancel external browser" : "Kora, confirm external browser", 1);
        launch.Calls.Should().Be(cancel ? 0 : 1, f.ViewModel.Transcript);
        if (!cancel)
        {
            f.Audit.Events.Where(item => string.Equals(item.ActionId, "network.open-external-browser", StringComparison.Ordinal))
                .Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
            f.ViewModel.Transcript.Should().Contain("Windows accepted");
        }
        await f.RaiseActivatedTranscriptAsync("Kora, confirm external browser", 1);
        launch.Calls.Should().Be(cancel ? 0 : 1);
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.UnbindFinalExternalBrowserVoice(owner);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData(ExternalBrowserLaunchOutcome.Failed, "Windows declined")]
    [InlineData(ExternalBrowserLaunchOutcome.Cancelled, "cancelled before launch")]
    [InlineData(ExternalBrowserLaunchOutcome.Denied, "opening denied")]
    [InlineData(ExternalBrowserLaunchOutcome.Unknown, "outcome unknown")]
    public async Task BrowserVoiceReportsTheActualTerminalOutcomeWithoutReplaying(
        ExternalBrowserLaunchOutcome outcome, string message)
    {
        var f = await ReplyHostAsync();
        var launch = new BrowserLauncher { Result = outcome };
        f.ViewModel.BindExternalBrowserWorkflow(BrowserWorkflow(launch));
        ExternalBrowserReview? shown = null;
        f.ViewModel.BindFinalExternalBrowserVoice(new object(), () => [BrowserFinalVoiceTarget(f, show: review => shown = review)]);
        await f.RaiseActivatedTranscriptAsync("Kora, review external browser", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, confirm external browser", 1);
        launch.Calls.Should().Be(1);
        shown!.Outcome.Should().Be(outcome);
        f.ViewModel.Transcript.Should().Contain(message);
        await f.RaiseActivatedTranscriptAsync("Kora, confirm external browser", 1);
        launch.Calls.Should().Be(1);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("target")]
    [InlineData("review")]
    [InlineData("playback-completion")]
    public async Task BrowserVoiceCannotAdmitAuthorityWithdrawnDuringPreparationOrPlaybackCompletion(string boundary)
    {
        var f = await ReplyHostAsync();
        var launch = new BrowserLauncher();
        f.ViewModel.BindExternalBrowserWorkflow(BrowserWorkflow(launch));
        var live = true;
        var owner = new object();
        var originalTarget = BrowserFinalVoiceTarget(f, () => live);
        var target = originalTarget with { PrepareAsync = async () =>
        {
            var prepared = await originalTarget.PrepareAsync();
            if (boundary is "target") { live = false; }
            if (boundary is "review") { f.ViewModel.CancelExternalBrowserReview(prepared.Id); }
            return prepared;
        } };
        f.ViewModel.BindFinalExternalBrowserVoice(owner, () => [target]);
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (boundary is "playback-completion" && string.Equals(args.PropertyName, nameof(MainViewModel.IsSpeaking), StringComparison.Ordinal)
                && !f.ViewModel.IsSpeaking) { live = false; }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, review external browser", 1);
        f.ViewModel.Transcript.Should().Contain("refused");
        await f.RaiseActivatedTranscriptAsync("Kora, confirm external browser", 1);
        launch.Calls.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task BrowserVoicePreparationRefusesOverlappingTypedConfirmationUntilReadbackCompletes()
    {
        var f = await ReplyHostAsync();
        var launch = new BrowserLauncher();
        f.ViewModel.BindExternalBrowserWorkflow(BrowserWorkflow(launch));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var original = BrowserFinalVoiceTarget(f);
        var target = original with { PrepareAsync = async () =>
        {
            entered.SetResult();
            await release.Task;
            return await original.PrepareAsync();
        } };
        f.ViewModel.BindFinalExternalBrowserVoice(new object(), () => [target]);
        var preparing = f.RaiseActivatedTranscriptAsync("Kora, review external browser", 1);
        try
        {
            (await Task.WhenAny(preparing, entered.Task)).Should().BeSameAs(entered.Task, f.ViewModel.Transcript);
            await f.RunAsync("confirm external browser");
            f.ViewModel.Transcript.Should().Contain("refused");
            launch.Calls.Should().Be(0);
        }
        finally { release.SetResult(); await preparing; }
        await f.RaiseActivatedTranscriptAsync("Kora, confirm external browser", 1);
        launch.Calls.Should().Be(1, f.ViewModel.Transcript);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BrowserReviewNeverLaunchesWhileCaptureOpeningIsCancelledAndNativeReviewRemainsBusyGated(bool voice)
    {
        var f = await ReplyHostAsync();
        var launch = new BrowserLauncher();
        f.ViewModel.BindExternalBrowserWorkflow(BrowserWorkflow(launch));
        ExternalBrowserReview? shown = null;
        var target = BrowserFinalVoiceTarget(f, show: review => shown = review);
        if (voice)
        {
            f.ViewModel.BindFinalExternalBrowserVoice(new object(), () => [target]);
            await f.RaiseActivatedTranscriptAsync("Kora, review external browser", 1);
        }
        else
        {
            using var request = BrowserRoot();
            shown = await target.PrepareAsync();
        }
        f.Voice.StartGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Voice.IgnoreStartCancellation = true;
        var opening = f.ViewModel.BeginPushToTalkAsync();
        try
        {
            f.ViewModel.IsBusy.Should().BeTrue();
            f.ViewModel.IsExternalBrowserReviewCurrent(shown!).Should().Be(voice);
            await f.ViewModel.EndPushToTalkAsync();
            f.ViewModel.IsBusy.Should().BeTrue();
            f.ViewModel.IsExternalBrowserReviewCurrent(shown!).Should().BeFalse();
            using var request = BrowserRoot();
            (await f.ViewModel.ConfirmExternalBrowserAsync(shown!.Id)).Should().Be(ExternalBrowserLaunchOutcome.Denied);
        }
        finally { f.Voice.StartGate.TrySetResult(); await opening; }
        launch.Calls.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("none")]
    [InlineData("ambiguous")]
    [InlineData("retired")]
    [InlineData("typed")]
    [InlineData("syntax")]
    [InlineData("activation")]
    [InlineData("output")]
    [InlineData("owner")]
    [InlineData("call")]
    public async Task BrowserVoiceNeverOpensForAmbiguousTargetsOrUnavailableAuthority(string boundary)
    {
        var f = await ReplyHostAsync();
        var launch = new BrowserLauncher();
        f.ViewModel.BindExternalBrowserWorkflow(BrowserWorkflow(launch));
        var target = BrowserFinalVoiceTarget(f, () => boundary is not "retired");
        f.ViewModel.BindFinalExternalBrowserVoice(new object(),
            () => Enumerable.Repeat(target, boundary is "none" ? 0 : boundary is "ambiguous" ? 2 : 1).ToArray());
        if (boundary is "output") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "owner") { f.ViewModel.BindVoiceOwnershipGate(static () => false); }
        if (boundary is "call") { f.CallState.SetState(Kora.Core.Communication.CallState.Active); }
        if (boundary is "typed") { await f.RunAsync("review external browser"); }
        else { await f.RaiseActivatedTranscriptAsync(boundary is "syntax" ? "Kora, review external browser extra"
            : boundary is "activation" ? "review external browser" : "Kora, review external browser", 1); }
        await f.RaiseActivatedTranscriptAsync("Kora, confirm external browser", 1);
        launch.Calls.Should().Be(0);
        f.Session.LockCalls.Should().Be(0);
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("target")]
    [InlineData("binding")]
    [InlineData("native-cancel")]
    public async Task BrowserVoiceRevalidatesTheExactReviewAfterReadback(string boundary)
    {
        var f = await ReplyHostAsync();
        var launch = new BrowserLauncher();
        f.ViewModel.BindExternalBrowserWorkflow(BrowserWorkflow(launch));
        var live = true;
        var owner = new object();
        var target = BrowserFinalVoiceTarget(f, () => live);
        f.ViewModel.BindFinalExternalBrowserVoice(owner, () => [target]);
        await f.RaiseActivatedTranscriptAsync("Kora, review external browser", 1);
        if (boundary is "target") { live = false; }
        else if (boundary is "binding") { f.ViewModel.UnbindFinalExternalBrowserVoice(owner); }
        else { f.ViewModel.CancelExternalBrowserReview(); }
        await f.RaiseActivatedTranscriptAsync("Kora, confirm external browser", 1);
        launch.Calls.Should().Be(0);
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("target")]
    [InlineData("binding")]
    [InlineData("concurrent-confirm")]
    public async Task BrowserVoiceCannotConfirmDuringPlaybackOrAfterWithdrawalDuringPlayback(string boundary)
    {
        var f = await ReplyHostAsync();
        var launch = new BrowserLauncher();
        f.ViewModel.BindExternalBrowserWorkflow(BrowserWorkflow(launch));
        var live = true;
        var owner = new object();
        var target = BrowserFinalVoiceTarget(f, () => live);
        f.ViewModel.BindFinalExternalBrowserVoice(owner, () => [target]);
        var speech = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.TextToSpeech.SpeakStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        f.TextToSpeech.BeforeSpeak = () => f.TextToSpeech.SpeakGate = speech;
        var operation = f.RaiseActivatedTranscriptAsync("Kora, review external browser", 1);
        try
        {
            await f.TextToSpeech.SpeakStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
            if (boundary is "target") { live = false; }
            else if (boundary is "binding") { f.ViewModel.UnbindFinalExternalBrowserVoice(owner); }
            else { await f.RaiseActivatedTranscriptAsync("Kora, confirm external browser", 1); }
            launch.Calls.Should().Be(0);
        }
        finally { speech.TrySetResult(); await operation; }
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task BrowserVoiceUsesOnlyTheCurrentWebSnapshotAndDoesNotFetchAgain()
    {
        var f = WebFixture();
        f.VoiceConsent.Consent = true;
        f.Voice.Microphones = [new("mic", "Synthetic headset")];
        f.Voice.DefaultMicrophoneId = "mic";
        f.ViewModel.BindVoiceOwnershipGate(static () => true);
        await f.ViewModel.InitializeAsync();
        await f.RunAsync("get web page https://example.com/");
        var launch = new BrowserLauncher();
        f.ViewModel.BindExternalBrowserWorkflow(BrowserWorkflow(launch));
        ExternalBrowserReview? review = null;
        f.ViewModel.ExternalBrowserVoiceReviewRequested += (_, value) => review = value;
        await f.RaiseActivatedTranscriptAsync("Kora, review external browser", 1);
        review.Should().NotBeNull();
        f.TextToSpeech.SpokenText.Should().Be(review!.VoiceReadback);
        await f.RaiseActivatedTranscriptAsync("Kora, confirm external browser", 1);
        launch.Calls.Should().Be(1);
        f.ViewModel.Dispose();
    }

    [Fact]
    public void ExternalBrowserCompositionRejectsNullReplacementAndDisposedHost()
    {
        var fixture = new Fixture();
        var workflow = BrowserWorkflow(new());
        FluentActions.Invoking(() => fixture.ViewModel.BindExternalBrowserWorkflow(null!)).Should().Throw<ArgumentNullException>();
        fixture.ViewModel.BindExternalBrowserWorkflow(workflow);
        FluentActions.Invoking(() => fixture.ViewModel.BindExternalBrowserWorkflow(workflow)).Should().Throw<InvalidOperationException>();
        fixture.ViewModel.Dispose();
        FluentActions.Invoking(() => fixture.ViewModel.BindExternalBrowserWorkflow(workflow)).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public async Task ExternalBrowserRequiresCurrentExactSnapshotComposedWorkflowAndExplicitNativeConfirmation()
    {
        var fixture = WebFixture();
        var launch = new BrowserLauncher();
        using var request = BrowserRoot();
        var missing = new DetailContentReference(new(Guid.NewGuid()), 1);
        FluentActions.Invoking(() => fixture.ViewModel.PrepareExternalBrowser(missing)).Should().Throw<InvalidOperationException>();
        await FluentActions.Awaiting(() => fixture.ViewModel.ConfirmExternalBrowserAsync(Guid.NewGuid())).Should().ThrowAsync<InvalidOperationException>();
        await fixture.RunAsync("get web page https://example.com/");
        var reference = fixture.ViewModel.WebResultDetailsReference!.Value;
        FluentActions.Invoking(() => fixture.ViewModel.PrepareExternalBrowser(reference)).Should().Throw<InvalidOperationException>();
        fixture.ViewModel.BindExternalBrowserWorkflow(BrowserWorkflow(launch));
        FluentActions.Invoking(() => fixture.ViewModel.PrepareExternalBrowser(missing)).Should().Throw<InvalidOperationException>();
        var review = fixture.ViewModel.PrepareExternalBrowser(reference);
        var notComposed = new Fixture();
        notComposed.ViewModel.IsExternalBrowserReviewCurrent(review).Should().BeFalse();
        notComposed.ViewModel.Dispose();
        fixture.ViewModel.IsExternalBrowserReviewCurrent(review).Should().BeTrue();
        launch.Calls.Should().Be(0);
        (await fixture.ViewModel.ConfirmExternalBrowserAsync(review.Id)).Should().Be(ExternalBrowserLaunchOutcome.Accepted);
        (await fixture.ViewModel.ConfirmExternalBrowserAsync(review.Id)).Should().Be(ExternalBrowserLaunchOutcome.Denied);
        launch.Calls.Should().Be(1);
        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("source")]
    [InlineData("privacy")]
    [InlineData("owner")]
    [InlineData("call")]
    [InlineData("cancel")]
    [InlineData("dispose")]
    public async Task ExternalBrowserReviewCannotSurviveSourceOrAuthorityChanges(string closure)
    {
        var fixture = WebFixture();
        var launch = new BrowserLauncher();
        fixture.ViewModel.BindExternalBrowserWorkflow(BrowserWorkflow(launch));
        await fixture.RunAsync("get web page https://example.com/");
        using var request = BrowserRoot();
        var review = fixture.ViewModel.PrepareExternalBrowser(fixture.ViewModel.WebResultDetailsReference!.Value);
        switch (closure)
        {
            case "source": fixture.ViewModel.RetireWebResultDetails(); break;
            case "privacy": fixture.ViewModel.CloseForObservedPrivacyEvent("locked", true); await fixture.ViewModel.PrivacyClosureTask; break;
            case "owner": fixture.ViewModel.BindCallOwnershipGate(static () => false); break;
            case "call": fixture.CallState.SetState(Kora.Core.Communication.CallState.Active); await fixture.ViewModel.CallClosureTask; break;
            case "cancel": fixture.ViewModel.CancelExternalBrowserReview(); break;
            case "dispose": fixture.ViewModel.Dispose(); break;
        }
        fixture.ViewModel.IsExternalBrowserReviewCurrent(review).Should().BeFalse();
        (await fixture.ViewModel.ConfirmExternalBrowserAsync(review.Id)).Should().Be(ExternalBrowserLaunchOutcome.Denied);
        launch.Calls.Should().Be(0);
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task ExternalBrowserExitWaitsForNativeHandshakeWithoutClaimingBrowserQuiescence()
    {
        var fixture = WebFixture();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var launch = new BrowserLauncher { Release = release };
        fixture.ViewModel.BindExternalBrowserWorkflow(BrowserWorkflow(launch));
        await fixture.RunAsync("get web page https://example.com/");
        using var request = BrowserRoot();
        var review = fixture.ViewModel.PrepareExternalBrowser(fixture.ViewModel.WebResultDetailsReference!.Value);
        var confirmation = fixture.ViewModel.ConfirmExternalBrowserAsync(review.Id);
        await launch.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);
        var exit = fixture.ViewModel.ExitAsync();
        exit.IsCompleted.Should().BeFalse();
        release.SetResult();
        (await confirmation).Should().Be(ExternalBrowserLaunchOutcome.Unknown);
        await exit;
        launch.Calls.Should().Be(1);
        fixture.ViewModel.Dispose();
    }

    private static HostActivity BrowserRoot() => HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
        HostActivityLayer.Application, HostOperation.Request);
    private static ExternalBrowserWorkflow BrowserWorkflow(BrowserLauncher launch) =>
        new(launch, new BrowserNetwork(), new ViewModelWebAudit(), TimeProvider.System);

    private sealed class BrowserNetwork : IExternalBrowserNetworkPolicy
    {
        public ExternalBrowserNetworkAdmission Capture() => new(true, static () => true);
    }

    private sealed class BrowserLauncher : IExternalBrowserLauncher
    {
        public int Calls { get; private set; }
        public ExternalBrowserLaunchOutcome Result { get; init; } = ExternalBrowserLaunchOutcome.Accepted;
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource? Release { get; init; }
        public async Task<ExternalBrowserLaunchOutcome> LaunchAsync(ExternalBrowserDestination destination, Func<bool> admitted, CancellationToken cancellationToken)
        {
            admitted().Should().BeTrue();
            Calls++;
            Entered.SetResult();
            if (Release is not null) { await Release.Task; }
            return Result;
        }
    }
}
