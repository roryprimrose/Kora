using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Automations;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Testing;

namespace Kora.Application.UnitTests.Hosting;

[Collection("Host tracing")]
public sealed partial class AutomationSchedulerTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 2, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Due = Start.AddHours(1);
    private static readonly ProviderProfileTuple Choice = new(ProviderService.Local, new("account"), new(1),
        new("model"), new("effort"), new("context"));
    private static readonly AutomationDraft Daily = new("Report", "Summarize today's builds.",
        new(AutomationFrequency.Daily, "UTC", LocalTime: new(3, 0)), Choice);
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };

    public AutomationSchedulerTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();

    [Fact]
    public void NamedZoneSkipsSpringGapAndUsesOnlyEarlierFallInstant()
    {
        const string zone = "America/New_York";
        var gap = new AutomationSchedule(AutomationFrequency.Daily, zone, LocalTime: new(2, 30));
        AutomationSchedule.ResolveLocal(new(2026, 3, 8), new(2, 30), zone).Should().BeNull();
        gap.NextAfter(new(2026, 3, 8, 0, 0, 0, TimeSpan.Zero)).Should().Be(new DateTimeOffset(2026, 3, 9, 6, 30, 0, TimeSpan.Zero));
        var repeat = gap with { LocalTime = new(1, 30) };
        var earlier = new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero);
        repeat.NextAfter(earlier.AddMinutes(-1)).Should().Be(earlier);
        repeat.NextAfter(earlier).Should().Be(new DateTimeOffset(2026, 11, 2, 6, 30, 0, TimeSpan.Zero));
        var weekdays = repeat with { Frequency = AutomationFrequency.Weekdays };
        weekdays.NextAfter(earlier.AddDays(-2)).Should().Be(new DateTimeOffset(2026, 11, 2, 6, 30, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task OnlyConfirmedFutureInstantAndCurrentSelectionCanBeSaved()
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        var once = Daily with { Schedule = new(AutomationFrequency.Once, "UTC", Start.AddMinutes(30)) };
        var change = Create(once);
        (await scheduler.ApplyAsync(change with { ReviewedNextUtc = Due }, Token)).Success.Should().BeFalse();
        (await scheduler.ApplyAsync(change with { Eligible = () => false }, Token)).Success.Should().BeFalse();
        store.Account = new("another");
        (await scheduler.ApplyAsync(change, Token)).Success.Should().BeFalse();
        store.Account = Choice.Account;
        store.BeforeOperation = () => store.Clock.Now = Start.AddMinutes(30);
        (await scheduler.ApplyAsync(change, Token)).Success.Should().BeFalse();
        store.Record.Should().BeNull();
        store.BeforeOperation = null;
        store.Clock.Now = Start;
        (await scheduler.ApplyAsync(change, Token)).Success.Should().BeTrue();
        var entry = (await scheduler.ListAsync(Token)).Single();
        entry.Draft.Model.ModelBinding.Should().Be(TestModelBindings.For("model"));
        entry.Draft.Model.CatalogueRevision.Should().Be(default(HostRevision));
        entry.NextUtc.Should().Be(Start.AddMinutes(30));
        store.Audits.TakeLast(2).Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        store.Dispatches.Should().BeEmpty();
        (await scheduler.ApplyAsync(Change(entry, AutomationAction.Skip), Token)).Success.Should().BeTrue();
        (await scheduler.ApplyAsync(Change(entry, AutomationAction.Delete), Token)).Success.Should().BeFalse();
        store.Record!.Entry.NextUtc.Should().BeNull();
        store.Clock.Now = Due;
        await scheduler.ReconcileAsync(Token);
        store.Dispatches.Should().BeEmpty();
    }

    [Fact]
    public async Task PauseAndResumeDoNotBackfillAndDeleteDoesNotReusePreviousReview()
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        var entry = store.Record!.Entry;
        (await scheduler.ApplyAsync(Change(entry, AutomationAction.Pause), Token)).Success.Should().BeTrue();
        store.Clock.Now = Due.AddDays(2);
        await scheduler.ReconcileAsync(Token);
        store.Record.Entry.NextUtc.Should().BeNull();
        var resume = Change(store.Record.Entry, AutomationAction.Resume) with { ReviewedNextUtc = Due.AddDays(3) };
        (await scheduler.ApplyAsync(resume, Token)).Success.Should().BeTrue();
        store.Record.Entry.NextUtc.Should().Be(Due.AddDays(3));
        store.Record.Entry.History.Should().BeEmpty();
        (await scheduler.ApplyAsync(Change(store.Record.Entry, AutomationAction.Delete), Token)).Success.Should().BeTrue();
        (await scheduler.ListAsync(Token)).Should().BeEmpty();
        store.Dispatches.Should().BeEmpty();
    }

    [Fact]
    public async Task LatestDueAtInclusiveLimitClaimsOnceAndJoinsBeforeShutdown()
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        store.Clock.Now = Due.AddDays(2).AddMinutes(30);
        await Task.WhenAll(scheduler.ReconcileAsync(Token), scheduler.ReconcileAsync(Token));
        await store.Bound.Task.WaitAsync(Token);
        var active = store.Record!.Entry;
        active.History.Select(run => run.DueUtc).Should().Equal(Due.AddDays(2), Due.AddDays(1), Due);
        active.History.Select(run => run.Status).Should().Equal(AutomationRunStatus.Running,
            AutomationRunStatus.Skipped, AutomationRunStatus.Skipped);
        active.History[0].SessionId.Should().Be(store.Session);
        store.Dispatches.Should().ContainSingle().Which.Model.Should().Be(active.Draft.Model);
        store.Clock.Now = Due.AddDays(3).AddMinutes(31);
        await scheduler.ReconcileAsync(Token);
        (await scheduler.ApplyAsync(Change(active, AutomationAction.RunNow), Token)).Success.Should().BeFalse();
        var update = Change(active, AutomationAction.Edit) with
        {
            Draft = Daily with { Prompt = "Summarize tomorrow's builds." }, ReviewedNextUtc = Due.AddDays(4),
        };
        (await scheduler.ApplyAsync(update, Token)).Success.Should().BeTrue();
        store.Dispatches.Single().Prompt.Should().Be(Daily.Prompt);
        var stopping = scheduler.StopAsync();
        await store.Cancelled.Task.WaitAsync(Token);
        stopping.IsCompleted.Should().BeFalse();
        store.Release.TrySetResult(AutomationRunStatus.Completed);
        await stopping;
        store.Record.Entry.History[0].Status.Should().Be(AutomationRunStatus.Completed);
        store.Record.Entry.Draft.Prompt.Should().Be(update.Draft!.Prompt);
    }

    [Theory]
    [InlineData(AutomationAction.Skip)]
    [InlineData(AutomationAction.Pause)]
    [InlineData(AutomationAction.Edit)]
    public async Task PreflightOnlyBindsAnUnchangedClaimAndDoesNotConsumeTheNextSkip(AutomationAction action)
    {
        var preflight = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new Store { BeforeBind = preflight.Task };
        store.Release.TrySetResult(AutomationRunStatus.Completed);
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        store.Clock.Now = Due;
        await scheduler.ReconcileAsync(Token);
        await store.Entered.Task.WaitAsync(Token);
        var current = store.Record!.Entry;
        var change = Change(current, action);
        if (action == AutomationAction.Edit)
        {
            change = change with { Draft = Daily with { Prompt = "Another request." }, ReviewedNextUtc = Due.AddDays(1) };
        }
        (await scheduler.ApplyAsync(change, Token)).Success.Should().BeTrue();
        preflight.TrySetResult();
        await store.Finished.Task.WaitAsync(Token);
        await scheduler.StopAsync();
        var entry = store.Record.Entry;
        store.Dispatches.Should().ContainSingle();
        if (action == AutomationAction.Skip)
        {
            entry.History.Should().Equal(new AutomationRun(Due, AutomationRunStatus.Completed, store.Session),
                new AutomationRun(Due.AddDays(1), AutomationRunStatus.Skipped, null));
            entry.NextUtc.Should().Be(Due.AddDays(2));
        }
        else
        {
            store.Bound.Task.IsCompleted.Should().BeFalse();
            entry.History.Should().ContainSingle().Which.Should().Be(new AutomationRun(Due, AutomationRunStatus.NotSubmitted, null));
        }
    }

    [Theory]
    [InlineData(false, AutomationRunStatus.NotSubmitted)]
    [InlineData(true, AutomationRunStatus.Uncertain)]
    public async Task CancellationKeepsTheClaimConsumedAndDistinguishesPossibleSubmission(bool bound, AutomationRunStatus status)
    {
        var store = new Store();
        if (bound) { store.Release.TrySetCanceled(Token); }
        else { store.BeforeBind = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously).Task; }
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        store.Clock.Now = Due;
        await scheduler.ReconcileAsync(Token);
        await store.Entered.Task.WaitAsync(Token);
        if (bound) { await store.Bound.Task.WaitAsync(Token); }
        await scheduler.StopAsync();
        store.Record!.Entry.History.Single().Status.Should().Be(status);
        store.Record.ClaimId.Should().BeNull();
        store.Record.ConsumedUtc.Should().Be(Due);
        store.Record.Entry.NextUtc.Should().Be(Due.AddDays(1));
    }

    [Theory]
    [InlineData(ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed)]
    [InlineData(ModelTurnOutcome.Unknown, ModelTurnReason.ProviderOutcome)]
    public void TerminalReceiptDistinguishesNoExecutionFromAnUnconfirmedSend(ModelTurnOutcome outcome, ModelTurnReason reason)
    {
        var request = HostRequest.Create(RequestOrigin.Scheduled);
        var message = new ConversationMessage(request, new(1), 1, 2, Due, Daily.Prompt, outcome, reason);
        var dispatched = message with
        {
            Revision = 3, Version = 2, ExecutionMetadataRevision = 1,
            Execution = new(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate),
        };
        AutomationDispatchResult.Classify(message).Should().Be(AutomationRunStatus.NotSubmitted);
        AutomationDispatchResult.Classify(dispatched).Should().Be(AutomationRunStatus.Uncertain);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EditingNoticesPreservesTheFirstBlockedSessionButNewBindingDoesNot(bool changeBinding)
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        var claimed = AutomationOccurrences.Reconcile(store.Record!, Due)!;
        store.Record = AutomationOccurrences.Finish(AutomationOccurrences.Bind(claimed, store.Session),
            AutomationRunStatus.Blocked, sameModel: true);
        store.Clock.Now = Due;
        store.Notice = "Retiring soon";
        if (changeBinding) { store.BindingVariant = "different"; }
        var edit = Change(store.Record.Entry, AutomationAction.Edit) with { Draft = Daily, ReviewedNextUtc = Due.AddDays(1) };
        (await scheduler.ApplyAsync(edit, Token)).Success.Should().BeTrue();
        store.Record.Entry.Draft.Model.ChosenPresentation.Should().NotBe(claimed.Entry.Draft.Model.ChosenPresentation);
        if (changeBinding) { store.Record.BlockedSessionId.Should().BeNull(); }
        else { store.Record.BlockedSessionId.Should().Be(store.Session); }
        store.Dispatches.Should().BeEmpty();
    }

    [Fact]
    public async Task BlockedCompletionAfterNoticeChangeStillOwnsItsSession()
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        store.Clock.Now = Due;
        await scheduler.ReconcileAsync(Token);
        await store.Bound.Task.WaitAsync(Token);
        try
        {
            store.Notice = "Retiring soon";
            var edit = Change(store.Record!.Entry, AutomationAction.Edit) with { Draft = Daily, ReviewedNextUtc = Due.AddDays(1) };
            (await scheduler.ApplyAsync(edit, Token)).Success.Should().BeTrue();
        }
        finally { store.Release.TrySetResult(AutomationRunStatus.Blocked); }
        await scheduler.StopAsync();
        store.Record!.BlockedSessionId.Should().Be(store.Session);
    }

    [Theory]
    [InlineData(AutomationAction.Skip)]
    [InlineData(AutomationAction.RunNow)]
    public async Task OneTickAfterGraceRequiresDeliberateChoice(AutomationAction action)
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        store.Clock.Now = Due.AddMinutes(30).AddTicks(1);
        await scheduler.ReconcileAsync(Token);
        var missed = store.Record!.Entry;
        missed.MissedUtc.Should().Be(Due);
        missed.NextUtc.Should().Be(Due.AddDays(1));
        store.Clock.Now = Due;
        await scheduler.ReconcileAsync(Token);
        store.Dispatches.Should().BeEmpty();
        (await scheduler.ApplyAsync(Change(missed, action), Token)).Success.Should().BeTrue();
        store.Record.Entry.MissedUtc.Should().BeNull();
        if (action == AutomationAction.RunNow)
        {
            await store.Bound.Task.WaitAsync(Token);
            store.Dispatches.Should().ContainSingle().Which.Manual.Should().BeTrue();
            store.Release.TrySetResult(AutomationRunStatus.Blocked);
            await scheduler.StopAsync();
            store.Record.BlockedSessionId.Should().Be(store.Session);
        }
        else
        {
            store.Record.Entry.History.Should().ContainSingle().Which.Status.Should().Be(AutomationRunStatus.Skipped);
            store.Dispatches.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task StartupRecoversOriginalReceiptAndCoalescesUntilNextSuccessfulRun()
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        store.Record = AutomationOccurrences.Bind(AutomationOccurrences.Reconcile(store.Record!, Due)!, store.Session);
        store.Recovered = AutomationRunStatus.Blocked;
        store.Clock.Now = Due.AddMinutes(10);
        await scheduler.ReconcileAsync(Token);
        store.Record.BlockedSessionId.Should().Be(store.Session);
        store.Dispatches.Should().BeEmpty();
        store.Clock.Now = Due.AddDays(1);
        store.Release.TrySetResult(AutomationRunStatus.Blocked);
        await scheduler.ReconcileAsync(Token);
        await store.Bound.Task.WaitAsync(Token);
        await scheduler.StopAsync();
        store.Dispatches.Single().BlockedSessionId.Should().Be(store.Session);
        store.Record.Entry.History.Should().OnlyContain(run => run.Status == AutomationRunStatus.Blocked && run.SessionId == store.Session);
        store.Record.Entry.MissedUtc.Should().BeNull();
        store.Record.Entry.NextUtc.Should().Be(Due.AddDays(2));
    }

    [Theory]
    [InlineData(false, AutomationRunStatus.NotSubmitted)]
    [InlineData(true, AutomationRunStatus.Uncertain)]
    public async Task InterruptedClaimIsNeverDispatchedAgainEvenAfterRollback(bool bound, AutomationRunStatus expected)
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        var claim = AutomationOccurrences.Reconcile(store.Record!, Due)!;
        store.Record = bound ? AutomationOccurrences.Bind(claim, store.Session) : claim;
        store.Recovered = AutomationRunStatus.Uncertain;
        store.Clock.Now = Start;
        await scheduler.ReconcileAsync(Token);
        store.Clock.Now = Due;
        await scheduler.ReconcileAsync(Token);
        store.Record!.Entry.History.Single().Status.Should().Be(expected);
        store.Dispatches.Should().BeEmpty();
    }

    [Fact]
    public async Task LostAdmissionOrRequiredAuditPreventsSavingAndStarting()
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        store.FailRequestedAudit = true;
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeFalse();
        store.Record.Should().BeNull();
        store.FailRequestedAudit = false;
        store.BeforeOperation = () => store.CanManage = false;
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeFalse();
        store.Record.Should().BeNull();
        store.BeforeOperation = null;
        store.CanManage = true;
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        store.Clock.Now = Due;
        store.CanDispatch = false;
        await scheduler.ReconcileAsync(Token);
        store.Record!.Entry.NextUtc.Should().Be(Due);
        store.Dispatches.Should().BeEmpty();
    }

    private static AutomationChange Create(AutomationDraft draft) => new(AutomationAction.Create, Draft: draft,
        ReviewedNextUtc: draft.Schedule.NextAfter(Start), Eligible: () => true);
    private static AutomationChange Change(AutomationEntry entry, AutomationAction action) =>
        new(action, entry.Id, entry.Revision, Eligible: () => true);

    private sealed class Store : AudioControlTestStore, IAutomationStore, IAutomationDispatcher, IAutomationAdmission,
        ISecurityAuditLog, ISessionPermissionStore
    {
        internal ProviderProfileConfigurationFixture.ProfileTime Clock { get; } = new() { Now = Start };
        internal ProviderAccountId Account { get; set; } = Choice.Account;
        internal string? Notice { get; set; }
        internal string BindingVariant { get; set; } = string.Empty;
        internal AutomationRecord? Record { get; set; }
        internal AutomationRunStatus Recovered { get; set; }
        internal List<SecurityAuditEvent> Audits { get; } = [];
        internal List<AutomationDispatch> Dispatches { get; } = [];
        internal HostId<SessionIdentity> Session { get; } = new(Guid.NewGuid());
        internal Task BeforeBind { get; set; } = Task.CompletedTask;
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Bound { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<AutomationRunStatus> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool CanManage { get; set; } = true;
        public bool CanDispatch { get; set; } = true;

        internal AutomationScheduler CreateScheduler() => new(new(this, this, this, new(this), this), this, this,
            service => new(service, ProviderCatalogueStatus.Current, Account, new(1), Start, Start.AddYears(1),
                [new(Choice.Model, "Model", ModelProviderSelection.OllamaCandidate,
                    [new(Choice.Reasoning, "Reasoning", true)], [new(Choice.Context, "Context", true)],
                    TestModelBindings.For("model", BindingVariant), Notice)]),
            Clock, Log);

        internal SchedulerLog Log { get; } = new();

        public ValueTask<WorkSessionAuthorization> CreateAutomationControlAsync(HostRequest request, Func<bool> admitted,
            CancellationToken token) => CreateAudioControlSessionAsync(request, admitted, token);

        internal Func<Exception?>? ReadFailure { get; set; }
        internal Func<AutomationWrite, Exception?>? CommitFailure { get; set; }
        internal Func<Exception?>? DispatchFailure { get; set; }
        internal Func<Exception?>? AuditFailure { get; set; }

        public Task<IReadOnlyList<AutomationRecord>> ReadAutomationsAsync(CancellationToken token)
        {
            if (ReadFailure?.Invoke() is { } failure) { throw failure; }
            return Task.FromResult<IReadOnlyList<AutomationRecord>>(Record is null ? [] : [Record]);
        }

        public Task<AutomationRunStatus> RecoverAutomationRunAsync(HostId<SessionIdentity> session, CancellationToken token)
        {
            session.Should().Be(Session);
            return Task.FromResult(Recovered);
        }

        public ValueTask CommitAutomationAsync(HostRequest request, SessionPermissionPolicy expected, AutomationWrite write,
            Func<bool> admitted, CancellationToken token)
        {
            BeforeOperation?.Invoke();
            if (CommitFailure?.Invoke(write) is { } failure) { throw failure; }
            if (!admitted()) { throw new InvalidOperationException("Revoked."); }
            write.ExpectedRevision.Should().Be(Record?.Entry.Revision ?? 0);
            request.SessionId.Should().Be(expected.SessionId);
            Record = write.Replacement;
            if (string.Equals(write.Action, "automation.finish", StringComparison.Ordinal)) { Finished.TrySetResult(); }
            return ValueTask.CompletedTask;
        }

        public ValueTask<SessionPermissionPolicy> ReadSessionPermissionAsync(HostId<SessionIdentity> session, CancellationToken token) =>
            ValueTask.FromResult(SessionPermissionPolicy.Default(new(session, new(1), true)));
        public ValueTask<SessionPermissionPolicy> SetSessionPermissionAsync(HostRequest request, SessionPermissionPolicy expected,
            SessionPermissionLevel desired, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();

        public void Write(SecurityAuditEvent auditEvent)
        {
            if (FailRequestedAudit) { throw new IOException("Audit unavailable."); }
            if (AuditFailure?.Invoke() is { } failure) { throw failure; }
            Audits.Add(auditEvent);
        }

        public async Task<AutomationDispatchResult> DispatchAsync(AutomationDispatch request,
            Func<HostId<SessionIdentity>, CancellationToken, Task> bindSessionAsync, CancellationToken cancellationToken)
        {
            Record!.ClaimId.Should().Be(request.ClaimId);
            Dispatches.Add(request);
            if (DispatchFailure?.Invoke() is { } failure) { throw failure; }
            using var registration = cancellationToken.Register(() => Cancelled.TrySetResult());
            Entered.TrySetResult();
            await BeforeBind.WaitAsync(cancellationToken);
            if (request.BlockedSessionId is null) { await bindSessionAsync(Session, cancellationToken); }
            Bound.TrySetResult();
            return new(await Release.Task.WaitAsync(Token));
        }
    }
}
