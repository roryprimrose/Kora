using AwesomeAssertions;

using Kora.Application.Scripts;
using Kora.Application.Interaction;
using Kora.Application.UnitTests.Interaction;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Scripts;

namespace Kora.Application.UnitTests.Scripts;

[Collection("Host tracing")]
public sealed class ScriptRunWorkflowTests
{
    private static readonly ScriptAccessRequest Notes = HostAuthorizationServiceScriptTests.Access(ScriptResourceKind.Program, @"C:\Tools\notes.exe");
    private static readonly ScriptAccessRequest Website = HostAuthorizationServiceScriptTests.Access(ScriptResourceKind.WebAddress, "https://example.com");
    private static readonly ScriptAccessRequest Secret = HostAuthorizationServiceScriptTests.Access(ScriptResourceKind.Program, @"C:\Secret.exe");

    [Theory]
    [InlineData("once", false, true)]
    [InlineData("session", false, true)]
    [InlineData("perpetual", false, false)]
    [InlineData("perpetual", true, true)]
    public async Task SpokenScriptAndAccessAnswersRequireBoundInterpretationAndExplicitAlwaysOptIn(
        string choice, bool allowAlways, bool expected)
    {
        using var fixture = new Fixture(RequestOrigin.ActivatedVoice) { UseVoice = true, ModelScript = true };
        fixture.Interaction.Store.Change(snapshot => snapshot with
        { Policy = snapshot.Policy with { AllowSpokenAlwaysApprovalsDuringCalls = allowAlways } });
        fixture.Answers.Enqueue(choice);
        fixture.Answers.Enqueue(choice);
        var report = await fixture.RunAsync(async (handler, token) =>
        {
            (await handler.ReviewAsync(new([Notes], []), token)).Should().Be(expected);
            (await handler.RequestAccessAsync(Notes, token)).Should().Be(
                expected ? ScriptAccessDecision.Allowed : ScriptAccessDecision.Denied);
            return new(expected ? ScriptRunOutcome.Completed : ScriptRunOutcome.Declined);
        });
        report.Succeeded.Should().Be(expected);
        fixture.Audit.Events.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
        fixture.Interaction.Store.Snapshot.Grants.Should().OnlyContain(grant =>
            grant.CreatorChannel == RequestOrigin.ActivatedVoice);
        if (!expected) { fixture.Interaction.Store.Snapshot.Grants.Should().BeEmpty(); }
    }

    [Fact]
    public async Task ApproveAllStillRequiresTheModelScriptsOwnSpokenDecision()
    {
        using var fixture = new Fixture(RequestOrigin.ActivatedVoice) { UseVoice = true, ModelScript = true };
        fixture.Interaction.Store.Change(snapshot => snapshot with
        { Permission = Kora.Core.Authorization.SessionPermission.SessionPermissionPolicy.Default(snapshot.Session) with
            { Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll } });
        fixture.Answers.Enqueue("once");
        await fixture.RunAsync(async (handler, token) =>
        {
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            (await handler.RequestAccessAsync(Notes, token)).Should().Be(ScriptAccessDecision.Allowed);
            return new(ScriptRunOutcome.Completed);
        });
        fixture.Presented.Should().Be(1);
        fixture.Interaction.Store.Snapshot.Grants.Should().ContainSingle()
            .Which.CreatorChannel.Should().Be(RequestOrigin.ActivatedVoice);
    }

    [Fact]
    public async Task A_reviewed_run_asks_once_per_unset_resource()
    {
        using var fixture = new Fixture();
        fixture.Answers.Enqueue("once");
        fixture.Answers.Enqueue("once");
        fixture.Answers.Enqueue("session");
        fixture.Answers.Enqueue("never");
        var report = await fixture.RunAsync(async (handler, token) =>
        {
            (await handler.ReviewAsync(new([Notes], []), token)).Should().BeTrue();
            (await handler.RequestAccessAsync(Notes, token)).Should().Be(ScriptAccessDecision.Allowed);
            (await handler.RequestAccessAsync(Website, token)).Should().Be(ScriptAccessDecision.Allowed);
            (await handler.RequestAccessAsync(Website, token)).Should().Be(ScriptAccessDecision.Allowed);
            (await handler.RequestAccessAsync(Secret, token)).Should().Be(ScriptAccessDecision.Denied);
            (await handler.RequestAccessAsync(Secret, token)).Should().Be(ScriptAccessDecision.Denied);
            (await handler.ReviewAsync(new([], []), token)).Should().BeFalse();
            return new(ScriptRunOutcome.Completed, "done");
        });

        report.Succeeded.Should().BeTrue();
        fixture.Presented.Should().Be(4);
        fixture.Reviews.Select(review => review.SourceId).Should().Equal(
            "script-review", "script-access", "script-access", "script-access", "script-access", "script-access");
        fixture.Reviews.Select(review => review.Proposal.Request.InvocationId).Distinct().Should().HaveCount(6);
        fixture.Reviews.Should().OnlyContain(review => review.Proposal.Request.TaskId == fixture.Request.TaskId);
        fixture.Interaction.Store.Snapshot.Grants.Select(grant => grant.Scope).Should().BeEquivalentTo(
            [OperationGrantScope.Once, OperationGrantScope.Once, OperationGrantScope.Session, OperationGrantScope.Never]);
        fixture.Audit.Events.Select(item => (item.ActionId, item.Outcome, item.ReasonCode)).Should().Equal(
            ("script.run", SecurityAuditOutcome.Requested, null), ("script.run", SecurityAuditOutcome.Succeeded, "script-completed"));
        fixture.Audit.Events.Should().OnlyContain(item => item.Category == SecurityAuditCategory.ScriptExecution
            && item.TargetId == fixture.Request.TaskId.Value.ToString("D") && item.Initiator == SecurityAuditInitiator.LocalUser);
    }

    [Theory]
    [InlineData("never")]
    [InlineData("cancel")]
    public async Task Declining_the_review_denies_everything_the_script_then_asks_for(string answer)
    {
        using var fixture = new Fixture(RequestOrigin.ActivatedVoice);
        fixture.Answers.Enqueue(answer);
        var report = await fixture.RunAsync(async (handler, token) =>
        {
            (await handler.ReviewAsync(new([], []), token)).Should().BeFalse();
            (await handler.RequestAccessAsync(Notes, token)).Should().Be(ScriptAccessDecision.Denied);
            return new(ScriptRunOutcome.Declined);
        });
        report.Succeeded.Should().BeFalse();
        fixture.Presented.Should().Be(1);
        fixture.Audit.Events.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
        fixture.Audit.Events[1].ReasonCode.Should().Be("script-declined");
    }

    [Fact]
    public async Task Nothing_is_asked_or_requested_before_the_review_and_cancel_run_reaches_the_host()
    {
        using var fixture = new Fixture();
        fixture.Answers.Enqueue("once");
        fixture.Answers.Enqueue("cancel");
        var report = await fixture.RunAsync(async (handler, token) =>
        {
            (await handler.RequestAccessAsync(Notes, token)).Should().Be(ScriptAccessDecision.Denied);
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            (await handler.RequestAccessAsync(Notes, token)).Should().Be(ScriptAccessDecision.CancelRun);
            return new(ScriptRunOutcome.Cancelled, "partial");
        });
        report.Succeeded.Should().BeFalse();
        fixture.Presented.Should().Be(2);
        fixture.Audit.Events[1].Outcome.Should().Be(SecurityAuditOutcome.Cancelled);
    }

    [Theory]
    [InlineData(ScriptRunOutcome.CompletedWithErrors, SecurityAuditOutcome.Failed, "script-completed-with-errors")]
    [InlineData(ScriptRunOutcome.Invalid, SecurityAuditOutcome.Failed, "script-invalid")]
    [InlineData(ScriptRunOutcome.Cancelled, SecurityAuditOutcome.Cancelled, "script-cancelled")]
    [InlineData(ScriptRunOutcome.TimedOut, SecurityAuditOutcome.Failed, "script-timed-out")]
    [InlineData(ScriptRunOutcome.Unavailable, SecurityAuditOutcome.Failed, "script-host-unavailable")]
    [InlineData(ScriptRunOutcome.Failed, SecurityAuditOutcome.Failed, "script-host-failed")]
    public async Task Each_run_outcome_has_a_truthful_terminal_audit(ScriptRunOutcome outcome,
        SecurityAuditOutcome audited, string reason)
    {
        using var fixture = new Fixture();
        var report = await fixture.RunAsync(async (handler, token) =>
        {
            fixture.Answers.Enqueue("once");
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            return new(outcome);
        });
        report.Succeeded.Should().BeFalse();
        fixture.Audit.Events[1].Outcome.Should().Be(audited);
        fixture.Audit.Events[1].ReasonCode.Should().Be(reason);
    }

    [Fact]
    public async Task Host_failures_and_cancellation_are_audited_and_rethrown()
    {
        using var fixture = new Fixture();
        var cancelled = () => fixture.RunAsync((_, _) => throw new OperationCanceledException());
        await cancelled.Should().ThrowAsync<OperationCanceledException>();
        var failed = () => fixture.RunAsync((_, _) => throw new IOException("host"));
        await failed.Should().ThrowAsync<IOException>();
        fixture.Audit.Events.Select(item => item.ReasonCode).Should().Equal(null, "script-cancelled", null, "script-host-failed");
    }

    [Theory]
    [InlineData("no-invocation")]
    [InlineData("system")]
    [InlineData("cancelled")]
    [InlineData("retired")]
    [InlineData("changed-script")]
    public async Task A_run_needs_the_original_users_current_invocation(string fault)
    {
        using var fixture = new Fixture(fault is "system" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi) { Fault = fault };
        var request = fault is "no-invocation"
            ? new HostRequest(fixture.Request.RequestId, fixture.Request.SessionId, fixture.Request.TaskId, fixture.Request.Origin)
            : fixture.Request;
        if (fault is "retired") { fixture.Admitted = false; }
        var run = () => fixture.RunAsync((_, _) => Task.FromResult(new ScriptRunResult(ScriptRunOutcome.Completed)),
            request, fault is "cancelled");
        await run.Should().ThrowAsync<InvalidOperationException>();
        fixture.Audit.Events.Should().BeEmpty();
        fixture.HostRuns.Should().Be(0);
    }

    [Theory]
    [InlineData("consumed-without-admission")]
    [InlineData("consumed-other-proposal")]
    [InlineData("denied")]
    [InlineData("approved-without-grant")]
    [InlineData("expired")]
    [InlineData("without-question")]
    [InlineData("pending-question")]
    [InlineData("other-grant-proposal")]
    [InlineData("other-presented-proposal")]
    [InlineData("other-question")]
    [InlineData("spoken-answer")]
    [InlineData("missing-readback")]
    [InlineData("stale-readback")]
    [InlineData("other-answer-proposal")]
    [InlineData("other-answer-spec")]
    [InlineData("other-answer-generation")]
    [InlineData("system-answer")]
    [InlineData("consume-refused")]
    [InlineData("consume-without-admission")]
    [InlineData("consume-other-proposal")]
    [InlineData("retired-while-asking")]
    [InlineData("retired-before-asking")]
    public async Task Any_answer_that_does_not_exactly_admit_this_resource_denies_it(string fault)
    {
        using var fixture = new Fixture { Fault = fault };
        fixture.Answers.Enqueue("once");
        fixture.Answers.Enqueue("once");
        await fixture.RunAsync(async (handler, token) =>
        {
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            fixture.Faulting = true;
            if (fault is "retired-before-asking") { fixture.Admitted = false; }
            (await handler.RequestAccessAsync(Notes, token)).Should().Be(ScriptAccessDecision.Denied);
            return new(ScriptRunOutcome.Completed);
        });
        fixture.Presented.Should().Be(fault is "retired-before-asking" ? 1 : 2);
    }

    [Fact]
    public async Task A_presenter_failure_or_cancellation_fails_the_question_and_reaches_the_host()
    {
        using var fixture = new Fixture { Fault = "throw" };
        fixture.Answers.Enqueue("once");
        await fixture.RunAsync(async (handler, token) =>
        {
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            fixture.Faulting = true;
            await FluentActions.Awaiting(() => handler.RequestAccessAsync(Notes, token)).Should().ThrowAsync<IOException>();
            fixture.Fault = "throw-cancelled";
            await FluentActions.Awaiting(() => handler.RequestAccessAsync(Notes, token)).Should().ThrowAsync<OperationCanceledException>();
            await FluentActions.Awaiting(() => handler.RequestAccessAsync(Notes, new CancellationToken(true)))
                .Should().ThrowAsync<OperationCanceledException>();
            await FluentActions.Awaiting(() => handler.ReviewAsync(null!, token)).Should().ThrowAsync<ArgumentNullException>();
            await FluentActions.Awaiting(() => handler.RequestAccessAsync(null!, token)).Should().ThrowAsync<ArgumentNullException>();
            return new(ScriptRunOutcome.Completed);
        }, ambient: true);
        await FluentActions.Awaiting(() => new ScriptRunWorkflow(fixture.Host, fixture.Interaction.Authorization, fixture.Audit)
            .RunAsync(null!, CancellationToken.None)).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public void Reviewed_text_identity_binds_its_content()
    {
        var reviewed = ScriptIdentity.ForReviewedText("Tidy", "'a'");
        reviewed.Id.Should().StartWith("script.").And.HaveLength(39);
        reviewed.ContentDigest.Should().HaveLength(64);
        reviewed.ModelPurpose.Should().BeNull();
        reviewed.Should().NotBe(ScriptIdentity.ForReviewedText("Tidy", "'b'"));
        FluentActions.Invoking(() => ScriptIdentity.ForReviewedText(" ", "x")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => ScriptIdentity.ForReviewedText("n", null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Questions_describe_each_resource_and_operation_in_plain_words()
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var invocation = new HostRequest(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid()));
        string Text(ScriptResourceKind kind, string target, ScriptOperation operation) =>
            ScriptPermissionReview.ForAccess(invocation, "Tidy", new(ScriptResource.Create(kind, target), operation))
                .CreateSpec(_ => ScriptPermissionState.Ask).Text;
        Text(ScriptResourceKind.Program, @"C:\a.exe", ScriptOperation.Run).Should().StartWith("The script \"Tidy\" wants to run program:")
            .And.Contain("runs with your normal Windows account access");
        Text(ScriptResourceKind.WebAddress, "https://example.com/x", ScriptOperation.Contact).Should().Contain("contact website")
            .And.Contain("every page on it").And.NotContain("/x");
        Text(ScriptResourceKind.Program, @"C:\" + new string('a', 1600), ScriptOperation.Run).Should().Contain(new string('a', 1497) + "...");

        var access = ScriptPermissionReview.ForAccess(invocation, "Tidy", Notes);
        access.ReviewText.Should().Be("Run program:\n" + Notes.Resource.Target);
        access.Listed.Should().BeEmpty();
        access.Candidates.Select(binding => binding.ActionId).Should().Equal("script.program");
        access.Candidates[0].Target!.Kind.Should().Be(PermissionGrantArtifactKind.Program);
        access.Candidates[0].Target!.Label.Should().Be(@"C:\Tools\notes.exe");
        ScriptPermissionReview.Governing(ScriptResource.Create(ScriptResourceKind.Program, @"C:\a.exe")).Single()
            .Target!.Kind.Should().Be(PermissionGrantArtifactKind.Program);
        ScriptPermissionReview.Governing(ScriptResource.Create(ScriptResourceKind.WebAddress, "https://example.com")).Single()
            .Target!.Kind.Should().Be(PermissionGrantArtifactKind.Uri);

        var script = new ScriptRunDefinition("Tidy", "'x'", TimeSpan.FromMinutes(1));
        var identity = ScriptIdentity.ForReviewedText("Tidy", "'x'");
        ScriptPermissionReview.ForScript(invocation, identity, script, new([], [])).CreateSpec(_ => ScriptPermissionState.Ask)
            .Text.Should().Contain("didn't find any programs or websites").And.Contain("Scripts can't use files or folders yet.");
        var many = Enumerable.Range(0, 200).Select(index => new ScriptAccessRequest(
            ScriptResource.Create(ScriptResourceKind.Program, $@"C:\{new string('f', 40)}\{index}.exe"), ScriptOperation.Run));
        var spec = ScriptPermissionReview.ForScript(invocation, identity, script, new(many, [])).CreateSpec(_ => ScriptPermissionState.Ask);
        spec.Text.Should().MatchRegex(@"- and \d+ more");
        spec.Text.Length.Should().BeLessThanOrEqualTo(4096);
        var target = ScriptPermissionReview.ForScript(invocation, identity, script, new([], [])).Proposal.Binding.Target!;
        target.Kind.Should().Be(PermissionGrantArtifactKind.Tool);
        target.Scope.Should().BeNull();
        target.Label.Should().Be("Tidy");

        FluentActions.Invoking(() => ScriptPermissionReview.ForScript(invocation, null!, script, new([], []))).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => ScriptPermissionReview.ForScript(invocation, identity, null!, new([], []))).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => ScriptPermissionReview.ForScript(invocation, identity, script, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => ScriptPermissionReview.ForAccess(invocation, " ", Notes)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => ScriptPermissionReview.ForAccess(invocation, "Tidy", null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => ScriptPermissionReview.Governing(null!)).Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(ScriptRunOutcome.Completed, "\"Tidy\" finished.", "It didn't show any output.")]
    [InlineData(ScriptRunOutcome.CompletedWithErrors, "\"Tidy\" finished with errors.", "It didn't show any output.")]
    [InlineData(ScriptRunOutcome.Declined, "\"Tidy\" didn't run.", "You chose not to run it")]
    [InlineData(ScriptRunOutcome.Invalid, "\"Tidy\" has mistakes, so it didn't run.", "PowerShell found these mistakes:\nLine 2: Missing brace")]
    [InlineData(ScriptRunOutcome.Cancelled, "\"Tidy\" was stopped.", "stays changed")]
    [InlineData(ScriptRunOutcome.TimedOut, "\"Tidy\" took too long, so it was stopped.", "stays changed")]
    [InlineData(ScriptRunOutcome.Unavailable, "Scripts can't run right now.", "Settings > Readiness")]
    [InlineData(ScriptRunOutcome.Failed, "\"Tidy\" couldn't finish.", "stopped unexpectedly")]
    public void Reports_say_plainly_what_happened(ScriptRunOutcome outcome, string title, string body)
    {
        var report = new ScriptRunReport("Tidy", new(outcome, problems: outcome == ScriptRunOutcome.Invalid ? [new(2, "Missing brace")] : null));
        report.Title.Should().Be(title);
        report.Body.Should().Contain(body);
        report.Succeeded.Should().Be(outcome == ScriptRunOutcome.Completed);
    }

    [Fact]
    public void Report_output_follows_the_summary_and_mentions_truncation()
    {
        new ScriptRunReport("Tidy", new(ScriptRunOutcome.Completed, "line one")).Body.Should().Be("line one");
        new ScriptRunReport("Tidy", new(ScriptRunOutcome.Cancelled, "partial", truncated: true)).Body
            .Should().Be("Anything it changed before it stopped stays changed.\n\npartial\n\nThe output was too long, so only the start is shown.");
    }

    private sealed class Fixture : IDisposable
    {
        internal Fixture(RequestOrigin origin = RequestOrigin.LocalUi)
        {
            Interaction = new(origin);
            var root = new HostRequest(Interaction.Request.RequestId, Interaction.Request.SessionId, Interaction.Request.TaskId, origin);
            Interaction.Store.Change(snapshot => snapshot with { Intent = new(root, new(1), HostTaskState.IntentRecorded) });
            Host = new(this);
        }

        internal InteractionFixture Interaction { get; }
        internal HostRequest Request => Interaction.Request;
        internal FakeHost Host { get; }
        internal TestAudit Audit { get; } = new();
        internal Queue<string> Answers { get; } = new();
        internal List<ScriptPermissionReview> Reviews { get; } = [];
        internal int Presented { get; private set; }
        internal int HostRuns { get; set; }
        internal bool Admitted { get; set; } = true;
        internal string Fault { get; set; } = string.Empty;
        internal bool Faulting { get; set; }
        internal bool UseVoice { get; set; }
        internal bool ModelScript { get; set; }
        internal Func<IScriptRunHandler, CancellationToken, Task<ScriptRunResult>> Script { get; set; } =
            (_, _) => Task.FromResult(new ScriptRunResult(ScriptRunOutcome.Completed));

        internal async Task<ScriptRunReport> RunAsync(Func<IScriptRunHandler, CancellationToken, Task<ScriptRunResult>> script,
            HostRequest? request = null, bool cancelled = false, bool ambient = false)
        {
            Script = script;
            var token = cancelled ? new CancellationToken(true) : TestContext.Current.CancellationToken;
            var identity = ModelScript ? ScriptIdentity.ForModelText("Test model", "'x'", "Test purpose")
                : ScriptIdentity.ForReviewedText("Tidy", Fault is "changed-script" ? "'changed'" : "'x'");
            var run = new ScriptRunRequest(request ?? Request, identity,
                new("Tidy", "'x'", TimeSpan.FromMinutes(1)), PresentAsync, () => Admitted);
            var workflow = new ScriptRunWorkflow(Host, Interaction.Authorization, Audit);
            if (!ambient) { return await workflow.RunAsync(run, token); }
            using var cause = HostActivity.BeginRoot(Request, HostActivityLayer.Desktop, HostOperation.Request);
            return await workflow.RunAsync(run, token);
        }

        private async Task<ScriptPermissionPresentation> PresentAsync(ScriptPermissionReview review, Func<bool> admitted,
            CancellationToken token)
        {
            Reviews.Add(review);
            var fault = Faulting ? Fault : string.Empty;
            if (fault is "throw") { throw new IOException("presenter"); }
            if (fault is "throw-cancelled") { throw new OperationCanceledException(); }
            admitted().Should().BeTrue();
            HostActivity.RequireCurrent().Request.Should().Be(review.Proposal.Request);
            Interaction.Store.Change(snapshot => snapshot with { Proposal = review.Proposal });
            var decision = await Interaction.Authorization.RequestScriptPermissionAsync(review, token);
            if (decision.Outcome != HostInteractionOutcome.Presented) { return new(null, decision); }
            Presented++;
            var question = decision.Question!;
            var other = ScriptPermissionReview.ForAccess(review.Proposal.Request, "Other", Secret).Proposal;
            switch (fault)
            {
                case "consumed-without-admission": return new(null, new(HostInteractionOutcome.Consumed, "x"));
                case "consumed-other-proposal":
                    return new(null, new(HostInteractionOutcome.Consumed, "x", Admission: new(Guid.NewGuid(), other,
                        Interaction.Store.Snapshot.EffectivePermission, Kora.Core.Authorization.SessionPermission.SessionPermissionBasis.ApproveAll)));
                case "denied": return new(question, new(HostInteractionOutcome.Denied, "x"));
                case "expired": return new(question, new(HostInteractionOutcome.Expired, "x"));
            }
            var answer = Answers.Dequeue();
            if (answer is "cancel") { return new(question, new(HostInteractionOutcome.Cancelled, "cancelled")); }
            var channel = UseVoice || fault is "missing-readback" or "stale-readback"
                ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
            var readback = channel == RequestOrigin.ActivatedVoice ? SpokenApprovalReadback.ForScript(question, review) : null;
            var approved = channel == RequestOrigin.ActivatedVoice
                ? await Interaction.Authorization.ApproveAsync(question, new([answer]), channel, admitted, token)
                : await Interaction.Authorization.ApproveAsync(question.Key, new([answer]), channel, token);
            if (fault is "missing-readback") { readback = null; }
            if (fault is "stale-readback")
            { readback = SpokenApprovalReadback.ForScript(question with { Key = question.Key.Next() }, review); }
            if (fault is "retired-while-asking") { Admitted = false; }
            if (fault is "consume-refused") { Interaction.Store.RefusedDecision = new(HostInteractionOutcome.Denied, "x"); }
            if (fault is "consume-without-admission") { Interaction.Store.RefusedDecision = new(HostInteractionOutcome.Consumed, "x"); }
            if (fault is "consume-other-proposal")
            {
                Interaction.Store.RefusedDecision = new(HostInteractionOutcome.Consumed, "x", Admission: new(Guid.NewGuid(), other,
                    Interaction.Store.Snapshot.EffectivePermission, Kora.Core.Authorization.SessionPermission.SessionPermissionBasis.ExistingGrant));
            }
            return fault switch
            {
                "approved-without-grant" => new(question, approved with { Grant = null }),
                "without-question" => new(question, approved with { Question = null }),
                "pending-question" => new(question, approved with { Question = approved.Question! with { Status = QuestionStatus.Pending } }),
                "other-grant-proposal" => new(question, approved with { Grant = approved.Grant! with { ApprovedProposal = other } }),
                "other-presented-proposal" => new(question with { Proposal = other }, approved),
                "other-question" => new(question with { Key = new(question.Key.Request, new(Guid.NewGuid()), question.Key.Revision) }, approved),
                "spoken-answer" => new(question, approved with { Question = approved.Question! with { AnswerChannel = RequestOrigin.ActivatedVoice } }),
                "other-answer-proposal" => new(question, approved with { Question = approved.Question! with { Proposal = other } }),
                "other-answer-spec" => new(question, approved with { Question = approved.Question! with
                    { Spec = new("Changed", QuestionKind.SingleChoice, [new("once", "Once")]) } }),
                "other-answer-generation" => new(question, approved with { Question = approved.Question! with { SessionGeneration = new(2) } }),
                "system-answer" => new(question, approved with { Question = approved.Question! with { AnswerChannel = RequestOrigin.HostSystem } }),
                _ => new(question, approved, readback),
            };
        }

        public void Dispose() => Interaction.Dispose();
    }

    private sealed class FakeHost(Fixture fixture) : IScriptHost
    {
        public string ImplementationDigest => new('c', 64);
        public bool IsQuiescent => true;

        public Task<ScriptRunResult> RunAsync(ScriptRunDefinition script, IScriptRunHandler handler, CancellationToken cancellationToken)
        {
            fixture.HostRuns++;
            return fixture.Script(handler, cancellationToken);
        }
    }

    private sealed class TestAudit : ISecurityAuditLog
    {
        internal List<SecurityAuditEvent> Events { get; } = [];
        public void Write(SecurityAuditEvent auditEvent) => Events.Add(auditEvent);
    }
}
