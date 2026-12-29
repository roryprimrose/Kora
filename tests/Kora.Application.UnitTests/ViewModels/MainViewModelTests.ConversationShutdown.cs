using AwesomeAssertions;
using Kora.Application.ViewModels;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Platform;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Application.Configuration;
using Kora.Application.UnitTests.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RevalidationFailureAfterReviewReleasesTheHoldWithoutClosingOrRestarting(bool handoff)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        var reviewed = false;
        var released = 0;
        main.BindConversationShutdown(static () => Task.FromResult(true),
            () => reviewed ? throw new IOException("Synthetic private revalidation failure") : true);
        main.BindSubmittedWorkShutdown((_, _, current) =>
        {
            reviewed = true;
            return Task.FromResult<ApplicationLifecycleShutdown?>(new(current, () => Task.CompletedTask, () => released++));
        });
        if (handoff) { (await main.TryPrepareHandoffAsync()).Should().BeFalse(); }
        else { await main.ExitAsync(); }
        released.Should().Be(1);
        main.ResponseBody.Should().NotContain("Synthetic private");
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.Events.Should().NotContain("process.restart");
    }

    [Fact]
    public async Task HandoffStopsWhenOwnershipRetiresDuringClaudeShutdownEvenWithoutExitEvidence()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        main.BindConversationShutdown(static () => Task.FromResult(true));
        main.BindClaudeShutdown(() =>
        {
            main.BindCallOwnershipGate(static () => false);
            return Task.FromResult(true);
        });
        (await main.TryPrepareHandoffAsync()).Should().BeFalse();
        main.ResponseBody.Should().Be("It stayed open so a message you haven't sent isn't lost.");
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.Events.Should().NotContain("process.restart");
    }

    [Fact]
    public async Task HandoffCannotContinueWhenItsConversationCurrentnessReadThrows()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        main.BindConversationShutdown(static () => Task.FromResult(true),
            static () => throw new IOException("Synthetic private currentness failure"));
        (await main.TryPrepareHandoffAsync()).Should().BeFalse();
        main.ResponseBody.Should().NotContain("Synthetic private");
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.Events.Should().NotContain("process.restart");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefusedClaudeOwnershipPreventsBothRestartAndHandoffWithoutAnExitEvidenceEnvelope(bool handoff)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        main.BindClaudeShutdown(static () => Task.FromResult(false));
        if (handoff) { (await main.TryPrepareHandoffAsync()).Should().BeFalse(); }
        else { await f.RunAsync("restart the app"); }
        main.ResponseBody.Should().Contain("Claude hasn't finished its sign-in or request");
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.Events.Should().NotContain("process.restart");
    }

    [Theory]
    [InlineData("exit")]
    [InlineData("restart")]
    [InlineData("handoff")]
    public async Task Refused_transition_joins_then_resumes_the_same_catalogue_worker(string transition)
    {
        var f = await Fixture.CreateInitializedAsync();
        var source = new ProviderProfileConfigurationFixture.ProfileCatalogue
        { Status = Kora.Core.Providers.ProviderCatalogueStatus.Current, OnlyService = Kora.Core.Providers.ProviderService.Local };
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var active = false;
        source.BeforeObservation = async () =>
        {
            active = true;
            entered.TrySetResult();
            try { await release.Task; }
            finally { active = false; }
        };
        await using var refresh = new ProviderCatalogueRefreshService(source,
            new ProviderProfileConfigurationFixture.ProfileTime(), NullLogger<ProviderCatalogueRefreshService>.Instance);
        refresh.BindAdmission(static () => new(true, new(true, false)), static _ => true);
        f.ViewModel.BindProviderCatalogueLifecycle(refresh);
        f.ViewModel.BindCopilotSetupQuiescence(() => !active);
        f.ViewModel.BindCustomizationShutdown(static () => Task.FromResult(false));
        await refresh.StartAsync(TestContext.Current.CancellationToken);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var resumed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        refresh.Changed += (_, _) => { if (refresh.Get().Generation == 1) { resumed.TrySetResult(); } };
        Task closing = transition switch
        {
            "restart" => f.RunAsync("restart the app"),
            "handoff" => f.ViewModel.TryPrepareHandoffAsync(),
            _ => f.ViewModel.ExitAsync(),
        };
        closing.IsCompleted.Should().BeFalse();
        source.BeforeObservation = null;
        release.SetResult();
        await closing.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await resumed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        source.Calls.Should().Be(2);
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.Events.Should().NotContain("process.restart");
    }

    [Fact]
    public async Task RestartCannotDispatchAfterAudioJoinRevokesHostOwnershipWithoutAConversationBinding()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.TextToSpeech.BeforeStop = () => f.ViewModel.BindCallOwnershipGate(static () => false);
        await f.RunAsync("restart the app");
        f.Events.Should().NotContain("process.restart");
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.ViewModel.ResponseTitle.Should().Be("Host admission changed.");
        f.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Denied);
    }

    [Fact]
    public async Task QuarantinedExitUsesOnlyRetiredInputProofAndKeepsCaptureUnavailable()
    {
        var f = await QuarantinedExitFixtureAsync();
        var reviews = 0;
        var workReviews = 0;
        f.ViewModel.BindConversationShutdown(() => { reviews++; return Task.FromResult(true); }, () => true,
            () => () => true);
        f.ViewModel.BindSubmittedWorkShutdown((operation, origin, current) =>
        {
            operation.Should().Be(ApplicationLifecycleOperation.Exit);
            origin.Should().Be(RequestOrigin.LocalUi);
            f.ViewModel.CanReviewApplicationExit.Should().BeTrue();
            workReviews++;
            return Task.FromResult<ApplicationLifecycleShutdown?>(new(current, () => Task.CompletedTask, () => { }));
        });
        using (var request = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request))
        {
            await f.ViewModel.ExitAsync();
        }

        reviews.Should().Be(0);
        workReviews.Should().Be(1);
        f.WindowActions.Should().Contain(WindowAction.Close);
        f.ViewModel.IsPrivacyPresentationHeld.Should().BeTrue();
        f.ViewModel.CanRevealPrivatePresentation.Should().BeFalse();
        f.ViewModel.CanReviewApplicationExit.Should().BeFalse();
        f.Voice.IsCaptureQuiescent.Should().BeFalse();
        f.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("voice")]
    [InlineData("model")]
    [InlineData("different-request")]
    public async Task QuarantinedExitReviewRejectsReplacementHostRequests(string boundary)
    {
        var f = await QuarantinedExitFixtureAsync();
        var reviews = 0;
        f.ViewModel.CanReviewApplicationExit.Should().BeFalse();
        f.ViewModel.BindConversationShutdown(() => throw new InvalidOperationException("Private review must not open."),
            () => true, () => () => true);
        f.ViewModel.BindSubmittedWorkShutdown((_, _, current) =>
        {
            reviews++;
            f.ViewModel.CanReviewApplicationExit.Should().BeTrue();
            var origin = boundary is "voice" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
            var replacement = HostRequest.Create(origin);
            if (boundary is "model")
            {
                replacement = new(replacement.RequestId, replacement.SessionId, replacement.TaskId,
                    origin, new(Guid.NewGuid()));
            }
            using (var activity = HostActivity.BeginRoot(replacement, HostActivityLayer.Application, HostOperation.Request))
            {
                f.ViewModel.CanReviewApplicationExit.Should().BeFalse();
                f.WindowActions.Should().NotContain(WindowAction.Close);
                f.ViewModel.CanRevealPrivatePresentation.Should().BeFalse();
                f.Voice.StartCalls.Should().Be(0);
            }
            f.ViewModel.CanReviewApplicationExit.Should().BeTrue();
            return Task.FromResult<ApplicationLifecycleShutdown?>(new(current, () => Task.CompletedTask, () => { }));
        });
        using (var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request))
        {
            await f.ViewModel.ExitAsync();
        }

        reviews.Should().Be(1);
        f.WindowActions.Where(action => action is WindowAction.Close).Should().ContainSingle();
        f.ViewModel.IsPrivacyPresentationHeld.Should().BeTrue();
        f.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("missing-proof")]
    [InlineData("input-required")]
    [InlineData("stale-proof")]
    [InlineData("voice")]
    [InlineData("model")]
    [InlineData("owner")]
    [InlineData("locked")]
    public async Task QuarantinedExitCannotPromoteMissingInputOrUntrustedAuthority(string boundary)
    {
        var f = await QuarantinedExitFixtureAsync();
        var proof = boundary is not "input-required";
        f.ViewModel.BindConversationShutdown(() => throw new InvalidOperationException("Private review must not open."),
            () => true, boundary is "missing-proof" ? null : () => () => proof);
        f.ViewModel.BindSubmittedWorkShutdown((_, _, current) =>
        {
            if (boundary is "stale-proof") { proof = false; }
            return Task.FromResult<ApplicationLifecycleShutdown?>(new(current, () => Task.CompletedTask, () => { }));
        });
        if (boundary is "owner") { f.ViewModel.BindCallOwnershipGate(static () => false); }
        if (boundary is "locked")
        {
            f.Session.IsUnlocked = false;
            f.PrivacyObservation.Current = f.PrivacyObservation.Current with { SessionState = WindowsSessionState.Locked };
        }
        var origin = boundary is "voice" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
        var request = HostRequest.Create(origin);
        if (boundary is "model") { request = new(request.RequestId, request.SessionId, request.TaskId, origin, new(Guid.NewGuid())); }
        using (var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.ViewModel.ExitAsync();
        }
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.ViewModel.TrayInputStatus.Should().Be(boundary switch
        {
            "missing-proof" => "It couldn't check unsent messages while your conversations are hidden. Show your conversations before closing again.",
            "input-required" or "stale-proof" => "Closing stopped because the conversation or app access checks could not be confirmed. Review the current closing notice.",
            _ => "Closing stopped because access to this app is unavailable. Use the unlocked window that owns it.",
        });
        f.ViewModel.IsPrivacyPresentationHeld.Should().BeTrue();
        f.Voice.StartCalls.Should().Be(0);
    }

    private static async Task<Fixture> QuarantinedExitFixtureAsync()
    {
        var f = CreateVoicePrivacyFixture();
        await f.ViewModel.InitializeAsync();
        f.Voice.StopException = new InvalidOperationException("Synthetic unconfirmed native release.");
        f.Voice.PreventQuiescence = true;
        f.ViewModel.CloseForObservedPrivacyEvent("Synthetic capture quarantine", hidePresentation: true);
        await f.ViewModel.PrivacyClosureTask;
        f.WindowActions.Clear();
        return f;
    }

    [Theory]
    [InlineData("decline")]
    [InlineData("failure")]
    [InlineData("stale")]
    public async Task DebugHandoffRequiresCurrentUnsentInputReview(string outcome)
    {
        var f = await Fixture.CreateInitializedAsync();
        var reviews = 0;
        var stops = f.TextToSpeech.StopCalls;
        f.ViewModel.BindConversationShutdown(() =>
        {
            reviews++;
            if (outcome is "failure") { throw new IOException("Synthetic unsent review failure."); }
            return Task.FromResult(outcome is not "decline");
        }, () => outcome is not "stale");

        (await f.ViewModel.TryPrepareHandoffAsync()).Should().BeFalse();

        reviews.Should().Be(1);
        f.TextToSpeech.StopCalls.Should().Be(stops);
        f.ViewModel.CanRevealPrivatePresentation.Should().BeTrue();
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    [Fact]
    public async Task DebugHandoffRevalidatesUnsentInputAfterAudioStops()
    {
        var f = await Fixture.CreateInitializedAsync();
        var current = true;
        f.ViewModel.BindConversationShutdown(() => Task.FromResult(true), () => current);
        f.TextToSpeech.BeforeStop = () => current = false;

        (await f.ViewModel.TryPrepareHandoffAsync()).Should().BeFalse();

        f.ViewModel.CanRevealPrivatePresentation.Should().BeTrue();
        f.ViewModel.IsVoiceEnabled.Should().BeFalse();
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    [Theory]
    [InlineData("accepted")]
    [InlineData("decline")]
    [InlineData("stale")]
    [InlineData("failure")]
    [InlineData("audio")]
    public async Task DebugHandoffHoldsTheIdleSubmittedWorkReviewUntilAbandonment(string outcome)
    {
        var f = await Fixture.CreateInitializedAsync();
        var current = true;
        var reviews = 0;
        var joins = 0;
        var releases = 0;
        var resumed = 0;
        f.ViewModel.BindConversationShutdown(() => Task.FromResult(true), () => true, released: () => resumed++);
        f.ViewModel.BindSubmittedWorkShutdown((operation, _, admitted) =>
        {
            operation.Should().Be(ApplicationLifecycleOperation.DebugHandoff);
            reviews++;
            if (outcome is "decline") { return Task.FromResult<ApplicationLifecycleShutdown?>(null); }
            if (outcome is "failure") { throw new IOException("Synthetic work review failure."); }
            return Task.FromResult<ApplicationLifecycleShutdown?>(new(() => current && admitted(),
                () => { joins++; return Task.CompletedTask; }, () => releases++));
        });
        if (outcome is "stale") { f.TextToSpeech.BeforeStop = () => current = false; }
        if (outcome is "audio") { f.TextToSpeech.StopException = new IOException("Synthetic audio stop failure."); }

        var prepared = await f.ViewModel.TryPrepareHandoffAsync();

        prepared.Should().Be(outcome is "accepted");
        reviews.Should().Be(1);
        joins.Should().Be(0, "idle handoff review must never cancel submitted work");
        releases.Should().Be(outcome is "stale" or "audio" ? 1 : 0);
        resumed.Should().Be(prepared ? 0 : 1, "a prepared handoff keeps conversation observation held");
        if (prepared)
        {
            f.ViewModel.CanRevealPrivatePresentation.Should().BeFalse();
            (await f.ViewModel.TryPrepareHandoffAsync()).Should().BeFalse();
            reviews.Should().Be(1);
            f.ViewModel.AbandonHandoffPreparation();
            f.ViewModel.AbandonHandoffPreparation();
            releases.Should().Be(1);
            resumed.Should().Be(1);
        }
        f.ViewModel.CanRevealPrivatePresentation.Should().BeTrue();
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    [Fact]
    public async Task DebugHandoffCannotRaceAPendingVoluntaryExitDecision()
    {
        var f = await Fixture.CreateInitializedAsync();
        var decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.ViewModel.BindConversationShutdown(() => decision.Task);
        var exiting = f.ViewModel.ExitAsync();

        (await f.ViewModel.TryPrepareHandoffAsync()).Should().BeFalse();

        decision.SetResult(false);
        await exiting;
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.ViewModel.CanRevealPrivatePresentation.Should().BeTrue();
    }

    [Fact]
    public async Task DebugHandoffReleasesItsSubmittedWorkReservationOnDesktopDisposal()
    {
        var f = await Fixture.CreateInitializedAsync();
        var releases = 0;
        f.ViewModel.BindSubmittedWorkShutdown((_, _, current) =>
            Task.FromResult<ApplicationLifecycleShutdown?>(new(current, () => Task.CompletedTask, () => releases++)));

        (await f.ViewModel.TryPrepareHandoffAsync()).Should().BeTrue();
        releases.Should().Be(0);
        f.ViewModel.Dispose();
        f.ViewModel.Dispose();
        f.ViewModel.AbandonHandoffPreparation();

        releases.Should().Be(1);
        f.ViewModel.CanRevealPrivatePresentation.Should().BeFalse();
        (await f.ViewModel.TryPrepareHandoffAsync()).Should().BeFalse();
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("unsent")]
    [InlineData("work")]
    public async Task DebugHandoffRejectsChangesDuringEditorReviewBeforeStoppingAudio(string boundary)
    {
        var f = await Fixture.CreateInitializedAsync();
        var unsentCurrent = true;
        var workCurrent = true;
        var releases = 0;
        var stops = f.TextToSpeech.StopCalls;
        f.ViewModel.BindConversationShutdown(() => Task.FromResult(true), () => unsentCurrent);
        f.ViewModel.BindSubmittedWorkShutdown((_, _, current) =>
            Task.FromResult<ApplicationLifecycleShutdown?>(new(() => workCurrent && current(),
                () => Task.CompletedTask, () => releases++)));
        f.ViewModel.BindCustomizationShutdown(() =>
        {
            if (boundary is "owner") { f.Session.IsUnlocked = false; }
            if (boundary is "unsent") { unsentCurrent = false; }
            if (boundary is "work") { workCurrent = false; }
            return Task.FromResult(true);
        });

        (await f.ViewModel.TryPrepareHandoffAsync()).Should().BeFalse();

        releases.Should().Be(1);
        f.TextToSpeech.StopCalls.Should().Be(stops);
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    [Fact]
    public async Task DebugHandoffAbandonmentCannotReopenADispatchedExit()
    {
        var f = await Fixture.CreateInitializedAsync();
        var releases = 0;
        f.ViewModel.BindSubmittedWorkShutdown((_, _, current) =>
            Task.FromResult<ApplicationLifecycleShutdown?>(new(current, () => Task.CompletedTask, () => releases++)));
        (await f.ViewModel.TryPrepareHandoffAsync()).Should().BeTrue();

        await f.ViewModel.ExitAsync();
        f.WindowActions.Should().Contain(WindowAction.Close);
        await f.ViewModel.ExitAsync();
        f.WindowActions.Count(action => action == WindowAction.Close).Should().Be(1);
        f.ViewModel.AbandonHandoffPreparation();

        f.ViewModel.CanRevealPrivatePresentation.Should().BeFalse();
        releases.Should().Be(1, "only the separate exit review has released its reservation");
        f.ViewModel.Dispose();
        releases.Should().Be(2, "the handoff reservation remains owned until desktop disposal");
    }

    [Fact]
    public async Task NewUnsentInputWhileJoiningExistingRunOwnersPreventsExitAfterSubmittedWorkHasStopped()
    {
        var f = await Fixture.CreateInitializedAsync();
        var current = true;
        var joined = false;
        f.ViewModel.BindConversationShutdown(() => Task.FromResult(true), () => current);
        f.ViewModel.BindSubmittedWorkShutdown((_, _, admitted) =>
            Task.FromResult<ApplicationLifecycleShutdown?>(new(admitted, () => { joined = true; return Task.CompletedTask; }, () => { })));
        f.ViewModel.BindAgentShutdown(() =>
        {
            joined.Should().BeTrue();
            current = false;
            return Task.CompletedTask;
        });
        await f.ViewModel.ExitAsync();
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.ViewModel.CanRevealPrivatePresentation.Should().BeTrue();
    }

    [Fact]
    public async Task ASecondTypedRestartCannotEnterAnAlreadyPendingVoluntaryExitDecision()
    {
        var f = await Fixture.CreateInitializedAsync();
        var decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.ViewModel.BindConversationShutdown(() => decision.Task);
        var exiting = f.ViewModel.ExitAsync();
        await f.RunAsync("restart the app");
        f.Events.Should().NotContain("process.restart");
        decision.SetResult(false);
        await exiting;
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoluntaryLifecycleJoinsSubmittedWorkBeforeTheActualApplicationEffectExactlyOnce(bool restart)
    {
        var f = await Fixture.CreateInitializedAsync();
        var joined = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releases = 0;
        var stops = 0;
        f.ViewModel.BindSubmittedWorkShutdown((operation, origin, current) =>
        {
            operation.Should().Be(restart ? ApplicationLifecycleOperation.Restart : ApplicationLifecycleOperation.Exit);
            origin.Should().Be(Kora.Core.Hosting.RequestOrigin.LocalUi);
            return Task.FromResult<ApplicationLifecycleShutdown?>(new(current, () =>
            {
                stops++;
                stopping.SetResult();
                return joined.Task;
            }, () => releases++));
        });
        var operation = restart ? f.RunAsync("restart the app") : f.ViewModel.ExitAsync();
        await stopping.Task;
        await f.ViewModel.ExitAsync();
        stops.Should().Be(1);
        releases.Should().Be(0);
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.Events.Should().NotContain("process.restart");
        joined.SetResult();
        await operation;
        f.WindowActions.Count(action => action == WindowAction.Close).Should().Be(1);
        f.Events.Count(item => string.Equals(item, "process.restart", StringComparison.Ordinal)).Should().Be(restart ? 1 : 0);
        releases.Should().Be(1);
    }

    [Theory]
    [InlineData(true, "cancel")]
    [InlineData(true, "review-failure")]
    [InlineData(true, "join-failure")]
    [InlineData(true, "changed-before-join")]
    [InlineData(true, "changed-after-join")]
    [InlineData(false, "editor-cancel")]
    [InlineData(true, "editor-cancel")]
    public async Task SubmittedWorkFailureOrCancelledEditorReleasesOnlyItsAttemptWithoutAnApplicationEffect(bool restart, string fault)
    {
        var f = await Fixture.CreateInitializedAsync();
        var released = 0;
        var stopped = 0;
        var current = true;
        f.ViewModel.BindSubmittedWorkShutdown((_, _, _) =>
        {
            if (fault is "review-failure") { throw new IOException("Synthetic review failure."); }
            return Task.FromResult<ApplicationLifecycleShutdown?>(fault is "cancel" ? null : new(() => current, () =>
            {
                stopped++;
                if (fault is "join-failure") { throw new IOException("Synthetic physical join failure."); }
                if (fault is "changed-after-join") { current = false; }
                return Task.CompletedTask;
            }, () => released++));
        });
        f.ViewModel.BindCustomizationShutdown(() =>
        {
            if (fault is "changed-before-join") { current = false; }
            return Task.FromResult(fault is not "editor-cancel");
        });
        if (restart) { await f.RunAsync("restart the app"); }
        else { await f.ViewModel.ExitAsync(); }
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.Events.Should().NotContain("process.restart");
        released.Should().Be(fault is "cancel" or "review-failure" ? 0 : 1);
        stopped.Should().Be(fault is "join-failure" or "changed-after-join" ? 1 : 0);
        f.ViewModel.BindSubmittedWorkShutdown(null);
        f.ViewModel.BindCustomizationShutdown(null);
        await f.ViewModel.ExitAsync();
        f.WindowActions.Should().Contain(WindowAction.Close, "a cancelled or failed attempt cannot latch admission closed");
    }

    [Theory]
    [InlineData(null, "You chose to keep your requests running, so nothing was closed.")]
    [InlineData(ApplicationLifecycleRefusal.SourceNotCurrent, "Your conversations changed while it was closing, so it stayed open. Try again.")]
    [InlineData(ApplicationLifecycleRefusal.ConversationsClosed, "Your conversations changed while it was closing, so it stayed open. Try again.")]
    [InlineData(ApplicationLifecycleRefusal.ReviewActive,
        "Another review of running requests is still open, so it stayed open. Finish or cancel that review, then try again.")]
    [InlineData(ApplicationLifecycleRefusal.TitleCommitRunning,
        "A request was still starting, finishing or being marked done, so it stayed open. Wait for it to finish, then try again.")]
    [InlineData(ApplicationLifecycleRefusal.ClearHeld,
        "A request was still starting, finishing or being marked done, so it stayed open. Wait for it to finish, then try again.")]
    [InlineData(ApplicationLifecycleRefusal.SubmissionNotSettled,
        "A request was still starting, finishing or being marked done, so it stayed open. Wait for it to finish, then try again.")]
    [InlineData(ApplicationLifecycleRefusal.PrivateReviewRequired,
        "Requests are still running and can't be reviewed while your conversations are hidden, so it stayed open. Show your conversations, then try again.")]
    [InlineData(ApplicationLifecycleRefusal.UnconfirmedEarlierWork,
        "An earlier request's outcome is still unconfirmed, so it stayed open. Check that request in Sessions, or choose Exit, which stops current requests and closes.")]
    public async Task RestartExplainsWhyRunningRequestsKeptItOpenWithoutTheRefusalsPrivateDetail(
        ApplicationLifecycleRefusal? refusal, string expected)
    {
        const string privateDetail = "private-refusal-detail";
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.BindSubmittedWorkShutdown((_, _, _) => refusal is { } reason
            ? throw new ApplicationLifecycleRefusedException(reason, privateDetail)
            : Task.FromResult<ApplicationLifecycleShutdown?>(null));

        await f.RunAsync("restart the app");

        f.ViewModel.ResponseBody.Should().Be(expected);
        f.ViewModel.ResponseBody.Should().NotContain(privateDetail);
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.Events.Should().NotContain("process.restart");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExitRequiresExplicitConversationShutdownAdmission(bool admitted)
    {
        var f = await Fixture.CreateInitializedAsync();
        var closed = false;
        var calls = 0;
        var released = 0;
        f.ViewModel.WindowActionRequested += (_, action) => closed |= action == WindowAction.Close;
        f.ViewModel.BindConversationShutdown(() => { calls++; return Task.FromResult(admitted); }, released: () => released++);
        await f.ViewModel.ExitAsync();
        calls.Should().Be(1);
        closed.Should().Be(admitted);
        released.Should().Be(admitted ? 0 : 1, "held conversation observation resumes only when the application keeps running");
        f.ViewModel.BindConversationShutdown(null);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ExitAndRestartRetainInstructionEditorGuardAfterConversationDecision(bool restart, bool editorAdmitted)
    {
        var f = await Fixture.CreateInitializedAsync();
        var sequence = new List<string>();
        var released = 0;
        f.ViewModel.BindConversationShutdown(() => { sequence.Add("conversation"); return Task.FromResult(true); }, () => true,
            released: () => released++);
        f.ViewModel.BindCustomizationShutdown(() => { sequence.Add("editor"); return Task.FromResult(editorAdmitted); });
        if (restart) { await f.RunAsync("restart the app"); }
        else { await f.ViewModel.ExitAsync(); }
        sequence.Should().Equal("conversation", "editor");
        f.WindowActions.Contains(WindowAction.Close).Should().Be(editorAdmitted);
        f.Events.Contains("process.restart").Should().Be(restart && editorAdmitted);
        released.Should().Be(editorAdmitted ? 0 : 1);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("throw")]
    [InlineData("invalid")]
    [InlineData("validation-throw")]
    [InlineData("initial-owner")]
    [InlineData("source-error")]
    public async Task FailedUnsentReviewCannotDispatchRestartOrEscapeItsCommandBoundary(string fault)
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.BindConversationShutdown(
            () => fault is "throw" ? throw new IOException("Synthetic prompt failure.") : Task.FromResult(fault is not "cancel"),
            () => fault is "validation-throw" ? throw new IOException("Synthetic validation failure.") : fault is not "invalid");
        if (fault is "initial-owner") { f.ViewModel.BindCallOwnershipGate(static () => false); }
        if (fault is "source-error")
        {
            var fail = false;
            f.ViewModel.BindCallOwnershipGate(() => true, () => fail ? throw new IOException("Synthetic owner source unavailable.") : 1);
            fail = true;
        }
        if (fault is "initial-owner" or "source-error") { await f.ViewModel.ExitAsync(); }
        else { await f.RunAsync("restart the app"); }
        f.Events.Should().NotContain("process.restart");
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.ViewModel.ResponseBody.Should().NotBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FatalReviewFailureIsNotConvertedToShutdownApproval(bool validation)
    {
        var f = await Fixture.CreateInitializedAsync();
#pragma warning disable CA2201, MA0012 // Inject the fatal boundary deterministically without inducing real memory pressure.
        f.ViewModel.BindConversationShutdown(
            () => validation ? Task.FromResult(true) : throw new OutOfMemoryException("Synthetic fatal review failure."),
            () => throw new OutOfMemoryException("Synthetic fatal validation failure."));
#pragma warning restore CA2201, MA0012
        var exit = () => f.ViewModel.ExitAsync();
        await exit.Should().ThrowAsync<OutOfMemoryException>();
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("owner-rebound")]
    [InlineData("owner-revision")]
    [InlineData("lock")]
    [InlineData("private")]
    [InlineData("privacy-state")]
    [InlineData("topology")]
    [InlineData("call")]
    [InlineData("binding")]
    [InlineData("validator-binding")]
    [InlineData("dispose")]
    public async Task VoluntaryExitRejectsChangedPrivateSourceAfterAwaitedPrompt(string fault)
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        var decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var owner = 1L;
        f.ViewModel.BindCallOwnershipGate(() => true, () => owner);
        Func<Task<bool>> prepare = () => decision.Task;
        f.ViewModel.BindConversationShutdown(prepare, () => true);
        var exiting = f.ViewModel.ExitAsync();
        exiting.IsCompleted.Should().BeFalse();
        switch (fault)
        {
            case "owner": f.ViewModel.BindCallOwnershipGate(() => false); break;
            case "owner-rebound": f.ViewModel.BindCallOwnershipGate(() => true, () => owner); break;
            case "owner-revision": owner++; break;
            case "lock": f.Session.IsUnlocked = false; break;
            case "private": f.ViewModel.CloseForObservedPrivacyEvent("fixture", true); break;
            case "privacy-state": f.PrivacyObservation.Current = f.PrivacyObservation.Current with { SessionState = WindowsSessionState.Locked }; break;
            case "topology": f.PrivacyObservation.Current = f.PrivacyObservation.Current with { TopologyRevision = f.PrivacyObservation.Current.TopologyRevision + 1 }; break;
            case "call": await f.ViewModel.EnableManualCallCommand.ExecuteAsync(); break;
            case "binding": f.ViewModel.BindConversationShutdown(() => Task.FromResult(true)); break;
            case "validator-binding": f.ViewModel.BindConversationShutdown(prepare, () => false); break;
            case "dispose": f.ViewModel.Dispose(); break;
        }
        decision.SetResult(true);
        await exiting;
        f.WindowActions.Should().NotContain(WindowAction.Close);
        AssertExitEvidence(log, MainViewModel.ExitPhase.ConversationValidation, fault switch
        {
            "owner" => MainViewModel.ExitReason.OwnershipUnavailable,
            "owner-rebound" => MainViewModel.ExitReason.OwnershipBindingChanged,
            "owner-revision" => MainViewModel.ExitReason.OwnershipRevisionChanged,
            "lock" => MainViewModel.ExitReason.SessionLocked,
            "private" => MainViewModel.ExitReason.PrivatePresentationUnavailable,
            "privacy-state" => MainViewModel.ExitReason.ObservedSessionLocked,
            "topology" => MainViewModel.ExitReason.PrivacyTopologyChanged,
            "call" => MainViewModel.ExitReason.CallRevisionChanged,
            "binding" => MainViewModel.ExitReason.ConversationBindingChanged,
            "validator-binding" => MainViewModel.ExitReason.ValidatorBindingChanged,
            _ => MainViewModel.ExitReason.Disposed,
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NewUnsentStateDuringEditorPromptInvalidatesPreviouslyAcceptedExitOrRestart(bool restart)
    {
        var f = await Fixture.CreateInitializedAsync();
        var editor = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = true;
        f.ViewModel.BindConversationShutdown(() => Task.FromResult(true), () => current);
        f.ViewModel.BindCustomizationShutdown(() => { opened.SetResult(); return editor.Task; });
        var exit = restart ? f.RunAsync("restart the app") : f.ViewModel.ExitAsync();
        await opened.Task;
        current = false;
        editor.SetResult(true);
        await exit;
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.Events.Should().NotContain("process.restart");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LateBufferChangeDuringAudioQuiescencePreventsVoluntaryExitOrRestart(bool restart)
    {
        var f = await Fixture.CreateInitializedAsync();
        var current = true;
        f.ViewModel.BindConversationShutdown(() => Task.FromResult(true), () => current);
        f.TextToSpeech.BeforeStop = () => current = false;
        if (restart) { await f.RunAsync("restart the app"); }
        else { await f.ViewModel.ExitAsync(); }
        f.WindowActions.Should().NotContain(WindowAction.Close);
        f.Events.Should().NotContain("process.restart");
        f.ViewModel.CanRevealPrivatePresentation.Should().BeTrue();
    }

    [Fact]
    public async Task PendingVoluntaryDecisionDoesNotDelayMandatoryPrivacyRetirement()
    {
        var f = await Fixture.CreateInitializedAsync();
        var decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.ViewModel.BindConversationShutdown(() => decision.Task);
        var exiting = f.ViewModel.ExitAsync();
        f.ViewModel.CloseForObservedPrivacyEvent("mandatory privacy closure", true);
        await f.ViewModel.PrivacyClosureTask;
        f.ViewModel.CanRevealPrivatePresentation.Should().BeFalse();
        exiting.IsCompleted.Should().BeFalse();
        decision.SetResult(true);
        await exiting;
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RestartClosesInputAtDispatchAndRetainsUncertaintyWhenTerminalAuditFails(bool terminalAuditFailure)
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.BindConversationShutdown(() => Task.FromResult(true), () => true);
        if (terminalAuditFailure)
        {
            f.Audit.BeforeWrite = audit =>
            {
                if (string.Equals(audit.ActionId, "application.restart", StringComparison.Ordinal) && audit.Outcome == SecurityAuditOutcome.Succeeded)
                {
                    f.ViewModel.CanRevealPrivatePresentation.Should().BeFalse();
                    throw new InvalidOperationException("Synthetic terminal audit failure after dispatch.");
                }
            };
        }
        else { f.Process.RestartException = new("Synthetic restart admission refusal."); }
        await f.RunAsync("restart the app");
        f.WindowActions.Should().NotContain(WindowAction.Close);
        if (terminalAuditFailure) { f.ViewModel.CanRevealPrivatePresentation.Should().BeFalse(); }
        else { f.ViewModel.CanRevealPrivatePresentation.Should().BeTrue(); }
    }
}
