using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData(false, ApplicationLifecycleOperation.Exit)]
    [InlineData(true, ApplicationLifecycleOperation.Exit)]
    [InlineData(false, ApplicationLifecycleOperation.Restart)]
    public async Task QuarantinedExitConversationReviewIsEmptyOnlyAndCannotAuthorizeRestart(
        bool submitted, ApplicationLifecycleOperation operation)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? completion = null;
        if (submitted)
        {
            f.Adapter.Pending = provider.Task;
            var pending = await service.SubmitQueuedAsync(new(f.Session, null), "Private accepted original", () => true, Token);
            completion = pending.Completion;
        }
        try
        {
            f.CanControl = false;
            f.InspectOverride = false;
            f.CanReviewApplicationExit = true;
            if (submitted || operation != ApplicationLifecycleOperation.Exit)
            {
                await service.Invoking(value => value.ReviewApplicationLifecycleAsync(operation, RequestOrigin.LocalUi,
                    () => true, Token)).Should().ThrowAsync<InvalidOperationException>();
                completion?.IsCompleted.Should().BeFalse();
            }
            else
            {
                using var review = await service.ReviewApplicationLifecycleAsync(operation, RequestOrigin.LocalUi, () => true, Token);
                review.Work.Should().BeEmpty();
                await service.ConfirmApplicationLifecycleAsync(review, Token);
                review.Joined.Should().BeTrue();
            }
            f.CanControl.Should().BeFalse();
            f.CanInspect.Should().BeFalse();
            f.CancelAudit.Events.Should().BeEmpty();
        }
        finally
        {
            f.CanControl = true;
            f.InspectOverride = null;
            f.Adapter.Pending = null;
            provider.TrySetResult(LateAnswer());
            if (completion is not null) { await completion; }
        }
    }

    [Fact]
    public async Task QuarantinedExitRefusesHiddenConversationWorkAsPrivateReviewWithoutStoppingIt()
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var pending = await service.SubmitQueuedAsync(new(f.Session, null), "Private accepted original", () => true, Token);
        try
        {
            f.CanControl = false;
            f.InspectOverride = false;
            f.CanReviewApplicationExit = true;

            var refused = await service.Invoking(value => value.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
                RequestOrigin.LocalUi, () => true, Token)).Should().ThrowAsync<ApplicationLifecycleRefusedException>();

            refused.Which.Reason.Should().Be(ApplicationLifecycleRefusal.PrivateReviewRequired);
            pending.Completion.IsCompleted.Should().BeFalse();
            f.CancelAudit.Events.Should().BeEmpty();
            f.CanControl = true;
            f.InspectOverride = null;
            f.CanReviewApplicationExit = false;
            using var later = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Restart,
                RequestOrigin.LocalUi, () => true, Token);
            later.Work.Should().ContainSingle("the refused review released its hold without stopping the hidden work");
        }
        finally
        {
            f.CanControl = true;
            f.InspectOverride = null;
            provider.TrySetResult(LateAnswer());
        }
        (await pending.Completion).RequireReceipt().Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
    }

    [Theory]
    [InlineData(false, "unchanged")]
    [InlineData(true, "unchanged")]
    [InlineData(true, "revision")]
    [InlineData(true, "source")]
    [InlineData(true, "cancel")]
    [InlineData(true, "expiry")]
    [InlineData(true, "release")]
    public async Task JoinedConversationLifecycleReceiptSurvivesOnlyItsOwnInputAdmissionClosure(bool joined, string change)
    {
        using var f = new Fixture();
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var current = true;
        using var review = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, () => current, cancellation.Token);
        if (joined) { await service.ConfirmApplicationLifecycleAsync(review, Token); }

        f.CanControl = false;
        switch (change)
        {
            case "revision": f.ControlRevision++; break;
            case "source": current = false; break;
            case "cancel": cancellation.Cancel(); break;
            case "expiry": f.Time.Now = review.ExpiresAt; break;
            case "release": review.Dispose(); break;
        }

        service.IsApplicationLifecycleCurrent(review).Should().Be(joined && change is "unchanged");
        review.Joined.Should().Be(joined);
        await service.Invoking(value => value.ConfirmApplicationLifecycleAsync(review, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.CancelAudit.Events.Should().BeEmpty();
        f.Adapter.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OriginalSubmittedSourceRevocationInvalidatesLifecycleControlBeforePendingOrRunningStops(bool duringReview)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var source = true;
        var target = new SessionWorkspaceEntry(f.Session, null);
        var first = await service.SubmitQueuedAsync(target, "running source", () => source, Token);
        var second = await service.SubmitQueuedAsync(target, "pending source", () => source, Token);
        ApplicationLifecycleReview? review = null;
        try
        {
            if (duringReview)
            {
                review = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
                    RequestOrigin.LocalUi, () => true, Token);
            }
            source = false;
            if (review is not null)
            {
                service.IsApplicationLifecycleCurrent(review).Should().BeFalse();
                await service.Invoking(value => value.ConfirmApplicationLifecycleAsync(review, Token))
                    .Should().ThrowAsync<InvalidOperationException>();
            }
            else
            {
                await service.Invoking(value => value.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
                    RequestOrigin.LocalUi, () => true, Token)).Should().ThrowAsync<InvalidOperationException>();
            }
            f.CancelAudit.Events.Should().BeEmpty();
            first.Completion.IsCompleted.Should().BeFalse();
            second.Completion.IsCompleted.Should().BeFalse();
            f.Adapter.Calls.Should().Be(1);
        }
        finally
        {
            source = true;
            review?.Dispose();
            f.Adapter.Pending = null;
            provider.SetResult(LateAnswer());
            await first.Completion;
            await second.Completion;
        }
    }

    [Fact]
    public async Task LifecycleReviewIncludesAnAcceptedDirectHostSubmissionWithoutAnOrdinaryPendingLane()
    {
        using var f = new Fixture();
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var submission = service.SubmitOriginalLocalAsync(new(f.Session, null), "direct original", () => true,
            _ => Task.CompletedTask, [], RequestOrigin.LocalUi, Token);
        using var review = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, () => true, Token);
        review.Work.Should().ContainSingle().Which.Description.Should().Be("direct original");
        var joining = service.ConfirmApplicationLifecycleAsync(review, Token);
        joining.IsCompleted.Should().BeFalse();
        provider.SetResult(LateAnswer());
        await joining;
        (await submission).Message.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
        review.Joined.Should().BeTrue();
    }

    [Fact]
    public async Task LifecycleConfirmationCanWithdrawAnAcceptedOriginalStillWaitingForItsPhysicalDispatch()
    {
        using var f = new Fixture();
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        Task? joining = null;
        ApplicationLifecycleReview? review = null;
        service.RunningConversationChanged += status =>
        {
            if (status.Phase != ConversationExecutionPhase.Waiting || joining is not null) { return; }
            joining = StopWaitingAsync();
        };
        async Task StopWaitingAsync()
        {
            review = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
                RequestOrigin.LocalUi, () => true, Token);
            await service.ConfirmApplicationLifecycleAsync(review, Token);
        }
        var submitted = await service.SubmitQueuedAsync(new(f.Session, null), "waiting original", () => true, Token);
        try
        {
            await joining!;
            (await submitted.Completion).RequireReceipt().Task.State.Should().Be(HostTaskState.Cancelled);
            review!.Joined.Should().BeTrue();
            f.Adapter.Calls.Should().Be(0);
        }
        finally { review?.Dispose(); }
    }

    [Fact]
    public async Task LifecycleReviewIncludesAnAlreadyCancellingOriginalAndStillJoinsItsPhysicalResources()
    {
        using var f = new Fixture();
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var target = new SessionWorkspaceEntry(f.Session, null);
        var submitted = await service.SubmitQueuedAsync(target, "original", () => true, Token);
        var running = (await service.ReadRunningConversationAsync(target, () => true, Token))!;
        await service.CancelRunningConversationAsync(running.Target, () => true, Token);
        using var review = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, () => true, Token);
        var joining = service.ConfirmApplicationLifecycleAsync(review, Token);
        joining.IsCompleted.Should().BeFalse();
        provider.SetResult(LateAnswer());
        await joining;
        await submitted.Completion;
        review.Joined.Should().BeTrue();
    }

    [Fact]
    public async Task ExpiredLifecycleReviewCannotLatchAdmissionOrReleaseANewerAttempt()
    {
        using var f = new Fixture();
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        using var expired = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, () => true, Token);
        f.Time.Now = expired.ExpiresAt;
        using var current = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Restart,
            RequestOrigin.LocalUi, () => true, Token);
        expired.Dispose();
        service.IsApplicationLifecycleCurrent(expired).Should().BeFalse();
        service.IsApplicationLifecycleCurrent(current).Should().BeTrue();
        await service.ConfirmApplicationLifecycleAsync(current, Token);
    }

    [Fact]
    public async Task SourceChangeDuringReviewSnapshotReleasesOnlyTheFailedAttemptWithoutStoppingWork()
    {
        using var f = new Fixture();
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var original = f.Session;
        var submitted = await service.SubmitQueuedAsync(new(original, null), "original", () => true, Token);
        f.OnRead = () => f.Session = original with { Generation = new(2) };
        try
        {
            await service.Invoking(value => value.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
                RequestOrigin.LocalUi, () => true, Token)).Should().ThrowAsync<InvalidOperationException>();
            f.CancelAudit.Events.Should().BeEmpty();
            submitted.Completion.IsCompleted.Should().BeFalse();
        }
        finally
        {
            f.OnRead = null;
            f.Session = original;
            provider.SetResult(LateAnswer());
            await submitted.Completion;
        }
        using var fresh = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, () => true, Token);
        fresh.Work.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangedSessionAfterConfirmedTerminalJoinStillBlocksTheApplicationEffect()
    {
        using var f = new Fixture();
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var submitted = await service.SubmitQueuedAsync(new(f.Session, null), "original", () => true, Token);
        using var review = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, () => true, Token);
        service.RunningConversationChanged += status =>
        {
            if (status.Phase == ConversationExecutionPhase.Terminal)
            { f.Metadata = new(f.Session.SessionId, new(1), new("Changed after terminal retention")); }
        };
        var joining = service.ConfirmApplicationLifecycleAsync(review, Token);
        provider.SetResult(LateAnswer());
        await this.Invoking(_ => joining).Should().ThrowAsync<InvalidOperationException>();
        await submitted.Completion;
        review.Joined.Should().BeFalse();
    }

    [Fact]
    public async Task SessionChangedAfterEveryResourceJoinedStillBlocksTheApplicationEffect()
    {
        using var f = new Fixture();
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var submitted = await service.SubmitQueuedAsync(new(f.Session, null), "original", () => true, Token);
        using var review = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, () => true, Token);
        f.OnRead = () =>
        {
            if (!review.Results.IsEmpty) { f.Metadata = new(f.Session.SessionId, new(1), new("Changed after the joins")); }
        };
        var joining = service.ConfirmApplicationLifecycleAsync(review, Token);
        provider.SetResult(LateAnswer());
        await this.Invoking(_ => joining).Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Reviewed session ownership changed during resource joins.*");
        review.Results.Should().ContainSingle().Which.PhysicallyJoined.Should().BeTrue();
        review.Joined.Should().BeFalse();
        (await submitted.Completion).RequireReceipt().Message.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
    }

    [Fact]
    public async Task PrivateControlWithdrawnDuringReviewRefusesWorkWithoutHoldingOrStoppingIt()
    {
        using var f = new Fixture { InspectOverride = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var submitted = await service.SubmitQueuedAsync(new(f.Session, null), "original", () => true, Token);
        // Control is still current when the source is checked and is withdrawn before the work list is disclosed.
        f.RevokeControlAfterReads = 3;

        var refused = await service.Invoking(value => value.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Restart,
            RequestOrigin.LocalUi, () => true, Token)).Should().ThrowAsync<ApplicationLifecycleRefusedException>();

        refused.Which.Reason.Should().Be(ApplicationLifecycleRefusal.PrivateReviewRequired);
        f.CanControl.Should().BeFalse();
        f.CancelAudit.Events.Should().BeEmpty();
        submitted.Completion.IsCompleted.Should().BeFalse();
        f.CanControl = true;
        using (var later = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Restart,
            RequestOrigin.LocalUi, () => true, Token))
        { later.Work.Should().ContainSingle(); }
        provider.SetResult(LateAnswer());
        (await submitted.Completion).RequireReceipt().Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
    }

    [Fact]
    public async Task ExitClosesAfterJoiningAnAnswerWhoseOwnAuthorityLapsedBeforeItsStopCouldBeAccepted()
    {
        using var f = new Fixture();
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.OnRun = () => started.TrySetResult();
        f.Adapter.Pending = provider.Task;
        var readsAfterAudit = -1;
        // Answer authority is an external callback: it passes both post-audit checks, then lapses as the stop is requested.
        var submitted = await service.SubmitQueuedAsync(new(f.Session, null), "original",
            () => readsAfterAudit < 0 || ++readsAfterAudit <= 2, Token);
        await started.Task.WaitAsync(Token);
        using var review = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, () => true, Token);
        var audited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.CancelAudit.OnWrite = value =>
        {
            if (value.Outcome != SecurityAuditOutcome.Succeeded) { return; }
            readsAfterAudit = 0;
            audited.TrySetResult();
        };

        var joining = service.ConfirmApplicationLifecycleAsync(review, Token);
        await audited.Task.WaitAsync(Token);
        provider.SetResult(LateAnswer());
        await joining;
        // Every resource joined, so accepted Exit closes while the original stays unconfirmed for restart recovery.
        review.Joined.Should().BeTrue();
        var original = review.Results.Should().ContainSingle().Subject;
        original.StopAccepted.Should().BeFalse();
        original.PhysicallyJoined.Should().BeFalse();
        original.TerminalState.Should().BeNull();
        (await submitted.Completion).Failure.Should().BeOfType<ConversationSubmissionUnconfirmedException>();
        f.CancelAudit.Events.Select(item => (item.ActionId, item.Outcome)).Should().Equal(
            ("application.lifecycle-stop", SecurityAuditOutcome.Requested), ("application.lifecycle-stop", SecurityAuditOutcome.Succeeded));
        f.Adapter.Calls.Should().Be(1);
    }

    [Fact]
    public async Task LifecycleBarrierFencesActualPendingResumptionAndNaturallyCompletedWorkInvalidatesTheReview()
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var target = new SessionWorkspaceEntry(f.Session, null);
        var first = await service.SubmitQueuedAsync(target, "first", () => true, Token);
        var second = await service.SubmitQueuedAsync(target, "second", () => true, Token);
        using var review = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, () => true, Token);
        f.Adapter.Pending = null;
        provider.SetResult(LateAnswer());
        await first.Completion;
        f.Adapter.Calls.Should().Be(1);
        second.Completion.IsCompleted.Should().BeFalse();
        await service.Invoking(value => value.ResumePendingConversationAsync(target, 0, () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        await service.Invoking(value => value.ConfirmApplicationLifecycleAsync(review, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.CancelAudit.Events.Should().BeEmpty();
        review.Dispose();
        (await second.Completion).RequireReceipt().Task.State.Should().Be(HostTaskState.Succeeded);
        f.Adapter.Calls.Should().Be(2);
    }

    [Fact]
    public async Task LifecycleBarrierCanReviewANewlyRetainedPendingOriginalBeforeItsFirstDispatch()
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        Task<ApplicationLifecycleReview>? reviewing = null;
        var submission = await service.SubmitQueuedAsync(new(f.Session, null), "retained original", () => true, Token,
            accepted: () => reviewing = service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
                RequestOrigin.LocalUi, () => true, Token));
        using var review = await reviewing!;
        review.Work.Should().ContainSingle();
        f.Adapter.Calls.Should().Be(0);
        await service.Invoking(value => value.ConfirmApplicationLifecycleAsync(review, Token))
            .Should().ThrowAsync<InvalidOperationException>("the final acceptance pulse changed the reviewed lane revision");
        f.CancelAudit.Events.Should().BeEmpty();
        review.Dispose();
        (await submission.Completion).RequireReceipt().Task.State.Should().Be(HostTaskState.Succeeded);
        f.Adapter.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData("early-release", false)]
    [InlineData("terminal-readback", false)]
    [InlineData("notification", false)]
    [InlineData("notification", true)]
    [InlineData("notification-and-readback", false)]
    [InlineData("notification-and-readback", true)]
    [InlineData("private-during-join", false)]
    public async Task LifecycleRetainsThePhysicalJoinAcrossReleaseRevocationAndTerminalFailure(string fault, bool terminalAuditFirst)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var target = new SessionWorkspaceEntry(f.Session, null);
        var submission = await service.SubmitQueuedAsync(target, "accepted original", () => true, Token);
        var current = true;
        using var review = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Restart,
            RequestOrigin.LocalUi, () => current, Token);
        if (fault is "terminal-readback" or "notification-and-readback") { f.TerminalReceiptFault = "revision"; }
        using var acceptancePublished = new ManualResetEventSlim();
        using var terminalAuditEntered = new ManualResetEventSlim();
        var failsNotification = fault is "notification" or "notification-and-readback";
        if (failsNotification)
        {
            // Cancellation can resume execution before its acceptance publication. Keep this fault at acceptance, not terminal retention.
            f.OnAudit = audit =>
            {
                if (string.Equals(audit.ActionId, "model.turn", StringComparison.Ordinal)
                    && audit.Outcome != SecurityAuditOutcome.Requested)
                {
                    terminalAuditEntered.Set();
                    acceptancePublished.Wait(TimeSpan.FromSeconds(20), Token).Should().BeTrue();
                }
            };
        }
        var notificationFailures = 0;
        var terminal = new TaskCompletionSource<ConversationExecutionStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Observe(ConversationExecutionStatus status)
        {
            status.Target.Request.Should().Be(submission.Receipt.Message.Request);
            if (status.Phase == ConversationExecutionPhase.Terminal) { terminal.TrySetResult(status); }
            if (failsNotification && status.Phase == ConversationExecutionPhase.Cancelling
                && Interlocked.CompareExchange(ref notificationFailures, 1, 0) == 0)
            {
                try
                {
                    if (terminalAuditFirst)
                    { terminalAuditEntered.Wait(TimeSpan.FromSeconds(20), Token).Should().BeTrue(); }
                    throw new IOException("Synthetic observer failure after accepted stop.");
                }
                finally { acceptancePublished.Set(); }
            }
        }
        service.RunningConversationChanged += Observe;
        try
        {
            var joining = service.ConfirmApplicationLifecycleAsync(review, Token);
            joining.IsCompleted.Should().BeFalse();
            review.StopAccepted.Should().BeTrue();
            if (fault is "early-release") { review.Dispose(); }
            if (fault is "private-during-join") { current = false; }
            await service.Invoking(value => value.SubmitQueuedAsync(target, "must not escape the join", () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>();
            submission.Completion.IsCompleted.Should().BeFalse();
            host.IsQuiescent.Should().BeFalse();
            provider.SetResult(LateAnswer());
            await this.Invoking(_ => joining).Should().ThrowAsync<Exception>();
            var completed = await submission.Completion;
            review.Joined.Should().BeFalse();
            f.Adapter.Calls.Should().Be(1);
            host.IsQuiescent.Should().BeTrue();
            Volatile.Read(ref notificationFailures).Should().Be(failsNotification ? 1 : 0);
            review.Dispose();
            current = true;
            if (fault is "terminal-readback" or "notification-and-readback")
            {
                completed.Failure.Should().BeOfType<ConversationSubmissionUnconfirmedException>();
                terminal.Task.IsCompleted.Should().BeFalse();
                review.Results.Should().ContainSingle().Which.Should().Be(
                    new AllWorkStopResult.Original(submission.Receipt.Message.Request, true, false, null));
                // The joined original's exact terminal is durable although its returned receipt was wrong: a fresh review reconciles it without retry.
                var durable = f.PendingRecords[submission.Receipt.Message.Request.RequestId];
                durable.Task.IsTerminal.Should().BeTrue();
                using var fresh = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
                    RequestOrigin.LocalUi, () => true, Token);
                fresh.Work.Should().BeEmpty();
                await service.ConfirmApplicationLifecycleAsync(fresh, Token);
                fresh.Joined.Should().BeTrue();
                f.PendingRecords[submission.Receipt.Message.Request.RequestId].Should().Be(durable);
                f.Adapter.Calls.Should().Be(1);
            }
            else
            {
                var receipt = completed.RequireReceipt();
                receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
                receipt.Message.Reason.Should().Be(ModelTurnReason.CallerCancelled);
                receipt.Message.AssistantResponse.Should().BeNull();
                receipt.Task.State.Should().Be(HostTaskState.Unknown);
                if (fault is "notification")
                {
                    receipt.Message.Request.Should().Be(submission.Receipt.Message.Request);
                    receipt.Message.Body.Should().Be(submission.Receipt.Message.Body);
                    receipt.Message.Revision.Should().Be(3);
                    receipt.Message.Execution.Should().NotBeNull();
                    receipt.Task.Revision.Value.Should().Be(3);
                    (await f.ReadTaskAsync(target.Authority.SessionId, receipt.Task.Request.TaskId, Token))!.Task.Should().Be(receipt.Task);
                }
                var notification = await terminal.Task.WaitAsync(TimeSpan.FromSeconds(20), Token);
                notification.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
                notification.TaskState.Should().Be(HostTaskState.Unknown);
                review.Results.Should().ContainSingle().Which.Should().Be(
                    new AllWorkStopResult.Original(receipt.Message.Request, true, true, HostTaskState.Unknown));
                using var fresh = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
                    RequestOrigin.LocalUi, () => true, Token);
                fresh.Work.Should().BeEmpty();
                await service.ConfirmApplicationLifecycleAsync(fresh, Token);
                fresh.Joined.Should().BeTrue();
            }
        }
        finally
        {
            acceptancePublished.Set();
            provider.TrySetResult(LateAnswer());
            await submission.Completion;
            service.RunningConversationChanged -= Observe;
            f.OnAudit = null;
            review.Dispose();
        }
    }

    [Fact]
    public async Task ExitStopsRunningAndWaitingWorkAndClosesPastAnUnconfirmedTerminal()
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var target = new SessionWorkspaceEntry(f.Session, null);
        var running = await service.SubmitQueuedAsync(target, "running original", () => true, Token);
        var waiting = await service.SubmitQueuedAsync(target, "waiting follow-up", () => true, Token);
        using var review = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, () => true, Token);
        review.Work.Should().HaveCount(2);
        f.TerminalReceiptFault = "revision";

        var joining = service.ConfirmApplicationLifecycleAsync(review, Token);
        review.StopAccepted.Should().BeTrue();
        await service.Invoking(value => value.SubmitQueuedAsync(target, "must not escape the exit", () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        provider.SetResult(LateAnswer());
        await joining;

        review.Joined.Should().BeTrue();
        host.IsQuiescent.Should().BeTrue();
        f.Adapter.Calls.Should().Be(1);
        (await running.Completion).Failure.Should().BeOfType<ConversationSubmissionUnconfirmedException>();
        var follow = (await waiting.Completion).RequireReceipt();
        follow.Message.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
        follow.Message.AssistantResponse.Should().BeNull();
        review.Results.Should().Contain(new AllWorkStopResult.Original(running.Receipt.Message.Request, true, false, null));
        f.CancelAudit.Events.Should().Contain(item => item.ActionId == "application.lifecycle-stop");
        review.Dispose();
        // The durable terminal record reconciles the unconfirmed outcome later without replay; Exit keeps closing.
        using var again = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, () => true, Token);
        again.Work.Should().BeEmpty();
        await service.ConfirmApplicationLifecycleAsync(again, Token);
        again.Joined.Should().BeTrue();
        f.Adapter.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData("durable-terminal", true)]
    [InlineData("not-retained", false)]
    [InlineData("session-changed", false)]
    public async Task LaterLifecycleReviewReconcilesOnlyAJoinedOriginalWhoseExactTerminalIsDurable(string fault, bool reconciles)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var target = new SessionWorkspaceEntry(f.Session, null);
        var submission = await service.SubmitQueuedAsync(target, "accepted original", () => true, Token);
        if (fault is "not-retained") { f.BeforeExecutionComplete = () => throw new IOException("Synthetic terminal retention failure."); }
        else { f.TerminalReceiptFault = "revision"; }
        var session = f.Session;
        try
        {
            provider.SetResult(LateAnswer());
            var completed = await submission.Completion;
            completed.Failure.Should().NotBeNull();
            host.IsQuiescent.Should().BeTrue();
            f.TerminalReceiptFault = null;
            f.BeforeExecutionComplete = null;
            if (fault is "session-changed") { f.Session = f.Session with { Generation = new(2) }; }
            var request = submission.Receipt.Message.Request;
            var durable = f.PendingRecords[request.RequestId];
            durable.Task.IsTerminal.Should().Be(fault is not "not-retained");
            if (reconciles)
            {
                using var fresh = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
                    RequestOrigin.LocalUi, () => true, Token);
                fresh.Work.Should().BeEmpty();
                await service.ConfirmApplicationLifecycleAsync(fresh, Token);
                fresh.Joined.Should().BeTrue();
            }
            else
            {
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    (await service.Invoking(value => value.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Restart,
                        RequestOrigin.LocalUi, () => true, Token)).Should().ThrowAsync<ApplicationLifecycleRefusedException>())
                        .Which.Reason.Should().Be(ApplicationLifecycleRefusal.UnconfirmedEarlierWork);
                    // Exit is not vetoed by the earlier unconfirmed outcome, which stays unconfirmed and unreplayed.
                    using var exit = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
                        RequestOrigin.LocalUi, () => true, Token);
                    exit.Work.Should().BeEmpty();
                    await service.ConfirmApplicationLifecycleAsync(exit, Token);
                    exit.Joined.Should().BeTrue();
                }
            }
            f.PendingRecords[request.RequestId].Should().Be(durable);
            f.Adapter.Calls.Should().Be(1);
            f.CancelAudit.Events.Should().BeEmpty();
        }
        finally
        {
            f.Session = session;
            provider.TrySetResult(LateAnswer());
        }
    }

    [Theory]
    [InlineData("readback-fails", ApplicationLifecycleRefusal.UnconfirmedEarlierWork)]
    [InlineData("revoked-during-readback", ApplicationLifecycleRefusal.SourceNotCurrent)]
    [InlineData("private-during-readback", ApplicationLifecycleRefusal.UnconfirmedEarlierWork)]
    public async Task UnconfirmedOriginalReconcilesOnlyFromACompleteReadbackUnderUnchangedAuthority(
        string fault, ApplicationLifecycleRefusal refusal)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var submission = await service.SubmitQueuedAsync(new(f.Session, null), "accepted original", () => true, Token);
        f.TerminalReceiptFault = "revision";
        var admitted = true;
        try
        {
            provider.SetResult(LateAnswer());
            (await submission.Completion).Failure.Should().NotBeNull();
            f.TerminalReceiptFault = null;
            var durable = f.PendingRecords[submission.Receipt.Message.Request.RequestId];
            f.BeforeTaskRead = () =>
            {
                switch (fault)
                {
                    case "readback-fails": throw new IOException("Synthetic reconciliation readback failure.");
                    case "revoked-during-readback": admitted = false; break;
                    default:
                        f.CanControl = false;
                        f.CanReviewApplicationExit = true;
                        break;
                }
                return Task.CompletedTask;
            };
            if (fault is "private-during-readback")
            {
                // Exit still reviews while conversations are hidden; the unreconciled outcome no longer vetoes it.
                using var exit = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
                    RequestOrigin.LocalUi, () => admitted, Token);
                exit.Work.Should().BeEmpty();
            }
            else
            {
                (await service.Invoking(value => value.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Restart,
                    RequestOrigin.LocalUi, () => admitted, Token)).Should().ThrowAsync<ApplicationLifecycleRefusedException>())
                    .Which.Reason.Should().Be(refusal);
            }
            f.BeforeTaskRead = null;
            admitted = true;
            f.CanControl = true;
            using var fresh = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
                RequestOrigin.LocalUi, () => admitted, Token);
            fresh.Work.Should().BeEmpty();
            f.PendingRecords[submission.Receipt.Message.Request.RequestId].Should().Be(durable);
            f.Adapter.Calls.Should().Be(1);
            f.CancelAudit.Events.Should().BeEmpty();
        }
        finally
        {
            f.BeforeTaskRead = null;
            f.CanControl = true;
            provider.TrySetResult(LateAnswer());
        }
    }

    [Theory]
    [InlineData("source")]
    [InlineData("control")]
    [InlineData("session")]
    [InlineData("task")]
    [InlineData("released")]
    [InlineData("audit-request")]
    [InlineData("audit-outcome")]
    [InlineData("audit-revocation")]
    [InlineData("foreign-host")]
    [InlineData("manual-stop")]
    public async Task ChangedOrUnauditedLifecycleReviewDoesNotStopOrReplayAcceptedOriginals(string fault)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var target = new SessionWorkspaceEntry(f.Session, null);
        var first = await service.SubmitQueuedAsync(target, "accepted original", () => true, Token);
        var live = true;
        using var review = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, () => live, Token);
        var task = f.Task;
        var session = f.Session;
        var retained = f.PendingRecords[first.Receipt.Message.Request.RequestId];
        if (fault is "source") { live = false; }
        if (fault is "control") { f.ControlRevision++; }
        if (fault is "session") { f.Session = f.Session with { Generation = new(2) }; }
        if (fault is "task")
        {
            f.PendingRecords[first.Receipt.Message.Request.RequestId] = retained with
            { Task = new(retained.Task.Request, new(99), retained.Task.State) };
        }
        if (fault is "released") { review.Dispose(); }
        if (fault is "audit-request") { f.CancelAudit.FailAt = 0; }
        if (fault is "audit-outcome") { f.CancelAudit.FailAt = 1; }
        if (fault is "audit-revocation") { f.CancelAudit.OnWrite = _ => live = false; }
        if (fault is "manual-stop")
        {
            var running = (await service.ReadRunningConversationAsync(target, () => true, Token))!;
            await service.CancelRunningConversationAsync(running.Target, () => true, Token);
        }
        await using var foreign = f.ConversationService(host, execution: host);
        try
        {
            await (fault is "foreign-host" ? foreign : service)
                .Invoking(value => value.ConfirmApplicationLifecycleAsync(review, Token)).Should().ThrowAsync<Exception>();
            review.Joined.Should().BeFalse();
            first.Completion.IsCompleted.Should().BeFalse();
            f.Adapter.Calls.Should().Be(1);
        }
        finally
        {
            f.Task = task;
            f.Session = session;
            f.PendingRecords[first.Receipt.Message.Request.RequestId] = retained;
            review.Dispose();
            provider.SetResult(LateAnswer());
            await first.Completion;
        }
    }

    [Theory]
    [InlineData("operation")]
    [InlineData("origin")]
    [InlineData("source")]
    [InlineData("private")]
    [InlineData("disposed")]
    [InlineData("held")]
    public async Task LifecycleReviewCannotInventAdmissionOrCleanUpUnknownWork(string fault)
    {
        using var f = new Fixture();
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        if (fault is "private") { f.CanControl = false; }
        if (fault is "disposed") { await service.DisposeAsync(); }
        using var held = fault is "held" ? await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, () => true, Token) : null;
        var refused = await service.Invoking(value => value.ReviewApplicationLifecycleAsync(
            fault is "operation" ? (ApplicationLifecycleOperation)99 : ApplicationLifecycleOperation.Exit,
            fault is "origin" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi, () => fault is not "source", Token))
            .Should().ThrowAsync<Exception>();
        if (fault is "disposed" or "held")
        {
            refused.Which.Should().BeOfType<ApplicationLifecycleRefusedException>().Which.Reason.Should().Be(
                fault is "held" ? ApplicationLifecycleRefusal.ReviewActive : ApplicationLifecycleRefusal.ConversationsClosed);
        }
        f.Adapter.Calls.Should().Be(0);
        f.CancelAudit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task LifecycleReviewRejectsARequestStillInsideOriginalAdmissionWithoutStoppingIt()
    {
        using var f = new Fixture();
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var submission = service.SubmitQueuedAsync(new(f.Session, null), "preparing", () => true, Token,
            validateSource: async _ => { entered.TrySetResult(); await release.Task; });
        await entered.Task;
        await service.Invoking(value => value.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
            RequestOrigin.LocalUi, () => true, Token)).Should().ThrowAsync<InvalidOperationException>();
        f.Adapter.Calls.Should().Be(0);
        release.SetResult();
        await (await submission).Completion;
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, false, false)]
    [InlineData(RequestOrigin.ActivatedVoice, false, false)]
    [InlineData(RequestOrigin.LocalUi, true, false)]
    [InlineData(RequestOrigin.ActivatedVoice, true, false)]
    [InlineData(RequestOrigin.LocalUi, true, true)]
    [InlineData(RequestOrigin.ActivatedVoice, true, true)]
    public async Task LifecycleReviewDoesNotStopSubmittedWorkAndConfirmationJoinsThePhysicalOriginal(
        RequestOrigin origin, bool overlappingCompletions, bool terminalReadbackFault)
    {
        using var f = new Fixture(origin) { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var target = new SessionWorkspaceEntry(f.Session, null);
        var first = await service.SubmitQueuedAsync(target, "running original", () => true, Token, origin: origin);
        var second = await service.SubmitQueuedAsync(target, "queued original", () => true, Token, origin: origin);
        var executionCompleting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var pendingCompleted = new ManualResetEventSlim();
        ConversationSubmissionReceipt? pendingTerminal = null;
        if (overlappingCompletions)
        {
            f.BeforeSubmissionComplete = _ => executionCompleting.Task;
            f.BeforeExecutionComplete = () =>
            {
                Kora.Core.Diagnostics.HostActivity.RequireCurrent().Request.Should().Be(first.Receipt.Message.Request);
                executionCompleting.TrySetResult();
                pendingCompleted.Wait(TimeSpan.FromSeconds(20), Token).Should().BeTrue();
            };
            service.SubmittedConversationCompleted += (workspace, completion) =>
            {
                if (completion.Receipt?.Message.Request != second.Receipt.Message.Request) { return; }
                workspace.Should().Be(target);
                pendingTerminal = completion.RequireReceipt();
                pendingCompleted.Set();
            };
        }
        try
        {
            using (var cancelled = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit,
                origin, () => true, Token))
            {
                cancelled.Work.Should().HaveCount(2);
                f.CancelAudit.Events.Should().BeEmpty();
                first.Completion.IsCompleted.Should().BeFalse();
                second.Completion.IsCompleted.Should().BeFalse();
                await service.Invoking(value => value.SubmitQueuedAsync(target, "not accepted", () => true, Token, origin: origin))
                    .Should().ThrowAsync<InvalidOperationException>();
            }
            f.Adapter.Calls.Should().Be(1);
            first.Completion.IsCompleted.Should().BeFalse();
            using var confirmed = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Restart,
                origin, () => true, Token);
            confirmed.Work.Select(value => value.Request).Should().BeEquivalentTo(
                [first.Receipt.Message.Request, second.Receipt.Message.Request]);
            if (terminalReadbackFault) { f.TerminalReceiptFault = "revision"; }
            var stopped = service.ConfirmApplicationLifecycleAsync(confirmed, Token);
            stopped.IsCompleted.Should().BeFalse("cancellation is not a physical provider join");
            f.Adapter.Calls.Should().Be(1);
            first.Completion.IsCompleted.Should().BeFalse();
            host.IsQuiescent.Should().BeFalse();
            provider.SetResult(LateAnswer());
            if (terminalReadbackFault)
            {
                await this.Invoking(_ => stopped).Should().ThrowAsync<InvalidOperationException>()
                    .WithMessage("Submitted work release or terminal retention is unconfirmed. No application effect is permitted.");
                (await first.Completion).Receipt.Should().BeNull();
                (await first.Completion).Failure.Should().BeOfType<ConversationSubmissionUnconfirmedException>();
                (await second.Completion).RequireReceipt().Should().Be(pendingTerminal);
                confirmed.Joined.Should().BeFalse();
                confirmed.Results.Single(value => value.Request == first.Receipt.Message.Request)
                    .Should().Be(new AllWorkStopResult.Original(first.Receipt.Message.Request, true, false, null));
                host.IsQuiescent.Should().BeTrue();
                confirmed.Dispose();
                var fresh = service.Invoking(value => value.ReviewApplicationLifecycleAsync(
                    ApplicationLifecycleOperation.Restart, origin, () => true, Token));
                if (overlappingCompletions)
                {
                    // Only the joined running original is unconfirmed and its exact terminal is durable, so it reconciles.
                    using var reconciled = (await fresh.Should().NotThrowAsync()).Subject;
                    reconciled.Work.Should().BeEmpty();
                }
                else
                {
                    (await fresh.Should().ThrowAsync<ApplicationLifecycleRefusedException>())
                        .Which.Reason.Should().Be(ApplicationLifecycleRefusal.UnconfirmedEarlierWork);
                }
                f.Adapter.Calls.Should().Be(1);
                f.PendingRecords.Values.Should().OnlyContain(value => value.Message.AssistantResponse == null);
                return;
            }
            await stopped;
            confirmed.Joined.Should().BeTrue();
            var firstTerminal = (await first.Completion).RequireReceipt();
            var secondTerminal = (await second.Completion).RequireReceipt();
            firstTerminal.Message.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
            secondTerminal.Message.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
            firstTerminal.Message.Request.Should().Be(first.Receipt.Message.Request);
            secondTerminal.Message.Request.Should().Be(second.Receipt.Message.Request);
            firstTerminal.Message.Body.Should().Be("running original");
            secondTerminal.Message.Body.Should().Be("queued original");
            firstTerminal.Message.Execution.Should().Be(f.Adapter.Provenance);
            firstTerminal.Task.Should().Be(new HostTaskRecord(first.Receipt.Message.Request, new(3), HostTaskState.Unknown));
            secondTerminal.Task.Should().Be(new HostTaskRecord(second.Receipt.Message.Request, new(2), HostTaskState.Cancelled));
            confirmed.Results.Should().BeEquivalentTo(
                [new AllWorkStopResult.Original(first.Receipt.Message.Request, true, true, HostTaskState.Unknown),
                    new AllWorkStopResult.Original(second.Receipt.Message.Request, true, true, HostTaskState.Cancelled)]);
            host.IsQuiescent.Should().BeTrue();
            f.ExecutionStarts.Should().Be(1);
            f.ExecutionCompletions.Should().Be(1);
            f.CancelAudit.Events.Should().HaveCount(4);
            for (var index = 0; index < f.CancelAudit.Events.Count; index += 2)
            {
                var requested = f.CancelAudit.Events[index];
                requested.Outcome.Should().Be(SecurityAuditOutcome.Requested);
                f.CancelAudit.Events[index + 1].Should().BeEquivalentTo(
                    requested.WithOutcome(SecurityAuditOutcome.Succeeded));
                f.CancelAudit.Contexts[index].Origin.Should().Be(origin);
                f.CancelAudit.Contexts[index + 1].Should().Be(f.CancelAudit.Contexts[index]);
            }
            if (overlappingCompletions)
            {
                pendingTerminal.Should().Be((await second.Completion).RequireReceipt());
                pendingTerminal!.Task.State.Should().Be(HostTaskState.Cancelled);
                pendingTerminal.Task.Revision.Value.Should().Be(2);
            }
            f.PendingRecords.Values.Should().OnlyContain(value => value.Message.AssistantResponse == null);
            await service.Invoking(value => value.ConfirmApplicationLifecycleAsync(confirmed, Token))
                .Should().ThrowAsync<InvalidOperationException>();
        }
        finally
        {
            executionCompleting.TrySetResult();
            pendingCompleted.Set();
            provider.TrySetResult(LateAnswer());
            await Task.WhenAll(first.Completion, second.Completion);
        }
    }
}
