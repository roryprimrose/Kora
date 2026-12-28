using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Mcp;
using Kora.Core.Auditing;
using Kora.Core.Automations;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Core.Tools;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScheduledLocalTurnBindsFreshChatBeforeExecutionWithoutInteractiveAuthority(bool locked)
    {
        using var f = new Fixture { CanControl = !locked, Current = !locked };
        var owner = new ScheduleOwner { CanManage = !locked };
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, owner, f.ProfileCatalogue, host, f.Time);
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Claude, [Profile(ProviderService.Claude)]);
        var previous = f.Session.SessionId;
        var run = ScheduledRequest();
        var sessions = new List<HostId<SessionIdentity>>();
        f.Adapter.OnRun = () => sessions.Last().Should().Be(f.Request.SessionId);
        CapabilityReply? observation = null;
        f.Adapter.OnTool = async invoke => observation = await invoke(ReadOnlyCapabilityCatalog.Version, "{}", Token);
        var presentations = 0;
        service.ProvisionalAnswerChanged += (_, _) => { presentations++; return ValueTask.CompletedTask; };
        Task Bind(HostId<SessionIdentity> session, CancellationToken token)
        {
            f.RetainCalls.Should().Be(sessions.Count);
            sessions.Add(session);
            return Task.CompletedTask;
        }
        (await dispatcher.DispatchAsync(run, Bind, Token)).Status.Should().Be(AutomationRunStatus.Completed);
        (await dispatcher.DispatchAsync(run with { ClaimId = Guid.NewGuid() }, Bind, Token))
            .Status.Should().Be(AutomationRunStatus.Completed);
        sessions.Should().OnlyHaveUniqueItems().And.NotContain(previous);
        observation!.Outcome.Should().Be(CapabilityOutcome.Succeeded);
        f.Retained!.Request.Origin.Should().Be(RequestOrigin.Scheduled);
        f.Retained.Body.Should().Be(run.Prompt);
        f.Retained.AssistantResponse!.Body.Should().Be("answer");
        f.Adapter.Profile.Should().Be(run.Model);
        ModelToolProtocol.ReadContext(f.Adapter.Wire!, f.Adapter.Provenance!).Evidence.Should().BeEmpty();
        f.Adapter.Calls.Should().Be(2);
        f.HistoryReads.Should().Be(0);
        presentations.Should().Be(0);
        f.Time.CheckInTimers.Should().Be(0);
        host.IsQuiescent.Should().BeTrue();
        await service.Invoking(s => s.SubmitAsync(new(f.Session, f.Metadata), run.Prompt, () => true, Token,
            origin: RequestOrigin.Scheduled)).Should().ThrowAsync<InvalidOperationException>();
        f.RetainCalls.Should().Be(2);
    }

    [Theory]
    [InlineData("account", ModelTurnReason.SavedAccountUnavailable)]
    [InlineData("model", ModelTurnReason.UnregisteredModel)]
    [InlineData("effort", ModelTurnReason.SavedOptionUnavailable)]
    [InlineData("context", ModelTurnReason.SavedOptionUnavailable)]
    [InlineData("installation", ModelTurnReason.GenerationNotEnabled)]
    [InlineData("metadata", ModelTurnReason.ProviderCatalogueUnavailable)]
    [InlineData("offline", ModelTurnReason.ProviderCatalogueUnavailable)]
    [InlineData("policy", ModelTurnReason.InvalidPolicy)]
    public async Task ScheduledPreflightRetainsOneActionableIssueWithoutFallback(string fault, ModelTurnReason reason)
    {
        using var f = new Fixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), f.ProfileCatalogue, host, f.Time);
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        var run = ScheduledRequest(string.Equals(fault, "policy", StringComparison.Ordinal) ? ProviderService.Copilot : ProviderService.Local);
        switch (fault)
        {
            case "account": f.ProfileCatalogue.Account = "different"; break;
            case "model": f.ProfileCatalogue.Model = "replacement"; break;
            case "effort": f.ProfileCatalogue.Reasoning = "other"; break;
            case "context": f.ProfileCatalogue.Context = "other"; break;
            case "installation": f.ProfileCatalogue.Installation = LocalProviderInstallation.Missing; break;
            case "metadata": f.ProfileCatalogue.Status = ProviderCatalogueStatus.Unavailable; break;
            case "offline": f.ProfileCatalogue.BeforeObservation = () => throw new IOException("offline"); break;
        }

        (await dispatcher.DispatchAsync(run, Bound, Token)).Status.Should().Be(AutomationRunStatus.Blocked);
        var first = f.Retained!;
        first.Reason.Should().Be(reason);
        first.Execution.Should().BeNull();
        AutomationDispatcher.DescribeIssue(first).Should().Contain("Automations");
        f.SessionBaseline!.Read().For(run.Model.Service).Should().Be(run.Model);
        var recurring = run with { ClaimId = Guid.NewGuid(), BlockedSessionId = first.Request.SessionId };
        (await dispatcher.DispatchAsync(recurring, (_, _) => throw new InvalidOperationException("Duplicate session."), Token))
            .Status.Should().Be(AutomationRunStatus.Blocked);
        f.RetainCalls.Should().Be(1);
        f.ExecutionStarts.Should().Be(0);
        f.Adapter.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData("sign-in", ModelTurnReason.ProviderSignInRequired)]
    [InlineData("registration", ModelTurnReason.QualificationPending)]
    [InlineData("option", ModelTurnReason.SavedOptionUnavailable)]
    public async Task ScheduledDifferentProblemStartsOneNewGroupInsteadOfReusingStaleIssue(string change, ModelTurnReason expected)
    {
        using var f = new Fixture();
        var source = new RegistrationSource { Resolve = (_, _, _) => Task.FromResult<ModelProviderRegistration?>(null) };
        var host = f.ConfiguredProfiles(registrationSource: source);
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), f.ProfileCatalogue, host, f.Time);
        var run = ScheduledRequest();
        (await dispatcher.DispatchAsync(run, Bound, Token)).Status.Should().Be(AutomationRunStatus.Blocked);
        var original = f.Retained!;
        original.Reason.Should().Be(ModelTurnReason.ProviderCatalogueUnavailable);

        f.ProfileCatalogue.Status = string.Equals(change, "sign-in", StringComparison.Ordinal) ? ProviderCatalogueStatus.AuthenticationRequired : ProviderCatalogueStatus.Current;
        if (string.Equals(change, "option", StringComparison.Ordinal)) { f.ProfileCatalogue.Context = "replacement"; }
        var next = run with { ClaimId = Guid.NewGuid(), BlockedSessionId = original.Request.SessionId };
        (await dispatcher.DispatchAsync(next, Bound, Token)).Status.Should().Be(AutomationRunStatus.Blocked);
        var issue = f.Retained!;
        issue.Request.SessionId.Should().NotBe(original.Request.SessionId);
        issue.Reason.Should().Be(expected);
        (await dispatcher.DispatchAsync(next with { ClaimId = Guid.NewGuid(), BlockedSessionId = issue.Request.SessionId },
            (_, _) => throw new InvalidOperationException("Duplicate issue."), Token)).Status.Should().Be(AutomationRunStatus.Blocked);
        f.RetainCalls.Should().Be(2);
        f.Adapter.Calls.Should().Be(0);
        source.Calls.Should().Be(string.Equals(change, "registration", StringComparison.Ordinal) ? 2 : 0);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("unqualified")]
    [InlineData("expired")]
    [InlineData("mismatch")]
    [InlineData("offline")]
    public async Task ScheduledUnavailableRegistrationGroupsLaterOccurrencesBeforeBinding(string fault)
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        var available = false;
        var source = new RegistrationSource
        {
            Resolve = (selection, profile, _) =>
            {
                profile.Should().Be(Profile());
                if (!available && string.Equals(fault, "offline", StringComparison.Ordinal)) { throw new IOException("Service unavailable."); }
                return Task.FromResult<ModelProviderRegistration?>(!available && string.Equals(fault, "missing", StringComparison.Ordinal) ? null : new(
                    !available && string.Equals(fault, "mismatch", global::System.StringComparison.Ordinal) ? ModelProviderSelection.CopilotCandidate : selection,
                    !available && string.Equals(fault, "unqualified", global::System.StringComparison.Ordinal) ? ModelQualificationGate.None : Fixture.Gates(selection),
                    !available && string.Equals(fault, "expired", global::System.StringComparison.Ordinal) ? f.Time.Now : f.Time.Now.AddMinutes(1), f.Adapter));
            },
        };
        var host = f.ConfiguredProfiles(registrationSource: source);
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), f.ProfileCatalogue, host, f.Time);
        var run = ScheduledRequest();
        (await dispatcher.DispatchAsync(run, Bound, Token)).Status.Should().Be(AutomationRunStatus.Blocked);
        var issue = f.Retained!;
        issue.Reason.Should().Be(ModelTurnReason.QualificationPending);
        issue.Execution.Should().BeNull();
        AutomationDispatcher.DescribeIssue(issue).Should().Contain("Settings");

        var next = run with { ClaimId = Guid.NewGuid(), BlockedSessionId = issue.Request.SessionId, DueUtc = run.DueUtc.AddDays(1) };
        (await dispatcher.DispatchAsync(next, (_, _) => throw new InvalidOperationException("Duplicate issue."), Token))
            .Status.Should().Be(AutomationRunStatus.Blocked);
        f.RetainCalls.Should().Be(1);
        f.Retained.Should().BeSameAs(issue);
        f.Adapter.Calls.Should().Be(0);

        available = true;
        (await dispatcher.DispatchAsync(next with { ClaimId = Guid.NewGuid(), DueUtc = next.DueUtc.AddDays(1) }, Bound, Token))
            .Status.Should().Be(AutomationRunStatus.Completed);
        f.Retained!.Request.SessionId.Should().NotBe(issue.Request.SessionId);
        f.RetainCalls.Should().Be(2);
        f.Adapter.Calls.Should().Be(1);
    }

    [Fact]
    public async Task ScheduledPositiveRegistrationProbeIsNotDispatchAuthority()
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        var bound = false;
        var source = new RegistrationSource
        {
            Resolve = (selection, _, _) => Task.FromResult<ModelProviderRegistration?>(bound
                ? null : new(selection, Fixture.Gates(selection), f.Time.Now.AddMinutes(1), f.Adapter)),
        };
        var host = f.ConfiguredProfiles(registrationSource: source);
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), f.ProfileCatalogue, host, f.Time);
        var run = ScheduledRequest();
        var result = await dispatcher.DispatchAsync(run, (_, _) => { bound = true; return Task.CompletedTask; }, Token);
        result.Status.Should().Be(AutomationRunStatus.Blocked);
        f.Retained!.Reason.Should().Be(ModelTurnReason.QualificationPending);
        f.Retained.Execution.Should().BeNull();
        var next = run with { ClaimId = Guid.NewGuid(), BlockedSessionId = f.Request.SessionId };
        (await dispatcher.DispatchAsync(next, (_, _) => throw new InvalidOperationException("Duplicate registration issue."), Token))
            .Status.Should().Be(AutomationRunStatus.Blocked);
        f.RetainCalls.Should().Be(1);
        f.Adapter.Calls.Should().Be(0);
        f.ExecutionStarts.Should().Be(0);
    }

    [Theory]
    [InlineData(ModelTurnOutcome.Unavailable, AutomationRunStatus.Failed)]
    [InlineData(ModelTurnOutcome.Unknown, AutomationRunStatus.Uncertain)]
    public async Task ScheduledProviderFailureAfterDispatchIsNotAPreflightBlock(ModelTurnOutcome outcome, AutomationRunStatus expected)
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.Adapter.Reply = new(outcome, ModelProviderSelection.OllamaCandidate, Reason: ModelTurnReason.ProviderOutcome);
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), f.ProfileCatalogue, host, f.Time);
        var result = await dispatcher.DispatchAsync(ScheduledRequest(), Bound, Token);
        result.Status.Should().Be(expected);
        f.Retained!.Execution.Should().NotBeNull();
        f.Retained.AssistantResponse.Should().BeNull();
        f.Adapter.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData(ProviderService.Copilot)]
    [InlineData(ProviderService.Claude)]
    public async Task ScheduledHostedTurnUsesExactBoundModelAndAuditsActualTransmission(ProviderService provider)
    {
        using var f = new Fixture { CanControl = false, Current = false };
        var copilot = new HostedRuntime();
        var claude = new ClaudeRuntime();
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var host = provider == ProviderService.Copilot
            ? f.CopilotProfiles(copilot, reviews) : f.ClaudeProfiles(claude, reviews);
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), f.ProfileCatalogue, host, f.Time);
        var run = ScheduledRequest(provider);
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        var result = await dispatcher.DispatchAsync(run, Bound, Token);
        result.Status.Should().Be(AutomationRunStatus.Completed);
        var sent = copilot.Sends.Concat(claude.Sends).Single();
        sent.Origin.Should().Be(RequestOrigin.Scheduled);
        sent.Profile.Should().Be(run.Model);
        // Each Claude tool round makes two physical requests (count_tokens, then messages); each is audited.
        SecurityAuditOutcome[] transmission = [SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded];
        f.Audits.Where(item => string.Equals(item.ActionId, provider == ProviderService.Claude
            ? "model.claude.transmission" : "model.copilot.transmission", StringComparison.Ordinal)).Select(item => item.Outcome)
            .Should().Equal(provider == ProviderService.Claude ? [.. transmission, .. transmission] : transmission);
        f.HistoryReads.Should().Be(0);
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("unknown", AutomationRunStatus.NotSubmitted)]
    [InlineData("lost-during-bind", AutomationRunStatus.NotSubmitted)]
    [InlineData("owner-changed", AutomationRunStatus.NotSubmitted)]
    [InlineData("owner-changed-after-retain", AutomationRunStatus.NotSubmitted)]
    [InlineData("lost-at-dispatch", AutomationRunStatus.Uncertain)]
    [InlineData("audit", AutomationRunStatus.NotSubmitted)]
    [InlineData("changed-profile", AutomationRunStatus.Blocked)]
    [InlineData("changed-account", AutomationRunStatus.Failed)]
    [InlineData("terminal-readback", AutomationRunStatus.Uncertain)]
    public async Task ScheduledAuthorityLossNeverRetriesOrSubstitutes(string change, AutomationRunStatus status)
    {
        using var f = new Fixture();
        var owner = new ScheduleOwner { CanDispatch = !string.Equals(change, "unknown", StringComparison.Ordinal) };
        var runtime = new HostedRuntime();
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, owner, f.ProfileCatalogue, host, f.Time);
        if (string.Equals(change, "lost-at-dispatch", StringComparison.Ordinal)) { f.AfterExecutionStart = () => owner.CanDispatch = false; }
        if (string.Equals(change, "audit", StringComparison.Ordinal)) { f.AuditFailure = true; }
        if (string.Equals(change, "owner-changed-after-retain", StringComparison.Ordinal)) { f.AfterRetain = () => owner.OwnerRevision++; }
        if (string.Equals(change, "changed-profile", StringComparison.Ordinal)) { f.AfterRetain = () => f.SessionProfileRevision++; }
        if (string.Equals(change, "changed-account", StringComparison.Ordinal)) { runtime.BeforeTransmission = () => f.ProfileCatalogue.Account = "other"; }
        if (string.Equals(change, "terminal-readback", StringComparison.Ordinal)) { f.BadExecutionReadback = true; }
        var result = await dispatcher.DispatchAsync(ScheduledRequest(ProviderService.Copilot), (_, _) =>
        {
            if (string.Equals(change, "lost-during-bind", StringComparison.Ordinal)) { owner.CanDispatch = false; }
            if (string.Equals(change, "owner-changed", StringComparison.Ordinal)) { owner.OwnerRevision++; }
            return Task.CompletedTask;
        }, Token);
        result.Status.Should().Be(status);
        f.RetainCalls.Should().Be(change is "unknown" or "lost-during-bind" or "owner-changed" ? 0 : 1);
        runtime.Transmissions.Should().Be(string.Equals(change, "terminal-readback", StringComparison.Ordinal) ? 1 : 0);
        f.Adapter.Calls.Should().Be(0);
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScheduledHostClosureBeforeExecutionIsNotAModelBlock(bool afterBind)
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), f.ProfileCatalogue, host, f.Time);
        ApplicationLifecycleReview? review = null;
        Task<ApplicationLifecycleReview> Close() =>
            service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Exit, RequestOrigin.LocalUi, () => true, Token);
        try
        {
            if (!afterBind) { review = await Close(); }
            var result = await dispatcher.DispatchAsync(ScheduledRequest(), async (_, _) =>
            {
                afterBind.Should().BeTrue();
                review = await Close();
            }, Token);
            result.Status.Should().Be(AutomationRunStatus.NotSubmitted);
            f.RetainCalls.Should().Be(0);
            f.Adapter.Calls.Should().Be(0);
        }
        finally { review?.Dispose(); }
    }

    [Theory]
    [InlineData("lock-before-retain")]
    [InlineData("lock-during-execution")]
    [InlineData("microphone")]
    public async Task ScheduledTurnKeepsItsOwnerAndLiveProfileAcrossInteractivePrivacyChanges(string change)
    {
        using var f = new Fixture();
        var owner = new ScheduleOwner { CanManage = true };
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.Time.AdditionalExpectedDeadline = TimeSpan.FromMinutes(15);
        var live = (await f.ProfileCatalogue.ObserveAsync(Token)).For(ProviderService.Local);
        await using var refresh = new ProviderCatalogueRefreshService(f.ProfileCatalogue, f.Time,
            NullLogger<ProviderCatalogueRefreshService>.Instance);
        refresh.BindAdmission(() => new(f.CanInspect, new(true, false)), _ => true, _ => live);
        await refresh.StartAsync(Token);
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, owner, refresh, host, f.Time);
        void ClosePresentation()
        {
            f.ControlRevision++;
            if (!string.Equals(change, "microphone", StringComparison.Ordinal)) { owner.CanManage = f.Current = f.CanControl = false; }
            refresh.RevalidateAdmission();
        }
        if (!string.Equals(change, "lock-before-retain", StringComparison.Ordinal)) { f.Adapter.OnRun = ClosePresentation; }
        var result = await dispatcher.DispatchAsync(ScheduledRequest(), (_, _) =>
        {
            if (string.Equals(change, "lock-before-retain", StringComparison.Ordinal)) { ClosePresentation(); }
            return Task.CompletedTask;
        }, Token);
        result.Status.Should().Be(AutomationRunStatus.Completed);
        f.Adapter.Calls.Should().Be(1);
        f.Retained!.AssistantResponse.Should().NotBeNull();
        if (!owner.CanManage) { refresh.Get().Observation.For(ProviderService.Local).Models.Should().BeEmpty(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScheduledHostedTurnSurvivesLockButCannotDiscloseAfterAccountRevocation(bool revoked)
    {
        using var f = new Fixture();
        var owner = new ScheduleOwner { CanManage = true };
        var runtime = new HostedRuntime();
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, owner, f.ProfileCatalogue, host, f.Time);
        runtime.BeforeTransmission = () =>
        {
            f.ControlRevision++;
            owner.CanManage = f.Current = f.CanControl = false;
            if (revoked) { f.ProfileCatalogue.Account = "other"; }
        };
        var result = await dispatcher.DispatchAsync(ScheduledRequest(ProviderService.Copilot), Bound, Token);
        result.Status.Should().Be(revoked ? AutomationRunStatus.Failed : AutomationRunStatus.Completed);
        runtime.Transmissions.Should().Be(revoked ? 0 : 1);
        f.Retained!.HasAssistantResponse.Should().Be(!revoked);
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ScheduledLockedMetadataChecksOnlyEnabledServiceAndNeverPublishesToPicker(bool enabled)
    {
        using var f = new Fixture { Current = false, CanControl = false };
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.Time.AdditionalExpectedDeadline = TimeSpan.FromMinutes(15);
        await using var refresh = new ProviderCatalogueRefreshService(f.ProfileCatalogue, f.Time,
            NullLogger<ProviderCatalogueRefreshService>.Instance);
        refresh.BindAdmission(() => new(false, new(enabled, true)), _ => true);
        await refresh.StartAsync(Token);
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), refresh, host, f.Time);
        var result = await dispatcher.DispatchAsync(ScheduledRequest(), Bound, Token);
        result.Status.Should().Be(enabled ? AutomationRunStatus.Completed : AutomationRunStatus.Blocked);
        if (enabled) { f.ProfileCatalogue.Refreshes.Should().Equal(ProviderService.Local); }
        else { f.ProfileCatalogue.Refreshes.Should().BeEmpty(); }
        refresh.Get().Observation.For(ProviderService.Local).Models.Should().BeEmpty();
        f.Adapter.Calls.Should().Be(enabled ? 1 : 0);
    }

    [Fact]
    public async Task ScheduledStartupJoinsCataloguePreparationBeforeBinding()
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.Time.AdditionalExpectedDeadline = TimeSpan.FromMinutes(15);
        var metadata = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.ProfileCatalogue.BeforeObservation = () => metadata.Task;
        await using var refresh = new ProviderCatalogueRefreshService(f.ProfileCatalogue, f.Time,
            NullLogger<ProviderCatalogueRefreshService>.Instance);
        refresh.BindAdmission(() => new(true, new(true, false)), _ => true);
        await refresh.StartAsync(Token);
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner { CanManage = true }, refresh, host, f.Time);
        var pending = dispatcher.DispatchAsync(ScheduledRequest(), Bound, Token);
        try
        {
            pending.IsCompleted.Should().BeFalse();
            f.RetainCalls.Should().Be(0);
        }
        finally { metadata.TrySetResult(); }
        (await pending.WaitAsync(Token)).Status.Should().Be(AutomationRunStatus.Completed);
        f.RetainCalls.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScheduledPrivateToolAwaitsUnlockAndNeverTreatsUnlockAsApproval(bool revokePrivateAccess)
    {
        using var fixture = new MetadataOperationFixture { Deny = true };
        var f = fixture.F;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host, metadataTool: fixture.Tool);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var owner = new ScheduleOwner { CanManage = true, Wait = token => { waiting.TrySetResult(); return release.Task.WaitAsync(token); } };
        f.Adapter.OnRun = () =>
        {
            owner.CanManage = f.Current = f.CanControl = false;
            f.ControlRevision++;
        };
        if (revokePrivateAccess)
        {
            fixture.AfterApproval = decision =>
            {
                f.ControlRevision++;
                return decision;
            };
        }
        var dispatcher = new AutomationDispatcher(service, owner, f.ProfileCatalogue, host, f.Time);
        CapabilityReply? observed = null;
        f.Adapter.OnTool = async invoke => observed = await invoke(SessionMetadataTool.Id, "{}", Token);
        var pending = dispatcher.DispatchAsync(ScheduledRequest(), Bound, Token);
        try
        {
            (await Task.WhenAny(waiting.Task, pending).WaitAsync(Token)).Should().BeSameAs(waiting.Task);
            fixture.Presentations.Should().Be(0);
            fixture.WorkReads.Should().Be(0);
            f.ControlRevision++;
            owner.CanManage = f.Current = f.CanControl = true;
        }
        finally { release.TrySetResult(true); }
        var result = await pending;
        fixture.Presentations.Should().Be(1);
        observed!.Outcome.Should().Be(CapabilityOutcome.Denied);
        if (revokePrivateAccess)
        {
            result.Status.Should().Be(AutomationRunStatus.Uncertain);
            f.Retained!.AssistantResponse.Should().BeNull();
        }
        fixture.WorkReads.Should().Be(0);
        host.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task ScheduledMcpWaitsForIndependentSourceAndReusesOnlyExactAlwaysGrants()
    {
        using var f = new Fixture();
        using var source = new McpSource();
        using var policy = await source.Policy();
        var approvals = new McpApprovals(f) { Choice = "perpetual" };
        var broker = new CapabilityBroker(source.Account)
        {
            ReplyResult = (method, _) => string.Equals(method, "tools/call"
, StringComparison.Ordinal) ? """{"content":[{"type":"text","text":"observed reference"}]}""" : null,
        };
        var tool = new Kora.Application.Mcp.ConversationMcpTool(source.Configuration, broker, policy,
            approvals, f, f, f.CancelAudit, f.Time);
        var sources = 0;
        tool.BindPresenters((_, _, _, _) =>
        {
            f.CanInspect.Should().BeTrue();
            sources++;
            return Task.FromResult<ConversationMcpSourceSelection?>(new(source.ServerId, source.Account, () => true));
        }, approvals.Present);
        var transport = new FreshMcpTransport(ConversationMcpCall("tool", "search", """{"query":"reference"}"""));
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, conversationMcpTool: tool);
        var owner = new ScheduleOwner { CanManage = true };
        var dispatcher = new AutomationDispatcher(service, owner, f.ProfileCatalogue, host, f.Time);
        var run = ScheduledRequest() with { Prompt = "Use the exact MCP reference for my original task." };
        (await dispatcher.DispatchAsync(run, Bound, Token)).Status.Should().Be(AutomationRunStatus.Completed);
        var firstSession = f.Session.SessionId;
        approvals.Questions.Should().Be(4);

        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unlock = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        owner.CanManage = f.CanControl = f.Current = false;
        owner.Wait = token => { waiting.TrySetResult(); return unlock.Task.WaitAsync(token); };
        var pending = dispatcher.DispatchAsync(run with { ClaimId = Guid.NewGuid() }, Bound, Token);
        try
        {
            (await Task.WhenAny(waiting.Task, pending).WaitAsync(Token)).Should().BeSameAs(waiting.Task);
            sources.Should().Be(1);
            broker.Methods.Should().Equal("initialize", "tools/list", "tools/call");
            owner.CanManage = f.CanControl = f.Current = true;
        }
        finally { unlock.TrySetResult(true); }
        (await pending).Status.Should().Be(AutomationRunStatus.Completed);
        f.Session.SessionId.Should().NotBe(firstSession);
        sources.Should().Be(2);
        approvals.Questions.Should().Be(5, "only fresh result disclosure needs another approval");
        broker.Methods.Count(method => string.Equals(method, "tools/call", StringComparison.Ordinal)).Should().Be(2);
        host.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task ScheduledCancellationJoinsTheOutstandingAdapterAndDoesNotReplay()
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), f.ProfileCatalogue, host, f.Time);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var end = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.OnRun = () => started.TrySetResult();
        f.Adapter.Pending = end.Task;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var pending = dispatcher.DispatchAsync(ScheduledRequest(), Bound, cancellation.Token);
        try
        {
            (await Task.WhenAny(started.Task, pending).WaitAsync(Token)).Should().BeSameAs(started.Task);
            await cancellation.CancelAsync();
            pending.IsCompleted.Should().BeFalse();
            host.IsQuiescent.Should().BeFalse();
        }
        finally { end.TrySetResult(f.Adapter.Reply); }
        (await pending).Status.Should().Be(AutomationRunStatus.Uncertain);
        f.Adapter.Calls.Should().Be(1);
        f.Retained!.AssistantResponse.Should().BeNull();
        host.IsQuiescent.Should().BeTrue();
    }

    private static AutomationDispatch ScheduledRequest(ProviderService service = ProviderService.Local) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Report the installed version.", Profile(service), DateTimeOffset.UnixEpoch, false, null);

    private static Task Bound(HostId<SessionIdentity> session, CancellationToken token) => Task.CompletedTask;

    private sealed class ScheduleOwner : IAutomationAdmission
    {
        public long OwnerRevision { get; set; }
        public bool CanDispatch { get; set; } = true;
        public bool CanManage { get; set; }
        internal Func<CancellationToken, Task<bool>>? Wait { get; set; }
        public Task<bool> WaitForManagementAsync(CancellationToken token) => Wait?.Invoke(token) ?? Task.FromResult(CanManage);
    }

    private sealed partial class Fixture : IScheduledConversationStore
    {
        internal Action? DuringScheduledMatch { get; set; }

        public ValueTask<bool> MatchesScheduledIssueAsync(HostId<SessionIdentity> session, ProviderProfileTuple model,
            ModelTurnReason reason, CancellationToken token)
        {
            DuringScheduledMatch?.Invoke();
            return ValueTask.FromResult(Retained is { Request.Origin: RequestOrigin.Scheduled, Execution: null,
                    Outcome: ModelTurnOutcome.Unavailable } issue && issue.Request.SessionId == session && issue.Reason == reason
                && SessionBaseline?.Read().For(model.Service) is { } original && AutomationDraft.SamePinnedModel(original, model));
        }

        public ValueTask<ConversationSubmissionReceipt> RetainScheduledConversationAsync(HostRequest request,
            ProviderProfileTuple model, string body, Func<bool> admitted, CancellationToken token)
        {
            Session = new(request.SessionId, new(1), true);
            Metadata = new(request.SessionId, new(1), SessionName.Derive(body)!);
            SessionBaseline = SessionProviderBaseline.Capture(new(model.Service, [model]));
            return RetainConversationMessageAsync(request, new(1), 1, body, admitted, token);
        }
    }
}
