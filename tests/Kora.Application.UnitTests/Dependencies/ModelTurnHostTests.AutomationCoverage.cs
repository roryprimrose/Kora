using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Automations;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData("automation")]
    [InlineData("claim")]
    [InlineData("service")]
    public async Task ScheduledDispatchRejectsAnUnclaimedOrUnsupportedRunBeforeAnyWork(string fault)
    {
        using var f = new Fixture();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), f.ProfileCatalogue, host, f.Time);
        var run = fault switch
        {
            "automation" => ScheduledRequest() with { AutomationId = Guid.Empty },
            "claim" => ScheduledRequest() with { ClaimId = Guid.Empty },
            _ => ScheduledRequest() with { Model = Profile(ProviderService.Codex) },
        };
        await dispatcher.Invoking(d => d.DispatchAsync(run, Bound, Token)).Should().ThrowAsync<InvalidDataException>();
        f.ProfileCatalogue.Calls.Should().Be(0);
        f.RetainCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("closed")]
    [InlineData("mode")]
    [InlineData("metadata-wait")]
    [InlineData("metadata-stopped")]
    public async Task ScheduledPreflightThatLosesItsHostNeverRetainsAnIssue(string change)
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        var owner = new ScheduleOwner { CanManage = string.Equals(change, "metadata-wait", StringComparison.Ordinal) };
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        await using var refresh = new ProviderCatalogueRefreshService(f.ProfileCatalogue, f.Time,
            NullLogger<ProviderCatalogueRefreshService>.Instance);
        ApplicationLifecycleReview? review = null;
        if (string.Equals(change, "owner", StringComparison.Ordinal))
        { f.ProfileCatalogue.BeforeObservation = () => { owner.OwnerRevision++; return Task.CompletedTask; }; }
        if (string.Equals(change, "closed", StringComparison.Ordinal))
        {
            f.ProfileCatalogue.BeforeObservation = async () => review = await service.ReviewApplicationLifecycleAsync(
                ApplicationLifecycleOperation.Exit, RequestOrigin.LocalUi, () => true, Token);
        }
        IProviderCapabilityCatalogue catalogue = change.StartsWith("metadata", StringComparison.Ordinal) ? refresh : f.ProfileCatalogue;
        ISessionProviderModeSource modes = string.Equals(change, "mode", StringComparison.Ordinal) ? new UnknownModes() : host;
        var dispatcher = new AutomationDispatcher(service, owner, catalogue, modes, f.Time);
        try
        {
            var result = await dispatcher.DispatchAsync(ScheduledRequest(), (_, _) => throw new InvalidOperationException("Not bound."), Token);
            result.Status.Should().Be(AutomationRunStatus.NotSubmitted);
        }
        finally { review?.Dispose(); }
        f.RetainCalls.Should().Be(0);
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task ScheduledMetadataStoppedDuringObservationClosesTheHostInsteadOfBlocking()
    {
        using var f = new Fixture { Current = false, CanControl = false };
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.Time.AdditionalExpectedDeadline = TimeSpan.FromMinutes(15);
        await using var refresh = new ProviderCatalogueRefreshService(f.ProfileCatalogue, f.Time,
            NullLogger<ProviderCatalogueRefreshService>.Instance);
        refresh.BindAdmission(() => new(false, new(true, true)), _ => true);
        await refresh.StartAsync(Token);
        f.ProfileCatalogue.BeforeObservation = () => refresh.StopAsync(Token);
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), refresh, host, f.Time);
        (await dispatcher.DispatchAsync(ScheduledRequest(), Bound, Token)).Status.Should().Be(AutomationRunStatus.NotSubmitted);
        f.RetainCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("expired", ModelTurnReason.ProviderCatalogueExpired)]
    [InlineData("revision", ModelTurnReason.SavedModelChanged)]
    public async Task ScheduledStaleCatalogueIsAnActionableIssue(string fault, ModelTurnReason reason)
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        if (string.Equals(fault, "expired", StringComparison.Ordinal)) { f.ProfileCatalogue.Expiry = f.Time.GetUtcNow(); }
        else { f.ProfileCatalogue.Revision = 2; }
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), f.ProfileCatalogue, host, f.Time);
        (await dispatcher.DispatchAsync(ScheduledRequest(), Bound, Token)).Status.Should().Be(AutomationRunStatus.Blocked);
        f.Retained!.Reason.Should().Be(reason);
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task ScheduledIssueMatchThatOutlivesItsOwnerIsNotGrouped()
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.Model = "replacement";
        var owner = new ScheduleOwner();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, owner, f.ProfileCatalogue, host, f.Time);
        var run = ScheduledRequest();
        (await dispatcher.DispatchAsync(run, Bound, Token)).Status.Should().Be(AutomationRunStatus.Blocked);
        f.DuringScheduledMatch = () => owner.OwnerRevision++;
        var next = run with { ClaimId = Guid.NewGuid(), BlockedSessionId = f.Retained!.Request.SessionId };
        (await dispatcher.DispatchAsync(next, (_, _) => throw new InvalidOperationException("Not bound."), Token))
            .Status.Should().Be(AutomationRunStatus.NotSubmitted);
        f.RetainCalls.Should().Be(1);
    }

    [Fact]
    public async Task ScheduledDispatchAfterConversationShutdownDoesNothing()
    {
        using var f = new Fixture();
        var host = f.ConfiguredProfiles();
        var service = f.ConversationService(host, execution: host);
        await service.DisposeAsync();
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), f.ProfileCatalogue, host, f.Time);
        (await dispatcher.DispatchAsync(ScheduledRequest(), Bound, Token)).Status.Should().Be(AutomationRunStatus.NotSubmitted);
        f.ProfileCatalogue.Calls.Should().Be(0);
        f.RetainCalls.Should().Be(0);
    }

    [Fact]
    public async Task ScheduledSubmissionCancelledAfterRetentionIsNotSubmitted()
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, new ScheduleOwner(), f.ProfileCatalogue, host, f.Time);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        f.AfterRetain = cancellation.Cancel;
        (await dispatcher.DispatchAsync(ScheduledRequest(), Bound, cancellation.Token)).Status
            .Should().Be(AutomationRunStatus.NotSubmitted);
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task ScheduledOwnershipLostAfterTheFinalDispatcherCheckIsNotSubmitted()
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        var owner = new RacingOwner();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var dispatcher = new AutomationDispatcher(service, owner, f.ProfileCatalogue, host, f.Time);
        (await dispatcher.DispatchAsync(ScheduledRequest(), (_, _) => { owner.RemainingDispatchReads = 1; return Task.CompletedTask; },
            Token)).Status.Should().Be(AutomationRunStatus.NotSubmitted);
        f.RetainCalls.Should().Be(0);
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task ScheduledSubmissionWithoutTheModelHostCannotStart()
    {
        using var f = new Fixture();
        await using var service = f.ConversationService(new NoModelHost());
        var scheduled = new ScheduledConversation(HostRequest.Create(RequestOrigin.Scheduled), Profile(), new ScheduleOwner());
        var catalogue = (await f.ProfileCatalogue.ObserveAsync(Token)).For(ProviderService.Local);
        (await service.ScheduledRegistrationReason(scheduled, catalogue, Token)).Should().Be(ModelTurnReason.GenerationNotEnabled);
        var receipt = await service.SubmitScheduled(scheduled, "Report the installed version.", Token);
        receipt.Message.Reason.Should().Be(ModelTurnReason.GenerationNotEnabled);
        receipt.Message.Execution.Should().BeNull();
        f.Adapter.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, ModelTurnOutcome.Unavailable, ModelTurnReason.InvalidPolicy, false, null)]
    [InlineData(RequestOrigin.Scheduled, null, null, false, null)]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Succeeded, null, true, null)]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed, false, "stopped before sending")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unknown, ModelTurnReason.ProviderOutcome, true, "without a confirmed result")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Cancelled, ModelTurnReason.ProviderOutcome, false, "cancelled before sending")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.AuthenticationRequired, ModelTurnReason.ProviderOutcome, false, "saved account")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.SavedAccountUnavailable, false, "saved account")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderSignInRequired, false, "saved account")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.InvalidPolicy, false, "processing settings")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.HandoffReviewRequired, false, "processing settings")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.EgressNotAdmitted, false, "processing settings")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderDisabled, false, "is off")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderCatalogueUnavailable, false, "isn't current")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderCatalogueExpired, false, "isn't current")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.SavedOptionUnavailable, false, "effort or context")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.UnregisteredModel, false, "saved model")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.PolicyChanged, false, "saved model")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.SavedModelChanged, false, "saved model")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.GenerationNotEnabled, false, "isn't ready")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.QualificationPending, false, "isn't ready")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderBusy, true, "was busy")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.EnvelopeLimitExceeded, false, "too long")]
    [InlineData(RequestOrigin.Scheduled, ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderOutcome, true, "didn't finish")]
    public void ScheduledIssueExplainsTheActualStopAndItsRecovery(RequestOrigin origin, ModelTurnOutcome? outcome,
        ModelTurnReason? reason, bool executed, string? expected)
    {
        var request = HostRequest.Create(origin);
        var message = new ConversationMessage(request, new(1), 1, 2, DateTimeOffset.UnixEpoch, "Report.", outcome, reason);
        if (executed)
        {
            message = message with
            {
                Revision = 3, Version = 2, ExecutionMetadataRevision = 1,
                Execution = new(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate),
            };
        }
        var issue = AutomationDispatcher.DescribeIssue(message);
        if (expected is null) { issue.Should().BeNull(); }
        else { issue.Should().Contain(expected); }
    }

    [Theory]
    [InlineData("disposed", ProviderService.Local, ModelTurnReason.HostAdmissionClosed)]
    [InlineData("owner", ProviderService.Local, ModelTurnReason.HostAdmissionClosed)]
    [InlineData("metadata", ProviderService.Local, ModelTurnReason.QualificationPending)]
    [InlineData("no-profiles", ProviderService.Local, ModelTurnReason.QualificationPending)]
    [InlineData("missing-model", ProviderService.Local, ModelTurnReason.QualificationPending)]
    [InlineData("owner-during-resolve", ProviderService.Local, ModelTurnReason.HostAdmissionClosed)]
    [InlineData("disposed-during-resolve", ProviderService.Local, ModelTurnReason.HostAdmissionClosed)]
    [InlineData("metadata-during-resolve", ProviderService.Local, ModelTurnReason.QualificationPending)]
    [InlineData("catalogue-expired-during-resolve", ProviderService.Local, ModelTurnReason.QualificationPending)]
    [InlineData("unregistered", ProviderService.Local, ModelTurnReason.QualificationPending)]
    [InlineData("other-selection", ProviderService.Local, ModelTurnReason.QualificationPending)]
    [InlineData("unqualified", ProviderService.Local, ModelTurnReason.QualificationPending)]
    [InlineData("unreviewed", ProviderService.Copilot, ModelTurnReason.QualificationPending)]
    [InlineData("unreviewed", ProviderService.Claude, ModelTurnReason.QualificationPending)]
    [InlineData("generic-adapter", ProviderService.Copilot, ModelTurnReason.QualificationPending)]
    [InlineData("generic-adapter", ProviderService.Claude, ModelTurnReason.QualificationPending)]
    [InlineData("unsupported", ProviderService.Codex, ModelTurnReason.QualificationPending)]
    [InlineData("current", ProviderService.Local, ModelTurnReason.None)]
    [InlineData("claude", ProviderService.Claude, ModelTurnReason.None)]
    public async Task ScheduledRegistrationProbeQualifiesOnlyTheLiveExactAdapter(string state, ProviderService service,
        ModelTurnReason expected)
    {
        using var f = new Fixture();
        var owner = new ScheduleOwner();
        var scheduled = new ScheduledConversation(HostRequest.Create(RequestOrigin.Scheduled), Profile(service), owner);
        ModelTurnHost? host = null;
        ProviderCatalogueObservation? observation = null;
        var source = new RegistrationSource
        {
            Resolve = async (selection, _, _) =>
            {
                switch (state)
                {
                    case "owner-during-resolve": owner.CanDispatch = false; break;
                    case "disposed-during-resolve": await host!.DisposeAsync(); break;
                    case "metadata-during-resolve": scheduled.PrivateMetadata = (observation!, static () => false); break;
                    case "catalogue-expired-during-resolve": f.Time.Now = f.ProfileCatalogue.Expiry; break;
                }
                return state switch
                {
                    "unregistered" => null,
                    "other-selection" => new(selection with { Provider = ModelProviderIdentity.Codex }, Fixture.Gates(selection),
                        f.Time.Now.AddMinutes(1), f.Adapter),
                    "unqualified" => new(selection, Fixture.Gates(selection), f.Time.Now, f.Adapter),
                    _ => new(selection, Fixture.Gates(selection), f.Time.Now.AddMinutes(1), f.Adapter),
                };
            },
        };
        host = state switch
        {
            "no-profiles" => f.ConfiguredProfiles(missingSessionStore: true),
            "unreviewed" => f.ConfiguredProfiles(),
            "claude" => f.ClaudeProfiles(new ClaudeRuntime(), new(f, f.Time)),
            "generic-adapter" => f.ClaudeProfiles(new ClaudeRuntime(), new(f, f.Time), registrationSource: source),
            _ => f.ConfiguredProfiles(registrationSource: source),
        };
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        if (string.Equals(state, "missing-model", StringComparison.Ordinal)) { f.ProfileCatalogue.Model = "replacement"; }
        observation = await f.ProfileCatalogue.ObserveAsync(Token);
        switch (state)
        {
            case "disposed": await host.DisposeAsync(); break;
            case "owner": owner.CanDispatch = false; break;
            case "metadata": scheduled.PrivateMetadata = (observation, static () => false); break;
        }
        (await host.ScheduledRegistrationReason(scheduled, observation.For(service), Token)).Should().Be(expected);
        f.Adapter.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData("origin", ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed)]
    [InlineData("invocation", ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed)]
    [InlineData("context", ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed)]
    [InlineData("activity", ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed)]
    [InlineData("owner", ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed)]
    [InlineData("evidence", ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed)]
    [InlineData("no-configuration", ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed)]
    [InlineData("no-sessions", ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed)]
    [InlineData("unreviewed", ModelTurnOutcome.DeniedEgress, ModelTurnReason.EgressNotAdmitted)]
    [InlineData("no-source", ModelTurnOutcome.DeniedEgress, ModelTurnReason.EgressNotAdmitted)]
    [InlineData("stale-source", ModelTurnOutcome.DeniedEgress, ModelTurnReason.EgressNotAdmitted)]
    [InlineData("model-changed", ModelTurnOutcome.Unavailable, ModelTurnReason.UnregisteredModel)]
    public async Task ScheduledHostedAdmissionNeedsTheExactLiveScheduleBeforeAnyReview(string fault, ModelTurnOutcome outcome,
        ModelTurnReason reason)
    {
        using var f = new Fixture();
        var owner = new ScheduleOwner();
        var runtime = new ClaudeRuntime();
        var host = f.ClaudeProfiles(runtime, new(f, f.Time),
            configuration: !string.Equals(fault, "no-configuration", StringComparison.Ordinal),
            sessions: !string.Equals(fault, "no-sessions", StringComparison.Ordinal),
            composeReviews: !string.Equals(fault, "unreviewed", StringComparison.Ordinal));
        var request = fault switch
        {
            "origin" => HostRequest.Create(RequestOrigin.LocalUi),
            "invocation" => new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()),
                RequestOrigin.Scheduled, new(Guid.NewGuid())),
            _ => HostRequest.Create(RequestOrigin.Scheduled),
        };
        f.Request = request;
        var model = Profile(ProviderService.Claude);
        await f.RetainScheduledConversationAsync(request, model, "Report the installed version.", static () => true, Token);
        var scheduled = new ScheduledConversation(request, model, owner);
        var context = fault switch
        {
            "context" => f.Context(HostRequest.Create(RequestOrigin.Scheduled), toolMode: ModelToolMode.None),
            "evidence" => new ModelContextEnvelope(request, "policy", "request-secret",
                [new ModelContextEvidence(new(Guid.NewGuid()), request, new(1), "excerpt", ModelEvidenceDisclosure.HostedEligible)],
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.None),
            _ => f.Context(request, toolMode: ModelToolMode.None),
        };
        if (string.Equals(fault, "owner", StringComparison.Ordinal)) { owner.CanDispatch = false; }
        if (string.Equals(fault, "model-changed", StringComparison.Ordinal)) { f.ProfileCatalogue.Model = "replacement"; }
        Func<CancellationToken, ValueTask<bool>>? source = fault switch
        {
            "no-source" => null,
            "stale-source" => static _ => ValueTask.FromResult(false),
            _ => static _ => ValueTask.FromResult(true),
        };
        using var root = string.Equals(fault, "activity", StringComparison.Ordinal) ? null : f.Root();
        var admission = await host.AdmitScheduled(scheduled, context, source, Token);
        admission.Turn.Should().BeNull();
        admission.Result.Outcome.Should().Be(outcome);
        admission.Result.Reason.Should().Be(reason);
        runtime.Sends.Should().BeEmpty();
    }

    [Theory]
    [InlineData("evidence")]
    [InlineData("other-choice")]
    [InlineData("local")]
    [InlineData("claude-tools")]
    [InlineData("interactive-root")]
    [InlineData("other-schedule")]
    [InlineData("owner")]
    public void ScheduledHostedPreparationRequiresTheLiveScheduleAndItsReviewedModel(string fault)
    {
        using var f = new Fixture();
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        f.Request = HostRequest.Create(string.Equals(fault, "interactive-root", StringComparison.Ordinal)
            ? RequestOrigin.LocalUi : RequestOrigin.Scheduled);
        var owner = new ScheduleOwner { CanDispatch = !string.Equals(fault, "owner", StringComparison.Ordinal) };
        var service = fault switch
        {
            "local" => ProviderService.Local,
            "claude-tools" => ProviderService.Claude,
            _ => ProviderService.Copilot,
        };
        var scheduled = new ScheduledConversation(string.Equals(fault, "other-schedule", StringComparison.Ordinal)
            ? HostRequest.Create(RequestOrigin.Scheduled) : f.Request, Profile(service), owner);
        var context = fault switch
        {
            "evidence" => new ModelContextEnvelope(f.Request, "policy", "request-secret",
                [new ModelContextEvidence(new(Guid.NewGuid()), f.Request, new(1), "excerpt", ModelEvidenceDisclosure.HostedEligible)],
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.None),
            "claude-tools" => f.Context(),
            _ => f.Context(toolMode: ModelToolMode.None),
        };
        var profile = string.Equals(fault, "other-choice", StringComparison.Ordinal)
            ? Profile(service) with { Model = new("other-model") } : Profile(service);
        using var root = f.Root();
        reviews.Invoking(item => item.PrepareScheduled(context, profile, scheduled, static _ => ValueTask.FromResult(true)))
            .Should().Throw<InvalidOperationException>();
    }

    private sealed class RacingOwner : IAutomationAdmission
    {
        // Models another thread revoking dispatch after the dispatcher's last synchronous check.
        internal int? RemainingDispatchReads { get; set; }
        public bool CanDispatch
        {
            get
            {
                if (RemainingDispatchReads is not { } remaining) { return true; }
                RemainingDispatchReads = remaining - 1;
                return remaining > 0;
            }
        }
        public bool CanManage => false;
    }

    private sealed class UnknownModes : ISessionProviderModeSource
    {
        public ModelProviderMode Observe(HostId<SessionIdentity> session) => ModelProviderMode.Unknown;
    }

    private sealed class NoModelHost : IModelTurnAdmission
    {
        public bool IsQuiescent => true;
        public Task<ModelTurnAdmission> AdmitAsync(ModelTurnChoice choice, ModelContextEnvelope context,
            ModelHandoffReview? review, CancellationToken token) => throw new InvalidOperationException("Not a scheduled host.");
    }
}
