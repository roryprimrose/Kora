using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Diagnostics;

using Microsoft.Extensions.Logging;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SelectedCancellationUsesOnlyCurrentNumberedSnapshotAndReadsNameWithoutContents(bool voice)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        await using var queue = new SelectedQueueHarness(f);
        SelectWorkConversation(f, queue.Store);
        var presenter = new QueuePreparationPresenter();
        model.BindQueueCancellationReview(presenter);
        await f.RunAsync("queue list selected");
        var spoken = new List<string>();
        f.TextToSpeech.BeforeSpeak = () => { if (f.TextToSpeech.SpokenText is { } text) { spoken.Add(text); } };
        const string input = "session queue cancellation review selected 1";
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + input, 1); }
        else { await f.RunAsync(input); }
        var command = presenter.Commands.Should().ContainSingle().Which;
        command.SessionId.Should().Be(queue.Store.Session.Authority.SessionId.Value);
        command.TaskIds.Should().Equal(queue.Entry.Request.TaskId.Value);
        command.SelectedNumbers.Should().BeEmpty();
        presenter.Decisions.Should().BeEmpty();
        if (voice)
        {
            spoken.Add(f.TextToSpeech.SpokenText!);
            spoken.Should().Contain(text => text.Contains("Selected conversation:", StringComparison.Ordinal));
            spoken.Should().OnlyContain(text => !text.Contains(queue.Entry.Request.TaskId.Value.ToString("D"), StringComparison.Ordinal)
                && !text.Contains(queue.Store.Session.Authority.SessionId.Value.ToString("D"), StringComparison.Ordinal));
        }
        else { spoken.Should().BeEmpty(); }
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("selection")]
    [InlineData("stale")]
    [InlineData("number")]
    [InlineData("readback")]
    [InlineData("speech")]
    public async Task SelectedCancellationRefusesWholePreparationWhenSnapshotOrReadbackIsUnavailable(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        await using var queue = new SelectedQueueHarness(f);
        var current = true;
        SelectWorkConversation(f, queue.Store, () => current);
        var presenter = new QueuePreparationPresenter();
        model.BindQueueCancellationReview(presenter);
        if (boundary is not "missing") { await f.RunAsync("queue list selected"); }
        if (boundary is "selection") { current = false; }
        if (boundary is "stale") { queue.Revision++; }
        if (boundary is "readback") { f.TextToSpeech.BeforeSpeak = () => queue.Revision++; }
        if (boundary is "speech") { model.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        await f.RaiseActivatedTranscriptAsync("Kora, session queue cancellation review selected " + (boundary is "number" ? "2" : "1"), 1);
        presenter.Commands.Should().BeEmpty();
        presenter.Decisions.Should().BeEmpty();
        model.ResponseTitle.Should().Be("Queue cancellation preparation unavailable.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SpokenDecisionRequiresCompletedReadbackAndASeparateExactConfirmation(bool confirm)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var presenter = new QueuePreparationPresenter { ReviewOrigin = RequestOrigin.ActivatedVoice };
        model.BindQueueCancellationReview(presenter);
        await f.RaiseActivatedTranscriptAsync("Kora, session queue cancellation confirm", 1);
        presenter.Decisions.Should().BeEmpty("a voice confirmation still requires a completed readback");
        model.ResponseTitle.Should().Be("Queue cancellation awaiting confirmation.");
        await f.RaiseActivatedTranscriptAsync("Kora, session queue cancellation " + (confirm ? "confirm" : "discard"), 2);
        presenter.Decisions.Should().Equal((confirm, RequestOrigin.ActivatedVoice));
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("revoked")]
    [InlineData("missing")]
    [InlineData("during-speech")]
    public async Task SpokenDecisionDoesNotReuseReadbackForChangedOrUnavailableReview(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var presenter = new QueuePreparationPresenter { ReviewOrigin = RequestOrigin.ActivatedVoice };
        model.BindQueueCancellationReview(presenter);
        await f.RaiseActivatedTranscriptAsync("Kora, session queue cancellation confirm", 1);
        if (boundary is "changed") { presenter.ReviewId = Guid.NewGuid(); }
        if (boundary is "revoked") { presenter.Current = false; }
        if (boundary is "missing") { presenter.MissingDecision = true; }
        if (boundary is "during-speech")
        {
            presenter.ReviewId = Guid.NewGuid();
            f.TextToSpeech.BeforeSpeak = () => presenter.Current = false;
        }
        await f.RaiseActivatedTranscriptAsync("Kora, session queue cancellation confirm", 2);
        presenter.Decisions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("session queue cancellation confirm", true)]
    [InlineData("session queue cancellation discard", false)]
    [InlineData("yes", null)]
    public async Task AutomaticQueueReviewAcceptsOnlyAnExactSeparateReply(string reply, bool? choice)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var presenter = new QueuePreparationPresenter();
        model.BindQueueCancellationReview(presenter);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        await f.RaiseActivatedTranscriptAsync("Kora, " + QueuePreparationInput, 1);
        if (choice is { } confirm) { presenter.Decisions.Should().Equal([(confirm, RequestOrigin.ActivatedVoice)],
            model.ResponseTitle + " " + model.ResponseBody + " " + model.Transcript); }
        else { presenter.Decisions.Should().BeEmpty(); }
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SpokenDecisionAnswersClickPreparedBackgroundSessionWithoutReplacingIt(bool confirm)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var presenter = new QueuePreparationPresenter();
        var review = presenter.ReviewId;
        model.BindQueueCancellationReview(presenter);
        await f.RaiseActivatedTranscriptAsync("Kora, session queue cancellation confirm", 1);
        presenter.Decisions.Should().BeEmpty();
        presenter.Commands.Should().BeEmpty();
        presenter.ReviewId.Should().Be(review);
        presenter.Current.Should().BeTrue();
        f.TextToSpeech.SpokenText.Should().Contain("Conversation: Trip. Cancel 2 waiting messages")
            .And.NotContain(presenter.SessionId.Value.ToString("D"));
        await f.RaiseActivatedTranscriptAsync("Kora, session queue cancellation " + (confirm ? "confirm" : "discard"), 2);
        presenter.Decisions.Should().Equal((confirm, RequestOrigin.ActivatedVoice));
        presenter.AnswerSessions.Should().Equal(presenter.SessionId);
        presenter.ReviewOrigin.Should().Be(RequestOrigin.LocalUi);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TypedDecisionKeepsTheNativeInputChannel(bool confirm)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var presenter = new QueuePreparationPresenter { ReviewOrigin = RequestOrigin.ActivatedVoice };
        model.BindQueueCancellationReview(presenter);
        await f.RunAsync("session queue cancellation " + (confirm ? "confirm" : "discard"));
        presenter.Decisions.Should().Equal((confirm, RequestOrigin.LocalUi));
        f.TextToSpeech.SpeakCalls.Should().Be(0);
    }

    [Fact]
    public async Task SpokenDecisionReadsExpiredReviewAgainInsteadOfTreatingTheCommandAsConfirmation()
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var presenter = new QueuePreparationPresenter { ReviewOrigin = RequestOrigin.ActivatedVoice };
        var clock = new QueueReadbackClock();
        model.BindQueueCancellationReview(presenter, clock);
        await f.RaiseActivatedTranscriptAsync("Kora, session queue cancellation confirm", 1);
        clock.Now += TimeSpan.FromMinutes(2);
        await f.RaiseActivatedTranscriptAsync("Kora, session queue cancellation confirm", 2);
        presenter.Decisions.Should().BeEmpty();
        model.ResponseTitle.Should().Be("Queue cancellation awaiting confirmation.");
        await f.RaiseActivatedTranscriptAsync("Kora, session queue cancellation confirm", 3);
        presenter.Decisions.Should().Equal((true, RequestOrigin.ActivatedVoice));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task QueueAnswerFailureRecordsTruthfulTerminalOutcomeWithoutClaimingCancellation(bool cancelled)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var presenter = new QueuePreparationPresenter
        {
            AnswerFailure = cancelled ? new OperationCanceledException("private") : new IOException("private"),
        };
        var stopped = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = stopped.Add,
        };
        ActivitySource.AddActivityListener(listener);
        model.BindQueueCancellationReview(presenter);
        await f.RunAsync("session queue cancellation confirm");
        presenter.Decisions.Should().BeEmpty();
        model.ResponseTitle.Should().Be("Queue cancellation preparation unavailable.");
        stopped.Should().Contain(activity => Equals(activity.GetTagItem("kora.session.id"), presenter.SessionId.Value)
            && Equals(activity.GetTagItem("kora.outcome"),
                (cancelled ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed).ToString()));
    }

    [Fact]
    public async Task QueueDecisionDoesNotClaimSuccessWhenNativeExecutionIsUnconfirmed()
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var presenter = new QueuePreparationPresenter { Completed = false };
        model.BindQueueCancellationReview(presenter);
        await f.RunAsync("session queue cancellation confirm");
        presenter.Decisions.Should().ContainSingle();
        model.ResponseTitle.Should().Be("Queue cancellation unconfirmed.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task VoicePreparationRefusesAReviewLostBeforeOrAtReadbackCompletion(bool beforeReadback)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var presenter = new QueuePreparationPresenter { MissingDecision = beforeReadback };
        model.BindQueueCancellationReview(presenter);
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(MainViewModel.IsSpeaking) && !model.IsSpeaking) { presenter.Current = false; }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, " + QueuePreparationInput, 1);
        presenter.Decisions.Should().BeEmpty();
        model.ResponseTitle.Should().Be("Queue cancellation preparation unavailable.");
    }

    private sealed class QueueReadbackClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2026, 12, 4, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task QueuePreparationCannotPublishIntoAReplacementNativeBindingAfterDisplay()
    {
        var f = await Fixture.CreateInitializedAsync();
        var presenter = new QueuePreparationPresenter
        {
            BeforeReturn = () =>
            {
                f.ViewModel.BindQueueCancellationReview(null);
                return Task.CompletedTask;
            },
        };
        f.ViewModel.BindQueueCancellationReview(presenter);
        var title = f.ViewModel.ResponseTitle;
        await f.RunAsync(QueuePreparationInput);
        presenter.Commands.Should().ContainSingle();
        presenter.LastAdmission.Should().BeFalse();
        f.ViewModel.ResponseTitle.Should().Be(title);
        f.HostStore.Records.Should().BeEmpty();
        f.TextToSpeech.SpeakCalls.Should().Be(0);
    }

    [Fact]
    public async Task QueuePreparationFailureLogUsesGeneratedStructuredEventAndLiveHostCorrelation()
    {
        var log = new QueuePreparationLog();
        var f = new Fixture(logger: log);
        await f.ViewModel.InitializeAsync();
        var stopped = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = stopped.Add,
        };
        ActivitySource.AddActivityListener(listener);
        log.Entries.Clear();
        f.ViewModel.BindQueueCancellationReview(new QueuePreparationPresenter
            { BeforeReturn = () => throw new IOException("private source") });
        await f.RunAsync(QueuePreparationInput);
        var failure = log.Entries.Single(entry => entry.Event.Id == 118);
        failure.Event.Name.Should().Be("QueueCancellationPreparationFailed");
        failure.Fields["FailureKind"].Should().Be("IOException");
        failure.Fields["{OriginalFormat}"].Should().Be("Queue cancellation preparation failed with {FailureKind}; request a fresh exact native review.");
        failure.Trace.Should().NotBe(default(ActivityTraceId));
        failure.Request.Should().NotBeNull();
        stopped.Should().Contain(activity => activity.TraceId == failure.Trace && activity.Duration > TimeSpan.Zero
            && activity.Status == ActivityStatusCode.Error
            && Equals(activity.GetTagItem("kora.outcome"), HostOperationOutcome.Failed.ToString()));
        failure.Fields.Values.Should().NotContain("private source");
    }

    private const string QueuePreparationInput = "session queue cancellation review 12345678-1234-1234-abcd-123456789012 23456789-1234-1234-abcd-123456789012";
    private static readonly SessionQueueCancellationReviewCommand QueuePreparationCommand =
        SessionQueueCancellationReviewCommand.Parse(QueuePreparationInput, "Kora")!;

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task QueuePreparationRoutesOnlyToExactNativePresenterWithoutModelOrWrites(bool voice, bool displayed)
    {
        var f = await ReplyHostAsync();
        var presenter = new QueuePreparationPresenter { Displayed = displayed };
        f.ViewModel.BindQueueCancellationReview(presenter);
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + QueuePreparationInput, 1); }
        else { await f.RunAsync(QueuePreparationInput); }
        presenter.Commands.Should().ContainSingle().Which.Should().BeEquivalentTo(QueuePreparationCommand);
        presenter.Origins.Should().Equal(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        presenter.LastAdmission.Should().BeTrue();
        f.ViewModel.ResponseTitle.Should().Be(displayed && voice ? "Queue cancellation awaiting confirmation."
            : displayed ? "Queue cancellation review prepared." : "Queue cancellation review not opened.");
        f.ViewModel.ResponseBody.Should().NotContain(QueuePreparationCommand.SessionId.ToString("D"));

        f.HostStore.Records.Should().BeEmpty();
        if (voice && displayed) { f.TextToSpeech.SpokenText.Should().Contain("Nothing has been cancelled yet"); }
        else { f.TextToSpeech.SpokenText.Should().BeNull(); }
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("help")]
    [InlineData("unbound")]
    [InlineData("unprefixed")]
    [InlineData("protected")]
    public async Task QueuePreparationIsReservedAndExplicitlyUnavailableWithoutFallback(string mode)
    {
        var f = await Fixture.CreateInitializedAsync();
        var presenter = new QueuePreparationPresenter();
        if (mode is not "unbound") { f.ViewModel.BindQueueCancellationReview(presenter); }
        if (mode is "protected")
        {
            f.CallState.SetState(CallState.Active);
            await f.Dispatcher.LastInvocation;
        }
        var input = mode switch
        {
            "invalid" => "session queue cancellation confirm current all",
            "help" => "session queue cancellation help",
            _ => QueuePreparationInput,
        };
        await f.RaiseActivatedTranscriptAsync((mode is "unprefixed" ? "" : "Kora, ") + input, 1);
        presenter.Commands.Should().BeEmpty();

        f.ViewModel.ResponseTitle.Should().Contain(mode switch
        {
            "invalid" => "not accepted", "help" => "help", "unbound" => "unavailable", _ => "denied",
        });
    }

    [Theory]
    [InlineData(SecurityAuditInitiator.ModelSuggestion)]
    [InlineData(SecurityAuditInitiator.LocalUser)]
    [InlineData(SecurityAuditInitiator.VoiceCommand)]
    public async Task QueuePreparationRequiresOriginalEnabledInput(SecurityAuditInitiator initiator)
    {
        var f = await Fixture.CreateInitializedAsync();
        var presenter = new QueuePreparationPresenter();
        f.ViewModel.BindQueueCancellationReview(presenter);
        await f.ViewModel.ExecuteQueueCancellationPreparationAsync(QueuePreparationCommand, initiator, true);
        presenter.Commands.Should().HaveCount(initiator == SecurityAuditInitiator.LocalUser ? 1 : 0);
    }

    [Theory]
    [InlineData("io")]
    [InlineData("access")]
    [InlineData("cancel")]
    [InlineData("argument")]
    [InlineData("invalid")]
    [InlineData("unexpected")]
    [InlineData("revoked")]
    public async Task QueuePreparationFailureIsExplicitAndDoesNotLeakPrivateDetails(string failure)
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.BindQueueCancellationReview(new QueuePreparationPresenter
        {
            BeforeReturn = () =>
            {
                if (failure is "revoked") { f.ViewModel.BindQueueCancellationReview(null); }
                throw failure switch
                {
                    "io" or "revoked" => new IOException("private inventory"),
                    "access" => new UnauthorizedAccessException("private inventory"),
                    "cancel" => new OperationCanceledException("private inventory"),
                    "argument" => new ArgumentException("private inventory"),
                    "invalid" => new InvalidOperationException("private inventory"),
                    _ => new NotSupportedException("programming error"),
                };
            },
        });
        var act = () => f.RunAsync(QueuePreparationInput);
        if (failure is "unexpected") { await act.Should().ThrowAsync<NotSupportedException>(); }
        else
        {
            await act();
            if (failure is "revoked") { f.ViewModel.ResponseTitle.Should().NotBe("Queue cancellation preparation unavailable."); }
            else { f.ViewModel.ResponseTitle.Should().Be("Queue cancellation preparation unavailable."); }
            f.ViewModel.ResponseBody.Should().NotContain("private inventory");
        }
    }

    [Fact]
    public async Task DisposedPreparationCannotOpenAndBusyExplicitHelpRemainsDiscoverable()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.Probe.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var busy = f.ViewModel.DetectMicrophonesAsync();
        f.ViewModel.CommandText = QueuePreparationInput;
        f.ViewModel.RunTypedCommand.CanExecute(null).Should().BeTrue();
        f.Probe.Gate.SetResult();
        await busy;
        await f.RunAsync("help");
        f.ViewModel.ResponseBody.Should().Contain("open documentation").And.Contain("choose Commands")
            .And.NotContain(SessionQueueCancellationReviewCommand.Syntax);
        f.ViewModel.Dispose();
        await f.ViewModel.ExecuteQueueCancellationPreparationAsync(QueuePreparationCommand, SecurityAuditInitiator.TypedCommand, false);
    }

    private sealed class QueuePreparationPresenter : ISessionQueueCancellationReviewPresenter
    {
        internal Guid ReviewId { get; set; } = Guid.NewGuid();
        internal bool Current { get; set; } = true;
        internal bool MissingDecision { get; set; }
        internal bool Completed { get; init; } = true;
        internal Exception? AnswerFailure { get; init; }
        internal RequestOrigin ReviewOrigin { get; set; } = RequestOrigin.LocalUi;
        internal HostId<SessionIdentity> SessionId { get; } = new(Guid.NewGuid());
        internal List<HostId<SessionIdentity>> AnswerSessions { get; } = [];
        internal List<(bool Confirm, RequestOrigin Origin)> Decisions { get; } = [];
        public ISessionQueueCancellationReviewPresenter.QueueCancellationDecision? CaptureQueueCancellationDecision(RequestOrigin origin) =>
            MissingDecision ? null : new(ReviewId,
                "Conversation: Trip. Cancel 2 waiting messages? Nothing has been cancelled yet. Message text will not be spoken.",
                () => Current, (confirm, origin, admitted, token) =>
                {
                    if (!admitted()) { throw new OperationCanceledException(); }
                    if (AnswerFailure is { } failure) { throw failure; }
                    AnswerSessions.Add(HostActivity.RequireCurrent().Request.SessionId);
                    Decisions.Add((confirm, origin));
                    Current = false;
                    return Task.FromResult(Completed);
                }) { SessionId = SessionId, ReviewOrigin = ReviewOrigin, Revision = 1 };
        internal List<SessionQueueCancellationReviewCommand> Commands { get; } = [];
        internal List<RequestOrigin> Origins { get; } = [];
        internal bool Displayed { get; init; } = true;
        internal bool LastAdmission { get; private set; }
        internal Func<Task>? BeforeReturn { get; init; }
        public async Task<bool> PrepareQueueCancellationAsync(SessionQueueCancellationReviewCommand command, RequestOrigin origin,
            Func<bool> admitted, CancellationToken token)
        {
            Commands.Add(command);
            Origins.Add(origin);
            ReviewOrigin = origin;
            if (BeforeReturn is not null) { await BeforeReturn(); }
            LastAdmission = admitted();
            return Displayed;
        }
    }

    private sealed class QueuePreparationLog : ILogger<MainViewModel>
    {
        internal List<(EventId Event, Dictionary<string, object?> Fields, ActivityTraceId Trace, HostRequest? Request)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (state is IEnumerable<KeyValuePair<string, object?>> fields)
            {
                var entry = (eventId, fields.ToDictionary(StringComparer.Ordinal), Activity.Current?.TraceId ?? default, HostActivity.Current?.Request);
                lock (Entries) { Entries.Add(entry); }
            }
        }
    }
}
