using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Voice;
using Kora.Application.Configuration;
using Kora.Application.ViewModels;
using System.Reflection;

using SessionReviewDecision = Kora.Application.Hosting.ISessionDispositionReviewPresenter.SessionReviewDecision;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private static readonly SessionDispositionReviewCommand DispositionTarget = new(
        Guid.Parse("12345678-1234-1234-abcd-123456789012"), 7, 3);
    private const string DispositionInput = "review session disposition 12345678-1234-1234-abcd-123456789012 7 3";

    private static SessionWorkspaceEntry SelectedDispositionRow(bool unnamed = false) => new(
        new(new(DispositionTarget.SessionId), new(DispositionTarget.Generation), true),
        unnamed ? null : new(new(DispositionTarget.SessionId), new(DispositionTarget.MetadataRevision), new("Project conversation")));

    [Fact]
    public async Task SelectedConfirmationReportsCompletedDeletionWhenItsCommittedEffectRetiresTheRow()
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var current = true;
        model.BindEvidenceVoiceSelection(() => new(SelectedDispositionRow(), () => current));
        model.BindSessionDispositionReview(new DispositionPresenter
        {
            Decision = new("Complete inventory and scope.", static () => true, (_, admitted, _) =>
            {
                admitted().Should().BeTrue();
                current = false;
                return Task.FromResult(true);
            }),
        });
        await f.RaiseActivatedTranscriptAsync("Kora, confirm session disposition selected", 1);
        model.ResponseTitle.Should().Be("Session disposition confirmed.");
    }

    [Theory]
    [InlineData("disposition", true)]
    [InlineData("stop-and-delete", true)]
    [InlineData("retention-apply", true)]
    [InlineData("disposition", false)]
    public async Task SelectedReviewReadsNameBeforeOpeningExactPreviewAndSeparateConfirmationKeepsChannel(string operation, bool voice)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var target = SelectedDispositionRow();
        model.BindEvidenceVoiceSelection(() => new(target, static () => true));
        var executed = 0;
        var presenter = new DispositionPresenter
        {
            BeforeReturn = () =>
            {
                if (voice) { f.TextToSpeech.SpokenText.Should().Be("Selected conversation: Project conversation."); }
                return Task.CompletedTask;
            },
            Decision = new("Complete inventory and scope.", static () => true, (origin, admitted, _) =>
            {
                origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                admitted().Should().BeTrue();
                executed++;
                return Task.FromResult(true);
            }),
        };
        model.BindSessionDispositionReview(presenter);
        async Task Run(string verb, int generation)
        {
            var input = verb + " session " + operation + " selected";
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + input, generation); }
            else { await f.RunAsync(input); }
        }
        await Run("review", 1);
        var expected = DispositionTarget with
        {
            StopRunningWork = operation is "stop-and-delete", ApplyRetention = operation is "retention-apply",
        };
        presenter.Commands.Concat(presenter.RetentionCommands).Should().Equal(expected);
        presenter.Origins.Should().Equal(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        executed.Should().Be(0);
        await Run("confirm", 2);
        presenter.ConfirmationCommands.Should().Equal(expected with { Confirm = true });
        executed.Should().Be(1);
        if (voice) { f.TextToSpeech.SpokenText.Should().Be("Complete inventory and scope."); }
        else { f.TextToSpeech.SpokenText.Should().BeNull(); }
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("unbound")]
    [InlineData("missing")]
    [InlineData("stale")]
    [InlineData("speech")]
    [InlineData("changed-during-speech")]
    [InlineData("rebound-during-speech")]
    public async Task SelectedReviewRefusesMissingStaleOrUnspokenTargetWithoutOpeningPreview(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var current = boundary is not "stale";
        if (boundary is not "unbound")
        {
            model.BindEvidenceVoiceSelection(() => boundary is "missing" ? null : new(SelectedDispositionRow(), () => current));
        }
        if (boundary is "speech") { model.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "changed-during-speech") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        if (boundary is "rebound-during-speech") { f.TextToSpeech.BeforeSpeak = () => model.BindEvidenceVoiceSelection(null); }
        var presenter = new DispositionPresenter();
        model.BindSessionDispositionReview(presenter);
        await f.RaiseActivatedTranscriptAsync("Kora, review session disposition selected", 1);
        presenter.Commands.Should().BeEmpty();
        presenter.ConfirmationCommands.Should().BeEmpty();
        model.ResponseTitle.Should().NotBe("Session disposition preview opened.");
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("disposition")]
    [InlineData("stop-and-delete")]
    [InlineData("retention-apply")]
    public async Task SelectedConfirmationNeverSubstitutesAnotherTargetForOpenPreview(string operation)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        model.BindEvidenceVoiceSelection(() => new(SelectedDispositionRow(unnamed: true), static () => true));
        var presenter = new DispositionPresenter();
        model.BindSessionDispositionReview(presenter);
        await f.RaiseActivatedTranscriptAsync("Kora, confirm session " + operation + " selected", 1);
        presenter.ConfirmationCommands.Should().Equal(DispositionTarget with
        {
            MetadataRevision = 0, Confirm = true, StopRunningWork = operation is "stop-and-delete",
            ApplyRetention = operation is "retention-apply",
        });
        model.ResponseTitle.Should().EndWith("review unavailable.");
        presenter.Commands.Should().BeEmpty();
        presenter.RetentionCommands.Should().BeEmpty();
        f.TextToSpeech.SpokenText.Should().Be("Selected conversation: Unnamed conversation.");
    }

    [Theory]
    [InlineData("disposition")]
    [InlineData("stop-and-delete")]
    [InlineData("retention-apply")]
    public async Task AutomaticSelectedReplyUsesSelectedPhraseAndRevalidatesItsCapture(string operation)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var executed = false;
        model.BindEvidenceVoiceSelection(() => new(SelectedDispositionRow(), static () => true));
        var presenter = new DispositionPresenter
        {
            Decision = new("Complete inventory and scope.", static () => true, (origin, admitted, _) =>
            {
                origin.Should().Be(RequestOrigin.ActivatedVoice);
                admitted().Should().BeTrue();
                executed = true;
                return Task.FromResult(true);
            }),
        };
        model.BindSessionDispositionReview(presenter);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = "confirm session " + operation + " selected";
        await f.RaiseActivatedTranscriptAsync("Kora, review session " + operation + " selected", 1);
        executed.Should().BeTrue();
        f.Voice.StartCalls.Should().Be(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetentionApplyReviewDispatchesOnlyTheExactPresenterAndKeepsOriginalChannel(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        var presenter = new DispositionPresenter();
        f.ViewModel.BindSessionDispositionReview(presenter);
        var input = DispositionInput.Replace("disposition", "retention-apply", StringComparison.Ordinal);
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + input, 1); }
        else { await f.RunAsync(input); }
        presenter.RetentionCommands.Should().ContainSingle().Which.Should().Be(DispositionTarget with { ApplyRetention = true });
        presenter.Commands.Should().BeEmpty();
        presenter.Origins.Should().Equal(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        f.ViewModel.ResponseTitle.Should().Be("Retention apply-now preview opened.");
        f.HostStore.Records.Should().BeEmpty();
        f.TextToSpeech.SpokenText.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetentionApplyConfirmationConsumesReadbackOnlyOnVoiceBeforeExecuting(bool voice)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var completed = false;
        var executed = 0;
        var presenter = new DispositionPresenter
        {
            Decision = new("Conversation ID. DeadlinesOnly. Archive and delete dates, cutoff and expiry.",
                static () => true, (origin, admitted, _) =>
                {
                    origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                    completed.Should().Be(voice);
                    admitted().Should().BeTrue();
                    executed++;
                    return Task.FromResult(true);
                }) { ReadbackCompleted = () => completed = true },
        };
        model.BindSessionDispositionReview(presenter);
        var input = DispositionInput.Replace("review session disposition", "confirm session retention-apply", StringComparison.Ordinal);
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + input, 1); }
        else { await f.RunAsync(input); }
        executed.Should().Be(1);
        model.ResponseTitle.Should().Be("Retention apply-now confirmed.");
        presenter.Commands.Should().BeEmpty();
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("output")]
    [InlineData("stale")]
    [InlineData("protected")]
    [InlineData("unprefixed")]
    [InlineData("unbound")]
    public async Task RetentionApplyRefusalNeverConsumesReadbackOrExecutes(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var current = true;
        var presenter = new DispositionPresenter
        {
            Decision = new("Complete retention preview.", () => current,
                (_, _, _) => throw new InvalidOperationException("Refused review must not execute."))
            { ReadbackCompleted = () => throw new InvalidOperationException("Refused speech must not be consumed.") },
        };
        if (boundary is not "unbound") { model.BindSessionDispositionReview(presenter); }
        if (boundary is "output") { model.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "protected") { f.CallState.SetState(CallState.Active); }
        if (boundary is "stale") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        var input = DispositionInput.Replace("review session disposition", "confirm session retention-apply", StringComparison.Ordinal);
        await f.RaiseActivatedTranscriptAsync((boundary is "unprefixed" ? "" : "Kora, ") + input, 1);
        model.ResponseTitle.Should().NotBe("Retention apply-now confirmed.");
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutomaticRetentionApplyReplyKeepsOneReadbackAndSeparateExactConsent(bool cancel)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var readbacks = 0;
        var executions = 0;
        var presenter = new DispositionPresenter
        {
            Decision = new("Exact retention preview. DeadlinesOnly. Old and new dates, cutoff, expiry.",
                static () => true, (origin, admitted, _) =>
                {
                    origin.Should().Be(RequestOrigin.ActivatedVoice);
                    admitted().Should().BeTrue();
                    readbacks.Should().Be(1);
                    f.Voice.IsCaptureQuiescent.Should().BeTrue();
                    executions++;
                    return Task.FromResult(true);
                }) { ReadbackCompleted = () => readbacks++ },
        };
        model.BindSessionDispositionReview(presenter);
        var input = DispositionInput.Replace("disposition", "retention-apply", StringComparison.Ordinal);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = (cancel ? "cancel " : "confirm ") + input["review ".Length..];
        await f.RaiseActivatedTranscriptAsync("Kora, " + input, 1);
        executions.Should().Be(cancel ? 0 : 1);
        readbacks.Should().Be(1);
        f.Voice.StartCalls.Should().Be(2);
    }

    [Fact]
    public async Task LegacyPresenterDoesNotPretendToSupportRetentionApply()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.BindSessionDispositionReview(new LegacyRetentionPresenter());
        await f.RunAsync(DispositionInput.Replace("disposition", "retention-apply", StringComparison.Ordinal));
        f.ViewModel.ResponseTitle.Should().Be("Retention apply-now preview not opened.");
        await f.RunAsync(DispositionInput.Replace("review session disposition", "confirm session retention-apply", StringComparison.Ordinal));
        f.ViewModel.ResponseTitle.Should().Be("Retention apply-now review unavailable.");
    }

    private sealed class LegacyRetentionPresenter : ISessionDispositionReviewPresenter
    {
        public Task<bool> ReviewDispositionAsync(SessionDispositionReviewCommand command, RequestOrigin origin,
            Func<bool> admitted, CancellationToken token) => throw new InvalidOperationException("Retention cannot use disposition.");
    }

    [Fact]
    public void RetentionApplyIsDisjointFromTheActualFixedPhraseInventoryIncludingExceptionReports()
    {
        var phrases = typeof(SessionCommand).Assembly.GetTypes().Concat(typeof(MainViewModel).Assembly.GetTypes())
            .Select(type => type.GetProperty("FixedPhrases", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(property => property is not null && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .SelectMany(property => (IEnumerable<string>)property!.GetValue(null)!).ToArray();
        phrases.Should().Contain(Kora.Application.Diagnostics.ExceptionReportVoiceCommand.FixedPhrases);
        foreach (var phrase in phrases)
        {
            SessionDispositionReviewCommand.Parse(phrase, "Kora").Should().BeNull(phrase);
            foreach (var prefix in new[] { "review session retention-apply", "confirm session retention-apply" })
            {
                phrase.StartsWith(prefix, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
                prefix.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
            }
        }
        foreach (var input in ModelSelectionCommand.FixedPhrases.Concat(ModelChangeCommand.FixedPhrases))
        { SessionDispositionReviewCommand.Parse(input, "Kora").Should().BeNull(input); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompoundReviewKeepsOriginalTypedOrCurrentNameVoiceOriginWithoutModelFallback(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        var presenter = new DispositionPresenter();
        f.ViewModel.BindSessionDispositionReview(presenter);
        const string input = "review session stop-and-delete 12345678-1234-1234-abcd-123456789012 7 3";
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + input, 1); }
        else { await f.RunAsync(input); }
        presenter.Commands.Should().ContainSingle().Which.Should().Be(DispositionTarget with { StopRunningWork = true });
        presenter.Origins.Should().ContainSingle().Which.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);

        f.HostStore.Records.Should().BeEmpty();
        f.TextToSpeech.SpokenText.Should().BeNull();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task ExactDispositionReviewUsesOnlyBoundNativePresenterAndNeverModelOrSpeech(bool voice, bool displayed)
    {
        var f = await Fixture.CreateInitializedAsync();
        var presenter = new DispositionPresenter { Displayed = displayed };
        f.ViewModel.BindSessionDispositionReview(presenter);
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + DispositionInput, 1); }
        else { await f.RunAsync(DispositionInput); }
        presenter.Commands.Should().ContainSingle().Which.Should().Be(DispositionTarget);
        presenter.Origins.Should().ContainSingle().Which.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        f.ViewModel.ResponseTitle.Should().Be(displayed ? "Session disposition preview opened." : "Session disposition preview not opened.");
        f.ViewModel.ResponseBody.Should().Contain("separate deliberate native action").And.NotContain(DispositionTarget.SessionId.ToString("D"));

        f.HostStore.Records.Should().BeEmpty();
        f.TextToSpeech.SpokenText.Should().BeNull();
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("unprefixed")]
    [InlineData("protected")]
    [InlineData("unbound")]
    public async Task UnadmittedDispositionInputIsReservedBeforeModelAndNeverFallsBack(string mode)
    {
        var f = await Fixture.CreateInitializedAsync();
        var presenter = new DispositionPresenter();
        if (mode is not "unbound") { f.ViewModel.BindSessionDispositionReview(presenter); }
        if (mode is "protected")
        {
            f.CallState.SetState(CallState.Active);
            await f.Dispatcher.LastInvocation;
        }
        var input = mode switch
        {
            "invalid" => "review session disposition selected 1 0",
            _ => DispositionInput,
        };
        await f.RaiseActivatedTranscriptAsync((mode is "unprefixed" ? "" : "Kora, ") + input, 1);
        presenter.Commands.Should().BeEmpty();

        f.HostStore.Records.Should().BeEmpty();
        f.ViewModel.ResponseTitle.Should().Contain(mode is "unbound" ? "unavailable" : mode is "invalid" ? "not accepted" : "denied");
    }

    [Theory]
    [InlineData(SecurityAuditInitiator.ModelSuggestion)]
    [InlineData(SecurityAuditInitiator.LocalUser)]
    [InlineData(SecurityAuditInitiator.VoiceCommand)]
    public async Task DispositionEntryRequiresOriginalEnabledChannel(SecurityAuditInitiator initiator)
    {
        var f = await Fixture.CreateInitializedAsync();
        var presenter = new DispositionPresenter();
        f.ViewModel.BindSessionDispositionReview(presenter);
        await f.ViewModel.ExecuteSessionDispositionReviewAsync(DispositionTarget, initiator, true);
        presenter.Commands.Should().HaveCount(initiator == SecurityAuditInitiator.LocalUser ? 1 : 0);
    }

    [Theory]
    [InlineData("io")]
    [InlineData("access")]
    [InlineData("cancel")]
    [InlineData("argument")]
    [InlineData("invalid")]
    [InlineData("unexpected")]
    public async Task DispositionPresenterFailureIsExplicitAndPrivateDetailsNeverReachOutput(string failure)
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.BindSessionDispositionReview(new DispositionPresenter
        {
            Failure = failure switch
            {
                "io" => new IOException("private inventory"),
                "access" => new UnauthorizedAccessException("private inventory"),
                "cancel" => new OperationCanceledException("private inventory"),
                "argument" => new ArgumentException("private inventory"),
                "invalid" => new InvalidOperationException("private inventory"),
                _ => new NotSupportedException("programming error"),
            },
        });
        var act = () => f.RunAsync(DispositionInput);
        if (failure is "unexpected") { await act.Should().ThrowAsync<NotSupportedException>(); }
        else
        {
            await act();
            f.ViewModel.ResponseTitle.Should().Be("Session disposition review unavailable.");
            f.ViewModel.ResponseBody.Should().NotContain("private inventory");
        }

    }

    [Fact]
    public async Task DisposedDispositionEntryDoesNotOpenOrPublish()
    {
        var f = await Fixture.CreateInitializedAsync();
        var presenter = new DispositionPresenter();
        f.ViewModel.BindSessionDispositionReview(presenter);
        f.ViewModel.Dispose();
        await f.ViewModel.ExecuteSessionDispositionReviewAsync(DispositionTarget, SecurityAuditInitiator.TypedCommand, false);
        presenter.Commands.Should().BeEmpty();
    }

    [Fact]
    public async Task RevokedDispositionFailureDoesNotPublishAfterPresenterReplacement()
    {
        var f = await Fixture.CreateInitializedAsync();
        var presenter = new DispositionPresenter
        {
            BeforeReturn = () =>
            {
                f.ViewModel.BindSessionDispositionReview(null);
                throw new IOException("private inventory must not escape");
            },
        };
        f.ViewModel.BindSessionDispositionReview(presenter);
        await f.RunAsync(DispositionInput);
        f.ViewModel.ResponseTitle.Should().NotBe("Session disposition review unavailable.");
        f.ViewModel.ResponseBody.Should().NotContain("private inventory");
    }

    [Fact]
    public async Task QueuedDispositionLaunchRevalidatesBeforeNativeDispatch()
    {
        var f = await Fixture.CreateInitializedAsync();
        var presenter = new DispositionPresenter();
        f.ViewModel.BindSessionDispositionReview(presenter);
        f.Dispatcher.BeforeInvoke = () => f.ViewModel.BindSessionDispositionReview(null);
        await f.ViewModel.ExecuteSessionDispositionReviewAsync(DispositionTarget, SecurityAuditInitiator.TypedCommand, false);
        presenter.Commands.Should().BeEmpty();
    }

    [Fact]
    public async Task NewOriginalInputRetiresAnInFlightDispositionLaunchWithoutOverwritingTheNewResponse()
    {
        var f = await Fixture.CreateInitializedAsync();
        var presenter = new DispositionPresenter
        {
            BeforeReturn = () => f.RunAsync("help"),
        };
        f.ViewModel.BindSessionDispositionReview(presenter);
        await f.ViewModel.ExecuteSessionDispositionReviewAsync(DispositionTarget, SecurityAuditInitiator.TypedCommand, false);
        presenter.LastAdmission.Should().BeFalse();
        f.ViewModel.ResponseTitle.Should().Be("Built-in commands are ready.");
    }

    [Theory]
    [InlineData("name")]
    [InlineData("consent")]
    public async Task OriginalActivatedDispositionReviewCannotSurviveNameOrConsentChange(string change)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.RaiseActivatedTranscriptAsync("Kora, session help", 1);
        var presenter = new DispositionPresenter
        {
            BeforeReturn = async () =>
            {
                if (change is "name")
                {
                    f.ViewModel.AssistantNameInput = "Nova";
                    await f.ViewModel.ApplyAssistantNameCommand.ExecuteAsync();
                }
                else { await f.ViewModel.SetVoiceConsentAsync(false); }
            },
        };
        f.ViewModel.BindSessionDispositionReview(presenter);
        await f.ViewModel.ExecuteSessionDispositionReviewAsync(DispositionTarget, SecurityAuditInitiator.VoiceCommand, true);
        presenter.Origins.Should().ContainSingle().Which.Should().Be(RequestOrigin.ActivatedVoice);
        presenter.LastAdmission.Should().BeFalse();
        f.ViewModel.ResponseTitle.Should().NotBe("Session disposition preview opened.");

    }

    [Fact]
    public async Task BusyDispositionReviewRemainsAvailableWithoutTakingOverOtherWorkAndHelpPointsToFullCommands()
    {
        var f = await Fixture.CreateInitializedAsync();
        var presenter = new DispositionPresenter();
        f.ViewModel.BindSessionDispositionReview(presenter);
        f.Probe.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var busy = f.ViewModel.DetectMicrophonesAsync();
        f.ViewModel.CommandText = DispositionInput;
        f.ViewModel.RunTypedCommand.CanExecute(null).Should().BeTrue();
        await f.RunAsync(DispositionInput);
        presenter.Commands.Should().ContainSingle();
        f.Probe.Gate.SetResult();
        await busy;
        await f.RunAsync("help");
        f.ViewModel.ResponseBody.Should().Contain("open documentation").And.Contain("choose Commands")
            .And.Contain("session help").And.NotContain(SessionDispositionReviewCommand.Syntax);
    }

    private sealed class DispositionPresenter : ISessionDispositionReviewPresenter
    {
        internal List<SessionDispositionReviewCommand> Commands { get; } = [];
        internal List<SessionDispositionReviewCommand> RetentionCommands { get; } = [];
        internal List<RequestOrigin> Origins { get; } = [];
        internal List<SessionDispositionReviewCommand> ConfirmationCommands { get; } = [];
        internal bool Displayed { get; init; } = true;
        internal bool LastAdmission { get; private set; }
        internal Exception? Failure { get; init; }
        internal Func<Task>? BeforeReturn { get; set; }
        internal SessionReviewDecision? Decision { get; set; }
        public SessionReviewDecision? CaptureDispositionConfirmation(SessionDispositionReviewCommand command)
        {
            ConfirmationCommands.Add(command);
            return Decision;
        }
        public SessionReviewDecision? CaptureAnswerReview(AnswerReviewVoiceCommand command) => Decision;
        public SessionReviewDecision? CaptureRetentionApplyConfirmation(SessionDispositionReviewCommand command)
        {
            ConfirmationCommands.Add(command);
            return Decision;
        }
        public Task<bool> ReviewRetentionApplyAsync(SessionDispositionReviewCommand command, RequestOrigin origin,
            Func<bool> admitted, CancellationToken token)
        {
            RetentionCommands.Add(command);
            Origins.Add(origin);
            return Task.FromResult(Displayed);
        }
        public async Task<bool> ReviewDispositionAsync(SessionDispositionReviewCommand command, RequestOrigin origin,
            Func<bool> admitted, CancellationToken token)
        {
            Commands.Add(command);
            Origins.Add(origin);
            if (Failure is not null) { throw Failure; }
            if (BeforeReturn is not null) { await BeforeReturn(); }
            LastAdmission = admitted();
            return Displayed;
        }
    }

    private static async Task<Fixture> CreateDispositionReadyFixture()
    {
        var fixture = new Fixture();
        fixture.Probe.Status = new("local.inference", "Local", Kora.Core.Dependencies.DependencyReadiness.Ready, "Ready");
        await fixture.ViewModel.InitializeAsync();
        return fixture;
    }
}
