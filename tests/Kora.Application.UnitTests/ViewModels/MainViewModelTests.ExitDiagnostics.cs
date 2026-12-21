using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

using ExitOutcome = Kora.Application.ViewModels.MainViewModel.ExitOutcome;
using ExitPhase = Kora.Application.ViewModels.MainViewModel.ExitPhase;
using ExitReason = Kora.Application.ViewModels.MainViewModel.ExitReason;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("host", nameof(ExitPhase.ConversationAdmission), nameof(ExitReason.HostNotEligible))]
    [InlineData("conversation", nameof(ExitPhase.ConversationPreparation), nameof(ExitReason.OwnerNotConfirmed))]
    [InlineData("claude", nameof(ExitPhase.ClaudePreparation), nameof(ExitReason.OwnerNotConfirmed))]
    [InlineData("authoring", nameof(ExitPhase.SkillAuthoring), nameof(ExitReason.OwnerNotConfirmed))]
    [InlineData("editor", nameof(ExitPhase.EditorPreparation), nameof(ExitReason.OwnerNotConfirmed))]
    [InlineData("submitted", nameof(ExitPhase.SubmittedWorkPreparation), nameof(ExitReason.OwnerNotConfirmed))]
    public async Task ExitDiagnosticsIdentifiesTheActualNegativeOwnerWithoutInventingCancellation(
        string boundary, string phase, string reason)
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        var voiceStarts = f.Voice.StartCalls;
        switch (boundary)
        {
            case "host":
                f.ViewModel.BindConversationShutdown(() => throw new InvalidOperationException("The owner must not be evaluated."));
                f.ViewModel.BindCallOwnershipGate(static () => false);
                break;
            case "conversation": f.ViewModel.BindConversationShutdown(() => Task.FromResult(false)); break;
            case "claude": f.ViewModel.BindClaudeShutdown(() => Task.FromResult(false)); break;
            case "authoring": f.ViewModel.BindOwnedSkillAuthoring(null, () => Task.FromResult(false)); break;
            case "editor": f.ViewModel.BindCustomizationShutdown(() => Task.FromResult(false)); break;
            case "submitted":
                f.ViewModel.BindSubmittedWorkShutdown((_, _, _) => Task.FromResult<ApplicationLifecycleShutdown?>(null));
                break;
        }
        log.Entries.Clear();
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        using (var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            var trace = Activity.Current!.TraceId;
            await f.ViewModel.ExitAsync();
            var terminal = log.Entries.Should().ContainSingle(entry => entry.Event.Id == 125).Subject;
            terminal.Request.Should().BeSameAs(request);
            terminal.Trace.Should().Be(trace);
        }

        AssertExitEvidence(log, Enum.Parse<ExitPhase>(phase), Enum.Parse<ExitReason>(reason));
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.Events.Should().NotContain("process.restart");
        f.Voice.StartCalls.Should().Be(voiceStarts);
        f.ViewModel.TrayInputStatus.Should().NotContain("You chose");
        if (boundary is "claude")
        {
            f.ViewModel.TrayInputStatus.Should().Be(
                "Claude hasn't finished its sign-in or request. Wait for its outcome before closing the app again.");
        }
        if (boundary is "submitted")
        {
            f.ViewModel.ResponseBody.Should().Be(
                "The requests review did not confirm that closing can continue. Review the current closing notice.");
        }
    }

    [Theory]
    [InlineData("bundled", false, nameof(ExitPhase.BundledActions))]
    [InlineData("bundled", true, nameof(ExitPhase.BundledActions))]
    [InlineData("conversation", false, nameof(ExitPhase.ConversationPreparation))]
    [InlineData("conversation", true, nameof(ExitPhase.ConversationPreparation))]
    [InlineData("submitted", false, nameof(ExitPhase.SubmittedWorkPreparation))]
    [InlineData("submitted", true, nameof(ExitPhase.SubmittedWorkPreparation))]
    [InlineData("join", false, nameof(ExitPhase.SubmittedWorkJoin))]
    [InlineData("join", true, nameof(ExitPhase.SubmittedWorkJoin))]
    [InlineData("agent", false, nameof(ExitPhase.AgentRun))]
    [InlineData("agent", true, nameof(ExitPhase.AgentRun))]
    public async Task ExitDiagnosticsPreservesExceptionAndCancellationSemanticsWithoutPrivateMessages(
        string boundary, bool cancelled, string phase)
    {
        const string privateContent = "private-close-input-and-review-body";
        var (f, log) = await ExitEvidenceFixtureAsync();
        Exception failure = cancelled ? new OperationCanceledException(privateContent) : new IOException(privateContent);
        switch (boundary)
        {
            case "bundled": f.ViewModel.BindBundledActions(null, () => Task.FromException(failure)); break;
            case "conversation": f.ViewModel.BindConversationShutdown(() => Task.FromException<bool>(failure)); break;
            case "submitted": f.ViewModel.BindSubmittedWorkShutdown((_, _, _) => throw failure); break;
            case "join":
                f.ViewModel.BindSubmittedWorkShutdown((_, _, current) => Task.FromResult<ApplicationLifecycleShutdown?>(
                    new(current, () => Task.FromException(failure), () => { })));
                break;
            case "agent": f.ViewModel.BindAgentShutdown(() => Task.FromException(failure)); break;
        }

        var exit = () => f.ViewModel.ExitAsync();
        if (boundary is "bundled" or "agent")
        { (await exit.Should().ThrowAsync<Exception>()).Which.Should().BeSameAs(failure); }
        else { await exit(); }

        AssertExitEvidence(log, Enum.Parse<ExitPhase>(phase), cancelled ? ExitReason.OperationCancelled : ExitReason.OperationFailed,
            cancelled ? ExitOutcome.Cancelled : ExitOutcome.Failed, failure.GetType().Name);
        var terminal = log.Entries.Single(entry => entry.Event.Id == 125);
        terminal.Fields.Values.Should().NotContain(privateContent);
        f.ViewModel.TrayInputStatus.Should().NotContain(privateContent);
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.Events.Should().NotContain("process.restart");
    }

    [Fact]
    public async Task ExitDiagnosticsRecordsTheConsumedWorkValidationNotAnIgnoredNestedCheck()
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        var current = true;
        f.ViewModel.BindConversationShutdown(() => Task.FromResult(true), () => current);
        f.ViewModel.BindSubmittedWorkShutdown((_, _, admitted) =>
        {
            current = false;
            admitted().Should().BeFalse("this optional observation is deliberately ignored by the fake owner");
            current = true;
            return Task.FromResult<ApplicationLifecycleShutdown?>(new(() => false, () => Task.CompletedTask, () => { }));
        });

        await f.ViewModel.ExitAsync();

        AssertExitEvidence(log, ExitPhase.BeforeWorkJoinValidation, ExitReason.SubmittedWorkNotCurrent);
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    [Fact]
    public async Task ExitDiagnosticsKeepsTheActualPostJoinRejectionInsteadOfTheSyntheticExceptionFallback()
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        var current = true;
        f.ViewModel.BindSubmittedWorkShutdown((_, _, _) => Task.FromResult<ApplicationLifecycleShutdown?>(
            new(() => current, () => { current = false; return Task.CompletedTask; }, () => { })));

        await f.ViewModel.ExitAsync();

        AssertExitEvidence(log, ExitPhase.AfterWorkJoinValidation, ExitReason.SubmittedWorkNotCurrent);
        f.ViewModel.TrayInputStatus.Should().Be(
            "Closing stopped because the submitted-work checks are no longer current. Review the current closing notice.");
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    [Fact]
    public async Task ExitDiagnosticsDoesNotRetainARejectedAttemptOrAToleratedAudioFailureAfterCloseDispatch()
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        f.ViewModel.BindConversationShutdown(() => Task.FromResult(false));
        await f.ViewModel.ExitAsync();
        AssertExitEvidence(log, ExitPhase.ConversationPreparation, ExitReason.OwnerNotConfirmed);
        log.Entries.Clear();
        f.ViewModel.BindConversationShutdown(() => Task.FromResult(true));
        f.ViewModel.BindClaudeShutdown(() => Task.FromResult(false));
        await f.ViewModel.ExitAsync();
        AssertExitEvidence(log, ExitPhase.ClaudePreparation, ExitReason.OwnerNotConfirmed);
        log.Entries.Clear();
        f.ViewModel.BindClaudeShutdown(() => Task.FromResult(true));
        var current = true;
        f.ViewModel.BindConversationShutdown(() => Task.FromResult(true), () => current);
        f.ViewModel.BindSubmittedWorkShutdown((_, _, admitted) =>
        {
            current = false;
            admitted().Should().BeFalse();
            current = true;
            return Task.FromResult<ApplicationLifecycleShutdown?>(new(admitted, () => Task.CompletedTask, () => { }));
        });
        f.TextToSpeech.StopException = new IOException("private audio cleanup failure");

        await f.ViewModel.ExitAsync();

        log.Entries.Should().NotContain(entry => entry.Event.Id == 125);
        var terminal = log.Entries.Should().ContainSingle(entry => entry.Event.Id == 126).Subject;
        terminal.Fields["ExitPhase"].Should().Be(ExitPhase.CloseDispatch);
        terminal.Fields["ExitOutcome"].Should().Be(ExitOutcome.CloseDispatched);
        f.WindowActions.Should().ContainSingle(action => action == WindowAction.Close);
    }

    [Fact]
    public async Task ExitDiagnosticsKeepsReentrantRejectionSeparateFromTheActiveDecision()
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        var decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.ViewModel.BindConversationShutdown(() => decision.Task);
        var active = f.ViewModel.ExitAsync();
        active.IsCompleted.Should().BeFalse();
        var status = f.ViewModel.TrayInputStatus;

        await f.ViewModel.ExitAsync();

        AssertExitEvidence(log, ExitPhase.Entry, ExitReason.AlreadyClosing);
        f.ViewModel.TrayInputStatus.Should().Be(status);
        log.Entries.Clear();
        decision.SetResult(false);
        await active;
        AssertExitEvidence(log, ExitPhase.ConversationPreparation, ExitReason.OwnerNotConfirmed);
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    [Fact]
    public async Task ExitDiagnosticsDoesNotEvaluateCurrentnessPredicatesAgainToExplainRejection()
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        var calls = 0;
        f.ViewModel.BindConversationShutdown(() => Task.FromResult(true), () =>
        {
            calls++;
            return false;
        });

        await f.ViewModel.ExitAsync();

        calls.Should().Be(1);
        AssertExitEvidence(log, ExitPhase.ConversationValidation, ExitReason.ConversationOwnerNotCurrent);
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    [Theory]
    [InlineData(ApplicationLifecycleRefusal.SourceNotCurrent, nameof(ExitReason.SubmittedWorkSourceNotCurrent))]
    [InlineData(ApplicationLifecycleRefusal.ReviewActive, nameof(ExitReason.SubmittedWorkReviewActive))]
    [InlineData(ApplicationLifecycleRefusal.ConversationsClosed, nameof(ExitReason.SubmittedWorkClosed))]
    [InlineData(ApplicationLifecycleRefusal.UnconfirmedEarlierWork, nameof(ExitReason.SubmittedWorkUnconfirmed))]
    [InlineData(ApplicationLifecycleRefusal.TitleCommitRunning, nameof(ExitReason.SubmittedWorkTitleCommit))]
    [InlineData(ApplicationLifecycleRefusal.ClearHeld, nameof(ExitReason.SubmittedWorkClearHeld))]
    [InlineData(ApplicationLifecycleRefusal.SubmissionNotSettled, nameof(ExitReason.SubmittedWorkNotSettled))]
    [InlineData(ApplicationLifecycleRefusal.PrivateReviewRequired, nameof(ExitReason.SubmittedWorkPrivateReview))]
    public async Task ExitDiagnosticsNamesTheClosedSubmittedWorkRefusalWithoutChangingTheUserMessage(
        ApplicationLifecycleRefusal refusal, string reason)
    {
        const string privateContent = "private-refusal-detail";
        var (f, log) = await ExitEvidenceFixtureAsync();
        f.ViewModel.BindSubmittedWorkShutdown((_, _, _) => throw new ApplicationLifecycleRefusedException(refusal, privateContent));

        await f.ViewModel.ExitAsync();

        AssertExitEvidence(log, ExitPhase.SubmittedWorkPreparation, Enum.Parse<ExitReason>(reason),
            ExitOutcome.Failed, nameof(ApplicationLifecycleRefusedException));
        log.Entries.Single(entry => entry.Event.Id == 125).Fields.Values.Should().NotContain(privateContent);
        f.ViewModel.TrayInputStatus.Should().NotContain(privateContent);
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    private static async Task<(Fixture Fixture, QueuePreparationLog Log)> ExitEvidenceFixtureAsync()
    {
        var log = new QueuePreparationLog();
        var fixture = new Fixture(logger: log);
        await fixture.ViewModel.InitializeAsync();
        fixture.WindowActions.Clear();
        fixture.Events.Clear();
        log.Entries.Clear();
        return (fixture, log);
    }

    private static void AssertExitEvidence(QueuePreparationLog log, ExitPhase phase, ExitReason reason,
        ExitOutcome outcome = ExitOutcome.NotConfirmed, string? exceptionType = null)
    {
        log.Entries.Should().NotContain(entry => entry.Event.Id == 126);
        var terminal = log.Entries.Should().ContainSingle(entry => entry.Event.Id == 125).Subject;
        terminal.Fields["ExitPhase"].Should().Be(phase);
        terminal.Fields["ExitReason"].Should().Be(reason);
        terminal.Fields["ExitOutcome"].Should().Be(outcome);
        terminal.Fields["ExceptionType"].Should().Be(exceptionType);
    }
}
