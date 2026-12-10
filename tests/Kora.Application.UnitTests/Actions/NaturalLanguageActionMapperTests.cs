using System.Diagnostics;
using System.Text.Json;

using AwesomeAssertions;

using Kora.Application.Catalogues;
using Kora.Application.Hosting;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Catalogues;

[Collection("Host tracing")]
public sealed class NaturalLanguageActionMapperTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    public NaturalLanguageActionMapperTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();

    [Fact]
    public async Task Mapping_is_one_tools_off_turn_in_the_exact_foreground_with_voice_audit_and_no_retained_content()
    {
        var f = new InterpretationFixture();
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        var result = await f.Mapper.MapAsync("Kora, private utterance", f.Target, () => f.Current, CancellationToken.None);
        result.Kind.Should().Be(NaturalLanguageActionMapper.Outcome.Clear);
        result.Alias.Should().Be(new VoiceActionCatalogue.MappingAlias("presentation.find", "find next match"));
        f.Contexts.Should().ContainSingle();
        var context = f.Contexts[0];
        context.UserRequest.Should().Be("Kora, private utterance");
        context.Request.SessionId.Should().Be(f.Store.Entry.Authority.SessionId).And.NotBe(root.Request.SessionId);
        context.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        context.ToolMode.Should().Be(ModelToolMode.None);
        context.Evidence.Should().BeEmpty();
        context.SystemPolicy.Should().Contain("find next match").And.NotContain("approve once").And.NotContain("confirm response mode change");
        f.Store.Tasks.Select(item => item.State).Should().Equal(HostTaskState.IntentRecorded,
            HostTaskState.DispatchRecorded, HostTaskState.Succeeded);
        f.Audits.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        f.Audits.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand
            && string.Equals(item.TargetId, context.Request.SessionId.Value.ToString("D"), StringComparison.Ordinal) && item.ReasonCode == null);
        result.Cause.TraceId.Should().Be(f.MappingActivity.TraceId);
        f.Links.Should().ContainSingle().Which.Context.Should().Be(root.Activity!.Context);
        (await result.ModelCurrent(() => true, CancellationToken.None)).Should().BeTrue();
        f.Mapper.IsUnexpired(result).Should().BeTrue();
        f.Time.Now += TimeSpan.FromMinutes(1);
        f.Mapper.IsUnexpired(result).Should().BeFalse();
    }

    [Theory]
    [InlineData("none", null, null, 1, "None")]
    [InlineData("ambiguous", null, null, 1, "Ambiguous")]
    [InlineData("clear", "presentation.find", "find next match", 0.89, "Ambiguous")]
    [InlineData("clear", "presentation.find", "find next match", 0.9, "Clear")]
    [InlineData("clear", "decisions.answer", "approve once", 1, "Ambiguous")]
    [InlineData("clear", "decisions.choose_waiting", "waiting decisions", 1, "Ambiguous")]
    [InlineData("clear", "settings.propose_change", "confirm response mode change", 1, "Ambiguous")]
    [InlineData("clear", "presentation.find", "Find next match", 1, "Ambiguous")]
    [InlineData("clear", "presentation.find", "find text private", 1, "Ambiguous")]
    public async Task Only_high_confidence_exact_membership_can_be_read_back(string match, string? action, string? alias,
        double confidence, string expected)
    {
        var f = new InterpretationFixture { Answer = JsonSerializer.Serialize(new { match, action, alias, confidence }) };
        (await f.MapAsync(TestContext.Current.CancellationToken)).Kind.ToString().Should().Be(expected);
        f.Contexts.Should().ContainSingle();
    }

    [Theory]
    [InlineData("not JSON")]
    [InlineData("{\"match\":\"clear\",\"action\":\"presentation.find\",\"alias\":\"find next match\",\"confidence\":1,\"execute\":true}")]
    public async Task Malformed_proposal_is_clarification_not_dispatch_or_provider_failure(string answer)
    {
        var f = new InterpretationFixture { Answer = answer };
        (await f.MapAsync(TestContext.Current.CancellationToken)).Kind.Should().Be(NaturalLanguageActionMapper.Outcome.Ambiguous);
        f.Store.Tasks[^1].State.Should().Be(HostTaskState.Succeeded);
    }

    [Theory]
    [InlineData(ModelTurnOutcome.Unavailable, false, SecurityAuditOutcome.Succeeded)]
    [InlineData(ModelTurnOutcome.Cancelled, true, SecurityAuditOutcome.Cancelled)]
    [InlineData(ModelTurnOutcome.Unknown, true, SecurityAuditOutcome.Unknown)]
    [InlineData(ModelTurnOutcome.Succeeded, true, SecurityAuditOutcome.Unknown)]
    public async Task Model_outcomes_remain_typed_and_failed_turns_have_no_success_receipt(ModelTurnOutcome outcome,
        bool fails, SecurityAuditOutcome terminal)
    {
        var f = new InterpretationFixture { Outcome = outcome, Answer = null };
        if (fails) { await Assert.ThrowsAnyAsync<Exception>(() => f.MapAsync(TestContext.Current.CancellationToken)); }
        else { (await f.MapAsync(TestContext.Current.CancellationToken)).Kind.Should().Be(NaturalLanguageActionMapper.Outcome.Unavailable); }
        f.Audits[^1].Outcome.Should().Be(terminal);
        f.Store.Tasks[^1].State.Should().Be(fails
            ? outcome == ModelTurnOutcome.Cancelled ? HostTaskState.Failed : HostTaskState.Unknown
            : HostTaskState.Succeeded);
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, false)]
    [InlineData(RequestOrigin.HostSystem, false)]
    [InlineData(RequestOrigin.ActivatedVoice, true)]
    public async Task Mapping_never_relabels_a_foreign_channel_or_model_invocation(RequestOrigin origin, bool invocation)
    {
        var f = new InterpretationFixture();
        var request = HostRequest.Create(origin);
        if (invocation) { request = new(request.RequestId, request.SessionId, request.TaskId, origin, new(Guid.NewGuid())); }
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Mapper.MapAsync("private", f.Target, () => true, CancellationToken.None));
        f.Contexts.Should().BeEmpty();
        f.Store.Tasks.Should().BeEmpty();
        f.Audits.Should().BeEmpty();
    }

    [Theory]
    [InlineData("source", false)]
    [InlineData("control", false)]
    [InlineData("target", false)]
    [InlineData("metadata", false)]
    [InlineData("source", true)]
    [InlineData("control", true)]
    [InlineData("target", true)]
    [InlineData("metadata", true)]
    public async Task Source_changes_before_or_during_the_await_never_release_a_proposal(string change, bool during)
    {
        var f = new InterpretationFixture();
        void Change()
        {
            if (change is "source") { f.Current = false; }
            if (change is "control") { f.ControlRevision++; }
            if (change is "target") { f.Target.Retire(); }
            if (change is "metadata") { f.Store.Entry = f.Store.Entry with { Authority = f.Store.Entry.Authority with { IsActive = false } }; }
        }
        if (during) { f.BeforeReply = Change; }
        else if (change is "control") { f.CanControl = false; }
        else { Change(); }
        await Assert.ThrowsAsync<OperationCanceledException>(() => f.MapAsync(TestContext.Current.CancellationToken));
        f.Contexts.Should().HaveCount(during ? 1 : 0);
        if (during) { f.Audits[^1].Outcome.Should().Be(SecurityAuditOutcome.Cancelled); }
        else { f.Audits.Should().BeEmpty(); }
    }

    [Theory]
    [InlineData("control")]
    [InlineData("permission")]
    [InlineData("target")]
    [InlineData("metadata")]
    [InlineData("source")]
    [InlineData("model")]
    [InlineData("late")]
    public async Task Confirmation_rechecks_the_exact_current_source_and_model(string change)
    {
        var f = new InterpretationFixture();
        var result = await f.MapAsync(TestContext.Current.CancellationToken);
        if (change is "control") { f.ControlRevision++; }
        if (change is "permission") { f.CanControl = false; }
        if (change is "target") { f.Target.Retire(); }
        if (change is "metadata") { f.Store.Entry = f.Store.Entry with { Authority = f.Store.Entry.Authority with { Generation = new(2) } }; }
        if (change is "source") { f.Current = false; }
        if (change is "model") { f.ModelCurrent = false; }
        if (change is "late") { f.DuringCurrent = () => f.ControlRevision++; }
        (await result.ModelCurrent(() => f.Current, CancellationToken.None)).Should().BeFalse();
    }

    [Theory]
    [InlineData("requested-audit")]
    [InlineData("terminal-audit")]
    [InlineData("terminal-store")]
    [InlineData("before-dispatch")]
    [InlineData("cancelled")]
    public async Task Required_receipt_or_cancellation_failures_are_explicit_and_never_success_shaped(string fault)
    {
        var f = new InterpretationFixture();
        if (fault is "requested-audit") { f.FailAudit = SecurityAuditOutcome.Requested; }
        if (fault is "terminal-audit") { f.FailAudit = SecurityAuditOutcome.Succeeded; }
        if (fault is "terminal-store") { f.Store.FailTerminal = true; }
        if (fault is "before-dispatch") { f.BeforeAudit = () => f.Current = false; }
        using var cancellation = new CancellationTokenSource();
        if (fault is "cancelled") { cancellation.Cancel(); }
        await Assert.ThrowsAnyAsync<Exception>(() => f.MapAsync(cancellation.Token));
        if (fault is "requested-audit" or "before-dispatch" or "cancelled") { f.Contexts.Should().BeEmpty(); }
        if (fault is "terminal-store") { f.Audits.Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded); }
    }

    internal sealed class InterpretationFixture : ISessionWorkspaceAccess, ISecurityAuditLog
    {
        internal InterpretationStore Store { get; } = new();
        internal MappingTime Time { get; } = new();
        internal ForegroundConversationTarget Target { get; }
        internal NaturalLanguageActionMapper Mapper { get; }
        internal bool Current { get; set; } = true;
        internal bool ModelCurrent { get; set; } = true;
        internal string? Answer { get; set; } = "{\"match\":\"clear\",\"action\":\"presentation.find\",\"alias\":\"find next match\",\"confidence\":1}";
        internal ModelTurnOutcome Outcome { get; set; } = ModelTurnOutcome.Succeeded;
        internal Action? BeforeReply { get; set; }
        internal Action? BeforeAudit { get; set; }
        internal Action? DuringCurrent { get; set; }
        internal SecurityAuditOutcome? FailAudit { get; set; }
        internal List<ModelContextEnvelope> Contexts { get; } = [];
        internal List<SecurityAuditEvent> Audits { get; } = [];
        internal ActivityContext MappingActivity { get; private set; }
        internal ActivityLink[] Links { get; private set; } = [];
        public bool CanInspect => CanControl;
        public bool CanControl { get; set; } = true;
        public long ControlRevision { get; set; }

        internal InterpretationFixture()
        {
            Target = new(Store.Entry, () => Current);
            Mapper = new(Store, new(Store), this, this, Time, (context, admitted, token) =>
            {
                admitted().Should().BeTrue();
                Contexts.Add(context);
                MappingActivity = Activity.Current!.Context;
                Links = Activity.Current.Links.ToArray();
                BeforeReply?.Invoke();
                return Task.FromResult(new NaturalLanguageActionMapper.ModelReply(
                    new(Outcome, ModelTurnReason.ProviderOutcome, Response: Answer is null ? null : new(Answer, null)),
                    (current, _) =>
                    {
                        DuringCurrent?.Invoke();
                        return Task.FromResult(ModelCurrent && current());
                    }));
            });
        }

        internal async Task<NaturalLanguageActionMapper.Interpretation> MapAsync(CancellationToken token = default)
        {
            using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Request);
            return await Mapper.MapAsync("private utterance", Target, () => Current, token);
        }

        public void Write(SecurityAuditEvent auditEvent)
        {
            BeforeAudit?.Invoke();
            if (FailAudit == auditEvent.Outcome) { throw new IOException("Synthetic audit failure"); }
            Audits.Add(auditEvent);
        }

        internal sealed class InterpretationStore : AudioControlTestStore
        {
            internal SessionWorkspaceEntry Entry { get; set; } = new(new(new(Guid.NewGuid()), new(1), true), null);
            public override ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken token) =>
                ValueTask.FromResult(Entry);
        }

        internal sealed class MappingTime : TimeProvider
        {
            internal DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
            public override DateTimeOffset GetUtcNow() => Now;
        }
    }
}