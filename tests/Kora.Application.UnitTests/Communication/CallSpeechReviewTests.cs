using AwesomeAssertions;
using System.Diagnostics;
using Kora.Application.Communication;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;
using Kora.Application.Configuration;
using CallSettingsVoiceReview = Kora.Application.Communication.CallVoiceActivationReview.CallSettingsVoiceReview;

namespace Kora.Application.UnitTests.Communication;

[Collection("Host tracing")]
public sealed class CallSpeechReviewTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => string.Equals(source.Name, "Kora.Application", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };

    public CallSpeechReviewTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();

    [Theory]
    [InlineData(InCallFeedbackCommand.SpokenApprovalsId)]
    [InlineData(InCallFeedbackCommand.SpokenAlwaysApprovalsId)]
    [InlineData(InCallFeedbackCommand.VoiceActivationId)]
    public void ExactVoiceSettingTokenAllowsOneTargetAndOneCommit(string id)
    {
        using var policy = new CallCommunicationPolicy(new Source(CallState.Clear));
        var saved = new CallAwareSettings(true, false);
        policy.LoadSettings(saved);
        var desired = id switch
        {
            InCallFeedbackCommand.SpokenApprovalsId => saved with { AllowSpokenApprovalsDuringCalls = true },
            InCallFeedbackCommand.SpokenAlwaysApprovalsId => saved with { AllowSpokenAlwaysApprovalsDuringCalls = true },
            _ => saved with { AllowVoiceActivationDuringCalls = true },
        };
        using var input = Input(RequestOrigin.ActivatedVoice);
        var review = new CallSettingsVoiceReview(policy, policy.Current, saved, desired, id, () => true, new Clock());
        review.CompleteReadback();
        review.Confirm(id).Should().BeFalse("the same input cannot confirm its own readback");
        using var confirmation = Input(RequestOrigin.ActivatedVoice);
        review.Confirm(id).Should().BeTrue();
        var writes = 0;
        policy.SetReviewedVoiceSettings(review, RequestOrigin.ActivatedVoice, value => { writes++; value.Should().Be(desired); return true; })
            .Should().Be(CallMutationOutcome.Applied);
        policy.SetReviewedVoiceSettings(review, RequestOrigin.ActivatedVoice, _ => { writes++; return true; })
            .Should().Be(CallMutationOutcome.ExactReviewUnavailable);
        writes.Should().Be(1);
        policy.Current.Settings.Should().Be(desired);
    }

    [Theory]
    [InlineData("unread")]
    [InlineData("expired")]
    [InlineData("wrong-target")]
    [InlineData("native-confirm")]
    [InlineData("origin")]
    [InlineData("two-settings")]
    [InlineData("unknown-target")]
    [InlineData("wrong-owner")]
    public void InvalidVoiceSettingTokenCannotPersistOrRelabel(string failure)
    {
        using var policy = new CallCommunicationPolicy(new Source(CallState.Clear));
        using var other = new CallCommunicationPolicy(new Source(CallState.Clear));
        var desired = policy.Current.Settings with { AllowSpokenApprovalsDuringCalls = true };
        if (failure is "two-settings") { desired = desired with { AllowSpokenAlwaysApprovalsDuringCalls = true }; }
        var time = new Clock();
        using var input = Input(failure is "origin" ? RequestOrigin.HostSystem : RequestOrigin.ActivatedVoice);
        var id = failure is "unknown-target" ? "calls.unknown" : InCallFeedbackCommand.SpokenApprovalsId;
        var review = new CallSettingsVoiceReview(policy, policy.Current, null, desired, id, () => true, time);
        if (failure is not "unread") { review.CompleteReadback(); }
        if (failure is "expired") { time.Advance(TimeSpan.FromMinutes(2)); }
        using var confirmation = Input(failure is "native-confirm" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice);
        review.Confirm(failure is "wrong-target" ? InCallFeedbackCommand.VoiceActivationId : id);
        var writes = 0;
        (failure is "wrong-owner" ? other : policy).SetReviewedVoiceSettings(review, RequestOrigin.ActivatedVoice,
            _ => { writes++; return true; }).Should().Be(CallMutationOutcome.ExactReviewUnavailable);
        writes.Should().Be(0);
    }

    [Theory]
    [InlineData(CallState.Active, true, CallMutationOutcome.OriginDenied)]
    [InlineData(CallState.Suspected, true, CallMutationOutcome.OriginDenied)]
    [InlineData(CallState.Unknown, true, CallMutationOutcome.OriginDenied)]
    [InlineData(CallState.Active, false, CallMutationOutcome.Applied)]
    [InlineData(CallState.Clear, true, CallMutationOutcome.Applied)]
    public void VoiceSettingCommitCannotBootstrapProtectedCallPermission(CallState state, bool enabling, CallMutationOutcome expected)
    {
        using var policy = new CallCommunicationPolicy(new Source(state));
        var saved = CallAwareSettings.Default with { AllowSpokenApprovalsDuringCalls = !enabling };
        policy.LoadSettings(saved);
        using var input = Input(RequestOrigin.ActivatedVoice);
        var review = new CallSettingsVoiceReview(policy, policy.Current, saved,
            saved with { AllowSpokenApprovalsDuringCalls = enabling }, InCallFeedbackCommand.SpokenApprovalsId, () => true, new Clock());
        review.CompleteReadback();
        using var confirmation = Input(RequestOrigin.ActivatedVoice);
        review.Confirm(InCallFeedbackCommand.SpokenApprovalsId).Should().BeTrue();
        var writes = 0;
        policy.SetReviewedVoiceSettings(review, RequestOrigin.ActivatedVoice, _ => { writes++; return true; }).Should().Be(expected);
        writes.Should().Be(expected == CallMutationOutcome.Applied ? 1 : 0);
    }

    [Theory]
    [InlineData("stale", CallMutationOutcome.StaleObservation)]
    [InlineData("disposed", CallMutationOutcome.HostUnavailable)]
    [InlineData("hold", CallMutationOutcome.HostUnavailable)]
    [InlineData("persistence", CallMutationOutcome.PersistenceFailed)]
    [InlineData("post-save", CallMutationOutcome.HostUnavailable)]
    [InlineData("unchanged", CallMutationOutcome.Unchanged)]
    public void VoiceSettingCommitRevalidatesAndDoesNotClaimUnconfirmedWrites(string failure, CallMutationOutcome expected)
    {
        var source = new Source(CallState.Clear);
        using var policy = new CallCommunicationPolicy(source);
        var eligible = true;
        using var input = Input(RequestOrigin.ActivatedVoice);
        var desired = policy.Current.Settings with { AllowSpokenApprovalsDuringCalls = failure is not "unchanged" };
        var review = new CallSettingsVoiceReview(policy, policy.Current, null, desired,
            InCallFeedbackCommand.SpokenApprovalsId, () => eligible, new Clock());
        review.CompleteReadback();
        using var confirmation = Input(RequestOrigin.ActivatedVoice);
        review.Confirm(InCallFeedbackCommand.SpokenApprovalsId).Should().BeTrue();
        if (failure is "stale") { source.Set(CallState.Unavailable); }
        if (failure is "disposed") { policy.Dispose(); }
        if (failure is "hold") { policy.HoldManualControlEvidenceUnavailable(); }
        policy.SetReviewedVoiceSettings(review, RequestOrigin.ActivatedVoice, _ =>
        {
            if (failure is "post-save") { eligible = false; }
            return failure is not "persistence";
        }).Should().Be(expected);
        policy.Current.Settings.AllowSpokenApprovalsDuringCalls.Should().BeFalse();
    }

    [Fact]
    public void VoiceSpeechLeaseRequiresCompletedReadbackAndSameVoiceConfirmation()
    {
        using var policy = new CallCommunicationPolicy(new Source(CallState.Active));
        using var input = Input(RequestOrigin.ActivatedVoice);
        using var review = new CallSpeechReview(policy, new Clock(), new(Guid.NewGuid(), 1, policy.Current.Revision),
            "Exact answer.", new("speaker", "Speaker"), () => true, voiceReview: true);
        review.Available.Should().BeFalse();
        using (var confirmation = Input(RequestOrigin.ActivatedVoice, input.Request.SessionId))
        { FluentActions.Invoking(() => review.Confirm()).Should().Throw<InvalidOperationException>(); }
        review.CompleteVoiceReadback();
        review.Available.Should().BeTrue();
        using (var native = Input(session: input.Request.SessionId))
        { FluentActions.Invoking(() => review.Confirm()).Should().Throw<InvalidOperationException>(); }
        using var voice = Input(RequestOrigin.ActivatedVoice, input.Request.SessionId);
        using var lease = review.Confirm();
        lease.Text.Should().Be("Exact answer.");
    }

    [Theory]
    [InlineData("native")]
    [InlineData("different-input")]
    [InlineData("retired")]
    [InlineData("activation")]
    [InlineData("foreign-origin")]
    public void VoiceSpeechReadbackCannotPublishStaleOrRelabelledAuthority(string failure)
    {
        using var policy = new CallCommunicationPolicy(new Source(CallState.Active));
        using var input = Input(failure is "native" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice);
        using var review = new CallSpeechReview(policy, new Clock(), new(Guid.NewGuid(), 1, policy.Current.Revision),
            "Exact answer.", new("speaker", "Speaker"), () => true, voiceReview: failure is not "native");
        if (failure is "retired") { review.Dispose(); }
        if (failure is "activation")
        { policy.LoadSettings(policy.Current.Settings with { AllowVoiceActivationDuringCalls = false }); }
        using var different = failure is "different-input" or "foreign-origin"
            ? Input(failure is "foreign-origin" ? RequestOrigin.HostSystem : RequestOrigin.ActivatedVoice) : null;
        FluentActions.Invoking(review.CompleteVoiceReadback).Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("unknown-target")]
    [InlineData("speech-target")]
    [InlineData("native-origin")]
    [InlineData("unknown-state")]
    [InlineData("ineligible")]
    public void VoiceSettingsPreflightRejectsUnsupportedOrUnavailableAuthority(string failure)
    {
        using var policy = new CallCommunicationPolicy(new Source(failure is "unknown-state" ? (CallState)999 : CallState.Clear));
        using var input = Input(RequestOrigin.ActivatedVoice);
        var id = failure switch
        {
            "unknown-target" => "calls.unknown",
            "speech-target" => InCallFeedbackCommand.SpeechOnceId,
            _ => InCallFeedbackCommand.SpokenApprovalsId,
        };
        var review = new CallSettingsVoiceReview(policy, policy.Current, null, policy.Current.Settings, id,
            () => failure is not "ineligible", new Clock());
        policy.CheckVoiceSettingsMutation(review, failure is "native-origin" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice)
            .Should().Be(failure is "ineligible" ? CallMutationOutcome.HostUnavailable : CallMutationOutcome.OriginDenied);
    }

    [Theory]
    [InlineData(false, false, true, CallMutationOutcome.OriginDenied)]
    [InlineData(true, false, true, CallMutationOutcome.OriginDenied)]
    [InlineData(false, true, true, CallMutationOutcome.OriginDenied)]
    [InlineData(true, true, true, CallMutationOutcome.Unchanged)]
    [InlineData(false, true, false, CallMutationOutcome.Applied)]
    public void VoiceAlwaysSettingRequiresBothExistingApprovalFlagsDuringProtection(
        bool approvals, bool always, bool desired, CallMutationOutcome expected)
    {
        using var policy = new CallCommunicationPolicy(new Source(CallState.Active));
        var saved = CallAwareSettings.Default with
        { AllowSpokenApprovalsDuringCalls = approvals, AllowSpokenAlwaysApprovalsDuringCalls = always };
        policy.LoadSettings(saved);
        using var input = Input(RequestOrigin.ActivatedVoice);
        var review = new CallSettingsVoiceReview(policy, policy.Current, saved,
            saved with { AllowSpokenAlwaysApprovalsDuringCalls = desired }, InCallFeedbackCommand.SpokenAlwaysApprovalsId,
            () => true, new Clock());
        review.CompleteReadback();
        using var confirmation = Input(RequestOrigin.ActivatedVoice);
        review.Confirm(InCallFeedbackCommand.SpokenAlwaysApprovalsId).Should().BeTrue();
        policy.SetReviewedVoiceSettings(review, RequestOrigin.ActivatedVoice, _ => true).Should().Be(expected);
    }

    [Theory]
    [InlineData(CallState.Active)]
    [InlineData(CallState.Suspected)]
    [InlineData(CallState.Unknown)]
    public async Task ExactReviewAllowsOnlyOneStartAndLeavesOrdinaryProtectionUnchanged(CallState state)
    {
        using var policy = new CallCommunicationPolicy(new Source(state));
        using var input = Input();
        using var review = Review(policy);
        review.Available.Should().BeTrue();
        review.Request.Should().Be(input.Request);
        using var confirmation = Input(session: input.Request.SessionId);
        using var lease = review.Confirm();
        confirmation.Activity!.Links.Should().Contain(link => link.Context == input.Activity!.Context);
        review.Available.Should().BeFalse();
        lease.Target.Should().Be(review.Target);
        lease.Output.Should().Be(review.Output);
        lease.Text.Should().Be("Exact answer.");
        lease.IsPlaybackCurrent.Should().BeFalse();
        var starts = 0;
        Task Start() { Interlocked.Increment(ref starts); return Task.CompletedTask; }
        await policy.StartSpeech(Start, () => true);
        var attempts = Enumerable.Range(0, 16).Select(_ => Task.Run(
            () => policy.StartReviewedSpeech(lease, lease.Text, Start, () => true), TestContext.Current.CancellationToken));
        await Task.WhenAll(attempts);
        starts.Should().Be(1);
        lease.IsPlaybackCurrent.Should().BeTrue();
        policy.Current.SuppressSpeech.Should().BeTrue();
        policy.Current.Settings.Should().Be(CallAwareSettings.Default);
        policy.Current.Revision.Should().Be(0);
        lease.Dispose();
        lease.IsPlaybackCurrent.Should().BeFalse();
    }

    [Theory]
    [InlineData(RequestOrigin.ActivatedVoice)]
    [InlineData(RequestOrigin.HostSystem)]
    public void OriginalVoiceAndUnknownOriginCannotCreateOrConfirmAReview(RequestOrigin origin)
    {
        using var policy = new CallCommunicationPolicy(new Source(CallState.Active));
        using var input = Input();
        using var review = Review(policy);
        using var foreign = Input(origin, input.Request.SessionId);
        FluentActions.Invoking(() => Review(policy)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => review.Confirm()).Should().Throw<InvalidOperationException>()
            .WithMessage("Call speech exceptions require original local UI input*");
        review.Available.Should().BeTrue("denied foreign input does not relabel or replace the original UI review");
    }

    [Theory]
    [InlineData("same-request")]
    [InlineData("other-session")]
    [InlineData("invocation")]
    [InlineData("stopped")]
    [InlineData("completed")]
    [InlineData("no-host")]
    public void ConfirmationRequiresSeparateLiveOriginalInputInTheExactSession(string change)
    {
        using var policy = new CallCommunicationPolicy(new Source(CallState.Active));
        using var input = Input();
        using var review = Review(policy);
        if (change is "same-request")
        { FluentActions.Invoking(() => review.Confirm()).Should().Throw<InvalidOperationException>(); return; }
        if (change is "no-host")
        {
            using var unrelated = new System.Diagnostics.Activity("unrelated").Start();
            FluentActions.Invoking(() => review.Confirm()).Should().Throw<InvalidOperationException>();
            return;
        }
        var request = new HostRequest(new(Guid.NewGuid()),
            change is "other-session" ? new(Guid.NewGuid()) : input.Request.SessionId,
            new(Guid.NewGuid()), RequestOrigin.LocalUi,
            change is "invocation" ? new HostId<InvocationIdentity>(Guid.NewGuid()) : null);
        using var confirmation = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Presentation);
        if (change is "stopped")
        {
            confirmation.Activity!.Stop();
            Activity.Current = confirmation.Activity;
        }
        if (change is "completed") { confirmation.Complete(HostOperationOutcome.Completed); }
        var assertion = FluentActions.Invoking(() => review.Confirm()).Should().Throw<InvalidOperationException>();
        if (change is "completed" or "invocation")
        { assertion.WithMessage("Call speech exceptions require original local UI input*"); }
        if (change is "stopped") { assertion.WithMessage("A live host-resolved activity is required."); }
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("revoked")]
    [InlineData("revision")]
    [InlineData("disposed")]
    [InlineData("hold")]
    public void ExpiryAndRevocationRetireBothReviewAndAlreadyConfirmedLease(string change)
    {
        var source = new Source(CallState.Active);
        using var policy = new CallCommunicationPolicy(source);
        var time = new Clock();
        var eligible = true;
        using var input = Input();
        using var review = Review(policy, time, () => eligible);
        using var confirmation = Input(session: input.Request.SessionId);
        using var lease = review.Confirm();
        lease.IsCurrent.Should().BeTrue();
        switch (change)
        {
            case "expired": time.Advance(TimeSpan.FromMinutes(2)); break;
            case "revoked": eligible = false; break;
            case "revision": source.Set(CallState.Suspected); break;
            case "disposed": review.Dispose(); break;
            case "hold": policy.HoldManualControlEvidenceUnavailable(); break;
        }
        review.Available.Should().BeFalse();
        lease.IsCurrent.Should().BeFalse();
        lease.TryStart(policy, lease.Text).Should().BeFalse();
        FluentActions.Invoking(() => review.Confirm()).Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("wrong-policy")]
    [InlineData("wrong-text")]
    [InlineData("host-gate")]
    [InlineData("disposed-policy")]
    [InlineData("different-request")]
    [InlineData("stopped-confirmation")]
    [InlineData("completed-confirmation")]
    public async Task AFailedStartCannotBeReplayedOrWidened(string change)
    {
        using var policy = new CallCommunicationPolicy(new Source(CallState.Active));
        using var other = new CallCommunicationPolicy(new Source(CallState.Active));
        using var input = Input();
        using var review = Review(policy);
        using var confirmation = Input(session: input.Request.SessionId);
        using var lease = review.Confirm();
        var starts = 0;
        Task Start() { starts++; return Task.CompletedTask; }
        if (change is "disposed-policy") { policy.Dispose(); }
        if (change is "stopped-confirmation") { confirmation.Activity!.Stop(); }
        if (change is "completed-confirmation") { confirmation.Complete(HostOperationOutcome.Completed); }
        using (change is "different-request" ? Input(session: input.Request.SessionId) : null)
        {
            await (change is "wrong-policy" ? other : policy).StartReviewedSpeech(lease,
                change is "wrong-text" ? "Other answer." : lease.Text, Start, () => change is not "host-gate");
        }
        await policy.StartReviewedSpeech(lease, lease.Text, Start, () => true);
        starts.Should().Be(0);
    }

    [Theory]
    [InlineData("empty-target")]
    [InlineData("empty-text")]
    [InlineData("empty-output")]
    [InlineData("system-output")]
    [InlineData("muted-output")]
    [InlineData("clear")]
    [InlineData("invalid-call")]
    [InlineData("revoked")]
    public void IncompleteOrUnknownAuthorityCannotProduceAReview(string invalid)
    {
        using var policy = new CallCommunicationPolicy(new Source(invalid is "clear" ? CallState.Clear
            : invalid is "invalid-call" ? (CallState)99 : CallState.Active));
        using var input = Input();
        var create = () => new CallSpeechReview(policy, new Clock(),
            new(invalid is "empty-target" ? Guid.Empty : Guid.NewGuid(), 1, 0),
            invalid is "empty-text" ? " " : "Exact answer.",
            new(invalid is "empty-output" ? "" : "speaker", "Speaker", invalid is "muted-output", invalid is "system-output"),
            () => invalid is not "revoked");
        create.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ConsumedReviewCannotMintAnotherLeaseAndLeaseRequiresItsOwnLiveRequest()
    {
        using var policy = new CallCommunicationPolicy(new Source(CallState.Active));
        using var input = Input();
        using var review = Review(policy);
        CallSpeechLease lease;
        using (var confirmation = Input(session: input.Request.SessionId))
        {
            lease = review.Confirm();
            FluentActions.Invoking(() => review.Confirm()).Should().Throw<InvalidOperationException>();
        }
        lease.IsCurrent.Should().BeFalse();
        lease.Dispose();
        lease.Dispose();
    }

    private static CallSpeechReview Review(CallCommunicationPolicy policy, TimeProvider? time = null, Func<bool>? eligible = null) =>
        new(policy, time ?? new Clock(), new(Guid.NewGuid(), 1, policy.Current.Revision), "Exact answer.",
            new("speaker", "Speaker"), eligible ?? (() => true));

    private static HostActivity Input(RequestOrigin origin = RequestOrigin.LocalUi, HostId<SessionIdentity>? session = null) =>
        HostActivity.BeginRoot(new(new(Guid.NewGuid()), session ?? new(Guid.NewGuid()), new(Guid.NewGuid()), origin),
            HostActivityLayer.Application, HostOperation.Presentation);

    internal sealed class Clock : TimeProvider
    {
        private readonly List<Timer> timers = [];
        internal DateTimeOffset Now { get; private set; } = new(2026, 10, 29, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(this, callback, state);
            timer.Change(dueTime, period);
            timers.Add(timer);
            return timer;
        }
        internal void Advance(TimeSpan amount)
        {
            Now += amount;
            foreach (var timer in timers.ToArray()) { timer.Fire(); }
        }
        private sealed class Timer(Clock clock, TimerCallback callback, object? state) : ITimer
        {
            private DateTimeOffset? due;
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                if (period != Timeout.InfiniteTimeSpan) { throw new InvalidOperationException("Only one-shot fixture timers are supported."); }
                due = dueTime == Timeout.InfiniteTimeSpan ? null : clock.Now + dueTime;
                return true;
            }
            internal void Fire()
            {
                if (due is { } deadline && deadline <= clock.Now) { due = null; callback(state); }
            }
            public void Dispose() => due = null;
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }

    private sealed class Source(CallState state) : ICallStateService
    {
        public CallState CurrentState { get; private set; } = state;
        public event EventHandler<CallStateChangedEventArgs>? StateChanged;
        internal void Set(CallState next)
        {
            CurrentState = next;
            StateChanged?.Invoke(this, new(next));
        }
    }
}
