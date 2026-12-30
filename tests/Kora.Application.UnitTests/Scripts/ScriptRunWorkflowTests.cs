using AwesomeAssertions;

using Kora.Application.Scripts;
using Kora.Application.Interaction;
using Kora.Application.UnitTests.Interaction;
using Kora.Application.Interaction.FileAccess;
using Kora.Application.UnitTests.Interaction.FileAccess;
using Kora.Core.Authorization.FileAccess;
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

    [Fact]
    public async Task MutatingTheRunnersResourceListCannotWidenOrReplaceTheApprovedSnapshot()
    {
        using var f = new Fixture();
        f.Interaction.Store.Change(snapshot => snapshot with { RequiresFreshRetryReview = true });
        f.Answers.Enqueue("once");
        f.Answers.Enqueue("never");
        var resources = new List<ScriptAccessRequest> { Notes };
        var found = new ScriptStaticReview(resources, []);
        await f.RunAsync(async (handler, token) =>
        {
            (await handler.ReviewAsync(found, token)).Should().BeTrue();
            resources.Clear();
            resources.Add(Secret);
            (await handler.RequestAccessAsync(Notes, token)).Should().Be(ScriptAccessDecision.Allowed);
            (await handler.RequestAccessAsync(Secret, token)).Should().Be(ScriptAccessDecision.Denied);
            return new(ScriptRunOutcome.Declined);
        });
        f.Presented.Should().Be(2, "the newly inserted resource needs its own native decision");
        found.Resources.Should().Equal(Notes);
    }

    [Theory]
    [InlineData("current")]
    [InlineData("ordinary")]
    [InlineData("never")]
    [InlineData("missing-review")]
    [InlineData("retired")]
    public async Task FreshScriptResourceCoverageNeverFallsBackAfterItsReviewedAuthorityIsLost(string boundary)
    {
        using var f = new Fixture();
        f.Interaction.Store.Change(snapshot => snapshot with { RequiresFreshRetryReview = boundary is not "ordinary" });
        f.Answers.Enqueue("once");
        if (boundary is "ordinary") { f.Answers.Enqueue("once"); }
        var report = await f.RunAsync(async (handler, token) =>
        {
            (await handler.ReviewAsync(new([Notes], []), token)).Should().BeTrue();
            if (boundary is "never")
            {
                var refusal = ScriptPermissionReview.ForAccess(f.Request, "Tidy", Notes).Proposal;
                f.Interaction.Store.Change(snapshot => snapshot with { Grants = snapshot.Grants.Add(
                    new(new(Guid.NewGuid()), new(1), refusal, OperationGrantScope.Never,
                        snapshot.Session.Generation, RequestOrigin.LocalUi, f.Interaction.Time.Now)) });
            }
            if (boundary is "missing-review") { f.Interaction.Store.Change(snapshot => snapshot with { Questions = [] }); }
            if (boundary is "retired") { f.Interaction.Store.BeforeTransition = () => f.Admitted = false; }
            var decision = await handler.RequestAccessAsync(Notes, token);
            decision.Should().Be(boundary is "current" or "ordinary" ? ScriptAccessDecision.Allowed : ScriptAccessDecision.Denied);
            return new(decision == ScriptAccessDecision.Allowed ? ScriptRunOutcome.Completed : ScriptRunOutcome.Declined);
        });
        report.Succeeded.Should().Be(boundary is "current" or "ordinary");
        f.Presented.Should().Be(boundary is "ordinary" ? 2 : 1);
    }

    [Fact]
    public async Task APreRunReviewRetiredBeforeItsFirstQuestionNeverPublishesApproval()
    {
        using var f = new Fixture();
        var result = await f.RunAsync(async (handler, token) =>
        {
            f.Admitted = false;
            (await handler.ReviewAsync(new([Notes], []), token)).Should().BeFalse();
            return new(ScriptRunOutcome.Declined);
        });
        result.Succeeded.Should().BeFalse();
        f.Presented.Should().Be(0);
        f.Interaction.Store.Snapshot.Grants.Should().BeEmpty();
    }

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
    public async Task Contained_file_operations_use_broker_handles_and_release_the_registered_run()
    {
        using var fixture = new Fixture();
        using var files = new FileAccessHarness();
        fixture.FileAccess = files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        files.Store.Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll;
        files.Broker.Content[@"C:\Data\a.txt"] = "before"u8.ToArray();
        files.Broker.Entries[@"C:\Data"] = [("a.txt", false)];
        fixture.Answers.Enqueue("once");

        await fixture.RunAsync(async (handler, token) =>
        {
            await handler.BeginFileAccessAsync(token);
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            (await handler.RequestFileAsync(new(ScriptFileOperation.Write, @"C:\Data\a.txt", Content: "hello"), token)).Completed.Should().BeTrue();
            (await handler.RequestFileAsync(new(ScriptFileOperation.Append, @"C:\Data\a.txt", Content: " world"), token)).Completed.Should().BeTrue();
            (await handler.RequestFileAsync(new(ScriptFileOperation.Read, @"C:\Data\a.txt"), token)).Content.Should().Be("hello world");
            var listing = await handler.RequestFileAsync(new(ScriptFileOperation.List, @"C:\Data", FileAccessTargetKind.Folder), token);
            listing.Entries.Should().Equal(new ScriptFileResult.Entry(@"C:\Data\a.txt", false));
            (await handler.RequestFileAsync(new(ScriptFileOperation.Copy, @"C:\Data\a.txt", Destination: @"C:\Data\b.txt"), token)).Completed.Should().BeTrue();
            (await handler.RequestFileAsync(new(ScriptFileOperation.Move, @"C:\Data\b.txt", Destination: @"C:\Data\c.txt"), token)).Completed.Should().BeTrue();
            (await handler.RequestFileAsync(new(ScriptFileOperation.Delete, @"C:\Data\c.txt"), token)).Completed.Should().BeTrue();
            (await handler.RequestFileAsync(new(ScriptFileOperation.Exists, @"C:\Data\a.txt"), token)).Exists.Should().BeTrue();
            (await handler.RequestFileAsync(new(ScriptFileOperation.Create, @"C:\Data\d.txt", Content: "new", Force: true), token)).Completed.Should().BeTrue();
            return new ScriptRunResult(ScriptRunOutcome.Completed);
        });

        files.Broker.Content[@"C:\Data\a.txt"].Should().Equal("hello world"u8.ToArray());
        files.Broker.Content.Should().NotContainKey(@"C:\Data\b.txt").And.NotContainKey(@"C:\Data\c.txt");
        files.Broker.Content[@"C:\Data\d.txt"].Should().Equal("new"u8.ToArray());
        files.Broker.Effects.Should().Be(6);
        files.Broker.Opened.Should().OnlyContain(handle => handle.Disposed);
        files.Store.Audits.Count(item => string.Equals(item.Commit.ReasonCode, "file-operation-completed", StringComparison.Ordinal)).Should().Be(9);
    }

    [Fact]
    public async Task Ambient_and_protected_file_requests_never_reach_an_effect_even_with_approve_all()
    {
        using var fixture = new Fixture();
        using var files = new FileAccessHarness();
        fixture.FileAccess = files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        files.Store.Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll;
        fixture.Answers.Enqueue("once");
        await fixture.RunAsync(async (handler, token) =>
        {
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            (await handler.RequestFileAsync(new(ScriptFileOperation.Write, @"C:\Data\a.txt", Content: "x"), token))
                .Should().Be(ScriptFileResult.Unavailable);
            await handler.BeginFileAccessAsync(token);
            (await handler.RequestFileAsync(new(ScriptFileOperation.Write,
                @"C:\Users\me\AppData\Local\Kora\interaction.db", Content: "x"), token)).Should().Be(ScriptFileResult.Denied);
            return new ScriptRunResult(ScriptRunOutcome.Completed);
        });
        files.Broker.Effects.Should().Be(0);
        files.Broker.Opened.Should().BeEmpty();
        files.Prompt.Cards.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Existing_create_and_folder_copy_targets_have_no_effect_and_a_denied_terminal_audit(bool copyFolder)
    {
        using var fixture = new Fixture();
        using var files = new FileAccessHarness();
        fixture.FileAccess = files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        files.Store.Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll;
        files.Broker.Content[@"C:\Data\existing.txt"] = "keep"u8.ToArray();
        fixture.Answers.Enqueue("once");
        await fixture.RunAsync(async (handler, token) =>
        {
            await handler.BeginFileAccessAsync(token);
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            var request = copyFolder
                ? new ScriptFileRequest(ScriptFileOperation.Copy, @"C:\Data\source", FileAccessTargetKind.Folder, Destination: @"C:\Data\existing")
                : new ScriptFileRequest(ScriptFileOperation.Create, @"C:\Data\existing.txt", Content: "replace");
            var result = await handler.RequestFileAsync(request, token);
            result.Completed.Should().BeFalse();
            result.Message.Should().Contain("already exists");
            return new ScriptRunResult(ScriptRunOutcome.CompletedWithErrors);
        });
        files.Broker.Effects.Should().Be(0);
        files.Broker.Content[@"C:\Data\existing.txt"].Should().Equal("keep"u8.ToArray());
        files.Broker.Opened.Should().OnlyContain(handle => handle.Disposed);
        files.Store.Audits.Should().Contain(item => item.Commit.ReasonCode == "file-operation-not-applied"
            && item.Commit.Outcome == SecurityAuditOutcome.Denied)
            .And.NotContain(item => item.Commit.ReasonCode == "file-operation-completed");
    }

    [Fact]
    public async Task Cancelled_file_io_rethrows_closes_handles_and_records_a_cancelled_terminal_operation()
    {
        using var fixture = new Fixture();
        using var files = new FileAccessHarness();
        fixture.FileAccess = files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        files.Store.Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll;
        files.Broker.BeforeRead = () => throw new OperationCanceledException();
        fixture.Answers.Enqueue("once");
        var cancelled = () => fixture.RunAsync(async (handler, token) =>
        {
            await handler.BeginFileAccessAsync(token);
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            await handler.RequestFileAsync(new(ScriptFileOperation.Read, @"C:\Data\a.txt"), token);
            return new ScriptRunResult(ScriptRunOutcome.Completed);
        });
        await cancelled.Should().ThrowAsync<OperationCanceledException>();
        files.Broker.Opened.Should().OnlyContain(handle => handle.Disposed);
        files.Broker.Effects.Should().Be(0);
        files.Store.Audits.Should().Contain(item => item.Commit.ReasonCode == "file-operation-cancelled"
            && item.Commit.Outcome == SecurityAuditOutcome.Cancelled);
    }

    [Fact]
    public async Task Session_retirement_during_a_read_suppresses_content_and_records_a_failed_terminal_operation()
    {
        using var fixture = new Fixture();
        using var files = new FileAccessHarness();
        fixture.FileAccess = files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        files.Store.Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll;
        files.Broker.Content[@"C:\Data\a.txt"] = "private content"u8.ToArray();
        files.Broker.BeforeRead = () =>
        {
            files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(2), true);
            return Task.CompletedTask;
        };
        fixture.Answers.Enqueue("once");
        await fixture.RunAsync(async (handler, token) =>
        {
            await handler.BeginFileAccessAsync(token);
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            var result = await handler.RequestFileAsync(new(ScriptFileOperation.Read, @"C:\Data\a.txt"), token);
            result.Completed.Should().BeFalse();
            result.Content.Should().BeEmpty();
            return new ScriptRunResult(ScriptRunOutcome.CompletedWithErrors);
        });
        files.Broker.Opened.Should().OnlyContain(handle => handle.Disposed);
        files.Store.Audits.Should().Contain(item => item.Commit.ReasonCode == "file-operation-failed"
            && item.Commit.Outcome == SecurityAuditOutcome.Failed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Once_file_rules_are_released_only_after_the_host_reports_physical_quiescence(bool quiescent)
    {
        using var fixture = new Fixture { Quiescent = quiescent };
        using var files = new FileAccessHarness();
        fixture.FileAccess = files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        files.Prompt.Behavior = files.Prompt.Answers(FileAccessDecision.AllowOnce);
        fixture.Answers.Enqueue("once");
        await fixture.RunAsync(async (handler, token) =>
        {
            await handler.BeginFileAccessAsync(token);
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            (await handler.RequestFileAsync(new(ScriptFileOperation.Read, @"C:\Data\a.txt"), token)).Completed.Should().BeTrue();
            files.Store.Rules.Should().ContainSingle();
            files.Store.Rules.Values.Single().IsActive.Should().BeTrue();
            return new ScriptRunResult(quiescent ? ScriptRunOutcome.Completed : ScriptRunOutcome.Failed);
        });
        files.Store.Rules.Values.Count(rule => rule.IsActive).Should().Be(quiescent ? 0 : 1);
        files.Store.Rules.Values.Single().EndReason.Should().Be(quiescent ? "run-ended" : null);
        files.Broker.Effects.Should().Be(0);
        files.Broker.Opened.Should().OnlyContain(handle => handle.Disposed);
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
    [InlineData("missing-service")]
    [InlineData("retired")]
    [InlineData("duplicate")]
    [InlineData("not-reviewed")]
    [InlineData("ended")]
    [InlineData("invalid-operation")]
    public async Task File_authority_cannot_be_registered_twice_or_used_before_review_or_after_retirement(string fault)
    {
        using var fixture = new Fixture();
        using var files = new FileAccessHarness();
        fixture.FileAccess = fault is "missing-service" ? null : files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        fixture.Answers.Enqueue("once");
        IScriptRunHandler? captured = null;
        await fixture.RunAsync(async (handler, token) =>
        {
            captured = handler;
            await FluentActions.Awaiting(() => handler.RequestFileAsync(null!, token)).Should().ThrowAsync<ArgumentNullException>();
            if (fault is "retired") { fixture.Admitted = false; }
            if (fault is "missing-service" or "retired")
            { await FluentActions.Awaiting(() => handler.BeginFileAccessAsync(token)).Should().ThrowAsync<InvalidOperationException>(); }
            else
            {
                await handler.BeginFileAccessAsync(token);
                if (fault is "duplicate")
                { await FluentActions.Awaiting(() => handler.BeginFileAccessAsync(token)).Should().ThrowAsync<InvalidOperationException>(); }
                if (fault is "not-reviewed")
                { (await handler.RequestFileAsync(new(ScriptFileOperation.Read, @"C:\Data\a.txt"), token)).Should().Be(ScriptFileResult.Denied); }
                if (fault is "ended" or "invalid-operation") { (await handler.ReviewAsync(new([], []), token)).Should().BeTrue(); }
                if (fault is "invalid-operation")
                {
                    await FluentActions.Awaiting(() => handler.RequestFileAsync(new((ScriptFileOperation)99, @"C:\Data\a.txt"), token))
                        .Should().ThrowAsync<InvalidDataException>();
                }
            }
            return new ScriptRunResult(ScriptRunOutcome.CompletedWithErrors);
        });
        if (fault is "ended")
        { (await captured!.RequestFileAsync(new(ScriptFileOperation.Read, @"C:\Data\a.txt"), TestContext.Current.CancellationToken)).Should().Be(ScriptFileResult.Denied); }
        files.Broker.Effects.Should().Be(0);
        files.Broker.Opened.Should().BeEmpty();
    }

    [Fact]
    public async Task Losing_script_admission_during_open_prevents_effects_and_closes_the_issued_handle()
    {
        using var fixture = new Fixture();
        using var files = new FileAccessHarness();
        fixture.FileAccess = files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        files.Store.Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll;
        files.Broker.ResolveOverride = (path, _, _) =>
        {
            fixture.Admitted = false;
            return new(FileAccessResolutionStatus.Resolved, FileAccessHarness.At(path), true);
        };
        fixture.Answers.Enqueue("once");
        await fixture.RunAsync(async (handler, token) =>
        {
            await handler.BeginFileAccessAsync(token);
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            await FluentActions.Awaiting(() => handler.RequestFileAsync(new(ScriptFileOperation.Write, @"C:\Data\a.txt", Content: "forbidden"), token))
                .Should().ThrowAsync<UnauthorizedAccessException>();
            return new ScriptRunResult(ScriptRunOutcome.CompletedWithErrors);
        });
        files.Broker.Effects.Should().Be(0);
        files.Broker.Opened.Should().ContainSingle().Which.Disposed.Should().BeTrue();
        files.Store.Audits.Should().NotContain(item => item.Commit.ReasonCode == "file-operation-completed");
    }

    [Fact]
    public async Task A_late_broker_read_rejects_the_expired_host_scope_without_disclosure_or_audit()
    {
        using var fixture = new Fixture();
        using var files = new FileAccessHarness();
        fixture.FileAccess = files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        files.Store.Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll;
        files.Broker.Content[@"C:\Data\a.txt"] = "late private content"u8.ToArray();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        files.Broker.BeforeRead = async () =>
        {
            entered.TrySetResult();
            await released.Task.WaitAsync(TestContext.Current.CancellationToken);
        };
        fixture.Answers.Enqueue("once");
        Task<ScriptFileResult>? pending = null;
        var auditsAtJoin = 0;
        try
        {
            await fixture.RunAsync(async (handler, token) =>
            {
                await handler.BeginFileAccessAsync(token);
                (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
                pending = handler.RequestFileAsync(new(ScriptFileOperation.Read, @"C:\Data\a.txt"), token);
                await entered.Task.WaitAsync(token);
                return new ScriptRunResult(ScriptRunOutcome.Cancelled);
            });
            files.Broker.Opened.Should().ContainSingle().Which.Disposed.Should().BeTrue();
            auditsAtJoin = files.Store.Audits.Count;
        }
        finally
        {
            released.TrySetResult();
            if (pending is { } reading)
            {
                await FluentActions.Awaiting(() => reading).Should().ThrowAsync<InvalidOperationException>()
                    .WithMessage("File-access work must run inside its own live host request.");
            }
        }
        pending.Should().NotBeNull();
        pending!.IsFaulted.Should().BeTrue("an expired host cannot receive a content result");
        files.Broker.Effects.Should().Be(0);
        files.Store.Rules.Should().BeEmpty();
        files.Store.Audits.Should().HaveCount(auditsAtJoin, "an expired host cannot append a terminal audit");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Kind_detection_retries_only_a_file_kind_mismatch_and_returns_an_authorized_folder(bool folderFirst)
    {
        using var fixture = new Fixture();
        using var files = new FileAccessHarness();
        fixture.FileAccess = files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        files.Store.Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll;
        files.Broker.ResolveOverride = (path, kind, _) => kind == FileAccessTargetKind.File
            ? FileAccessResolution.Failed(FileAccessResolutionStatus.KindMismatch)
            : new(FileAccessResolutionStatus.Resolved, FileAccessHarness.At(path), true);
        fixture.Answers.Enqueue("once");
        await fixture.RunAsync(async (handler, token) =>
        {
            await handler.BeginFileAccessAsync(token);
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            var result = await handler.RequestFileAsync(new(ScriptFileOperation.Exists, @"C:\Data",
                folderFirst ? FileAccessTargetKind.Folder : FileAccessTargetKind.File, DetectKind: true), token);
            result.Completed.Should().BeTrue();
            result.Exists.Should().BeTrue();
            return new ScriptRunResult(ScriptRunOutcome.Completed);
        });
        files.Broker.Resolves.Should().Be(folderFirst ? 1 : 2);
        files.Broker.Effects.Should().Be(0);
        files.Broker.Opened.Should().ContainSingle().Which.Disposed.Should().BeTrue();
    }

    [Theory]
    [InlineData("source")]
    [InlineData("destination")]
    public async Task Denied_copy_targets_never_write_or_disclose_the_source(string denied)
    {
        using var fixture = new Fixture();
        using var files = new FileAccessHarness();
        fixture.FileAccess = files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        files.Store.Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll;
        files.Broker.Content[@"C:\Data\source.txt"] = "private source"u8.ToArray();
        files.Broker.ResolveOverride = (path, _, _) => string.Equals(path, denied is "source" ? @"C:\Data\source.txt" : @"C:\Data\destination.txt", StringComparison.Ordinal)
            ? FileAccessResolution.Failed(FileAccessResolutionStatus.Unsupported)
            : new(FileAccessResolutionStatus.Resolved, FileAccessHarness.At(path), true);
        fixture.Answers.Enqueue("once");
        await fixture.RunAsync(async (handler, token) =>
        {
            await handler.BeginFileAccessAsync(token);
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            var result = await handler.RequestFileAsync(new(ScriptFileOperation.Copy, @"C:\Data\source.txt", Destination: @"C:\Data\destination.txt"), token);
            result.Should().Be(ScriptFileResult.Denied);
            result.Content.Should().BeEmpty();
            return new ScriptRunResult(ScriptRunOutcome.CompletedWithErrors);
        });
        files.Broker.Content.Should().ContainSingle();
        files.Broker.Effects.Should().Be(0);
        files.Broker.Opened.Should().OnlyContain(handle => handle.Disposed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Creating_or_copying_a_folder_completes_through_the_new_authorized_destination(bool copy)
    {
        using var fixture = new Fixture();
        using var files = new FileAccessHarness();
        fixture.FileAccess = files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        files.Store.Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll;
        files.Broker.CreateTarget = (target, kind) => target.Path.Value is @"C:\Data\new" && kind == FileAccessTargetKind.Folder;
        fixture.Answers.Enqueue("once");
        await fixture.RunAsync(async (handler, token) =>
        {
            await handler.BeginFileAccessAsync(token);
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            var request = copy ? new ScriptFileRequest(ScriptFileOperation.Copy, @"C:\Data\source", FileAccessTargetKind.Folder, Destination: @"C:\Data\new")
                : new ScriptFileRequest(ScriptFileOperation.Create, @"C:\Data\new", FileAccessTargetKind.Folder);
            (await handler.RequestFileAsync(request, token)).Completed.Should().BeTrue();
            return new ScriptRunResult(ScriptRunOutcome.Completed);
        });
        files.Broker.CreatedTargets.Should().Equal(@"C:\Data\new");
        files.Broker.Effects.Should().Be(1);
        files.Broker.Opened.Should().OnlyContain(handle => handle.Disposed);
        files.Store.Audits.Should().Contain(item => item.Commit.ReasonCode == "file-operation-completed");
    }

    [Theory]
    [InlineData("all")]
    [InlineData("files")]
    [InlineData("folders")]
    [InlineData("filtered")]
    public async Task Recursive_listing_filters_entries_but_still_admits_every_traversed_descendant(string mode)
    {
        using var fixture = new Fixture();
        using var files = new FileAccessHarness();
        fixture.FileAccess = files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        files.Store.Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll;
        files.Broker.Entries[@"C:\Data"] = [("folder", true), ("a.txt", false), ("skip.bin", false)];
        files.Broker.Entries[@"C:\Data\folder"] = [("b.txt", false)];
        fixture.Answers.Enqueue("once");
        await fixture.RunAsync(async (handler, token) =>
        {
            await handler.BeginFileAccessAsync(token);
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            var result = await handler.RequestFileAsync(new(ScriptFileOperation.List, @"C:\Data", FileAccessTargetKind.Folder,
                Recurse: true, Filter: mode is "filtered" ? "*.txt" : null, OnlyFiles: mode is "files", OnlyFolders: mode is "folders"), token);
            result.Completed.Should().BeTrue();
            string[] expected = mode switch
            {
                "files" => [@"C:\Data\folder\b.txt", @"C:\Data\a.txt", @"C:\Data\skip.bin"],
                "folders" => [@"C:\Data\folder"],
                "filtered" => [@"C:\Data\folder\b.txt", @"C:\Data\a.txt"],
                _ => [@"C:\Data\folder", @"C:\Data\folder\b.txt", @"C:\Data\a.txt", @"C:\Data\skip.bin"],
            };
            result.Entries!.Select(entry => entry.Path).Should().Equal(expected);
            return new ScriptRunResult(ScriptRunOutcome.Completed);
        });
        files.Broker.Opened.Should().HaveCount(5).And.OnlyContain(handle => handle.Disposed);
        files.Broker.Effects.Should().Be(0);
    }

    [Theory]
    [InlineData("cycle")]
    [InlineData("folders")]
    [InlineData("entries")]
    [InlineData("denied")]
    public async Task Listing_limits_cycles_and_denied_children_suppress_all_partial_results(string fault)
    {
        using var fixture = new Fixture();
        using var files = new FileAccessHarness();
        fixture.FileAccess = files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        files.Store.Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll;
        if (fault is "folders")
        {
            var path = @"C:\Data";
            for (var index = 0; index < 128; index++)
            {
                files.Broker.Entries[path] = [("next", true)];
                path += @"\next";
            }
        }
        else if (fault is "entries")
        { files.Broker.Entries[@"C:\Data"] = Enumerable.Range(0, 1025).Select(index => ($"f{index}.txt", false)).ToArray(); }
        else
        {
            files.Broker.Entries[@"C:\Data"] = [("child", true)];
            if (fault is "cycle") { files.Broker.Final = _ => FileAccessHarness.At(@"C:\Data"); }
            else { files.Broker.Resolutions[@"C:\Data\child"] = FileAccessResolution.Failed(FileAccessResolutionStatus.Unsupported); }
        }
        fixture.Answers.Enqueue("once");
        await fixture.RunAsync(async (handler, token) =>
        {
            await handler.BeginFileAccessAsync(token);
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            var result = await handler.RequestFileAsync(new(ScriptFileOperation.List, @"C:\Data", FileAccessTargetKind.Folder, Recurse: true), token);
            result.Completed.Should().BeFalse();
            result.Entries.Should().BeNull();
            result.Content.Should().BeEmpty();
            return new ScriptRunResult(ScriptRunOutcome.CompletedWithErrors);
        });
        files.Broker.Effects.Should().Be(0);
        files.Broker.Opened.Should().OnlyContain(handle => handle.Disposed);
        if (fault is "entries") { files.Broker.Opened.Should().HaveCount(1025); }
        files.Store.Audits.Should().Contain(item => item.Commit.ReasonCode == "file-operation-failed");
    }

    [Theory]
    [InlineData("recursive")]
    [InlineData("folder")]
    [InlineData("file")]
    [InlineData("read-denied")]
    [InlineData("child-denied")]
    [InlineData("cycle")]
    [InlineData("limit")]
    public async Task Deletion_admits_each_effect_and_stops_without_deleting_the_parent_on_failure(string mode)
    {
        using var fixture = new Fixture();
        using var files = new FileAccessHarness();
        fixture.FileAccess = files.Service;
        files.Store.Sessions[fixture.Request.SessionId] = new(fixture.Request.SessionId, new(1), true);
        files.Store.Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll;
        files.Broker.Content[@"C:\Data"] = "parent"u8.ToArray();
        if (mode is "limit")
        {
            files.Broker.Entries[@"C:\Data"] = Enumerable.Range(0, 128).Select(index => ($"f{index}.txt", false)).ToArray();
            foreach (var (name, _) in files.Broker.Entries[@"C:\Data"]) { files.Broker.Content[@"C:\Data\" + name] = [1]; }
        }
        else if (mode is not ("folder" or "file"))
        {
            files.Broker.Entries[@"C:\Data"] = [("child", true)];
            files.Broker.Content[@"C:\Data\child"] = "child"u8.ToArray();
            files.Broker.Entries[@"C:\Data\child"] = [("leaf.txt", false)];
            files.Broker.Content[@"C:\Data\child\leaf.txt"] = [1];
        }
        if (mode is "cycle") { files.Broker.Final = _ => FileAccessHarness.At(@"C:\Data"); }
        if (mode is "read-denied" or "child-denied")
        {
            files.Broker.ResolveOverride = (path, _, access) =>
                (mode is "read-denied" && access == FileAccessKind.Read) || (mode is "child-denied" && path is @"C:\Data\child")
                    ? FileAccessResolution.Failed(FileAccessResolutionStatus.Unsupported)
                    : new(FileAccessResolutionStatus.Resolved, FileAccessHarness.At(path), true);
        }
        var succeeds = mode is "recursive" or "folder" or "file";
        fixture.Answers.Enqueue("once");
        await fixture.RunAsync(async (handler, token) =>
        {
            await handler.BeginFileAccessAsync(token);
            (await handler.ReviewAsync(new([], []), token)).Should().BeTrue();
            var result = await handler.RequestFileAsync(new(ScriptFileOperation.Delete, @"C:\Data",
                mode is "file" ? FileAccessTargetKind.File : FileAccessTargetKind.Folder, Recurse: mode is not "folder"), token);
            result.Completed.Should().Be(succeeds);
            if (!succeeds) { result.Message.Should().Contain("Changes may already have occurred"); }
            return new ScriptRunResult(succeeds ? ScriptRunOutcome.Completed : ScriptRunOutcome.CompletedWithErrors);
        });
        files.Broker.Content.ContainsKey(@"C:\Data").Should().Be(!succeeds);
        files.Broker.Effects.Should().Be(mode is "recursive" ? 3 : succeeds ? 1 : mode is "limit" ? 127 : 0);
        if (mode is "limit") { files.Broker.Content.Should().ContainKey(@"C:\Data\f127.txt"); }
        files.Broker.Opened.Should().OnlyContain(handle => handle.Disposed);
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
    [InlineData("parent")]
    [InlineData("no-parent")]
    [InlineData("other-parent")]
    public async Task A_scheduled_run_needs_its_own_scheduled_parent_and_is_audited_as_system(string parent)
    {
        using var fixture = new Fixture(RequestOrigin.Scheduled);
        var run = () => fixture.RunAsync((_, _) => Task.FromResult(new ScriptRunResult(ScriptRunOutcome.Completed)),
            ambient: parent is not "no-parent",
            cause: parent is "other-parent" ? HostRequest.Create(RequestOrigin.Scheduled) : null);
        if (parent is "parent")
        {
            (await run()).Succeeded.Should().BeTrue();
            fixture.Audit.Events.Should().NotBeEmpty().And.OnlyContain(item => item.Initiator == SecurityAuditInitiator.System);
            return;
        }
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
    [InlineData(ScriptRunOutcome.Unavailable, "Scripts can't run right now.", "Settings, Readiness")]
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
        internal bool Quiescent { get; set; } = true;
        internal ScriptFileAccessService? FileAccess { get; set; }
        internal string Fault { get; set; } = string.Empty;
        internal bool Faulting { get; set; }
        internal bool UseVoice { get; set; }
        internal bool ModelScript { get; set; }
        internal Func<IScriptRunHandler, CancellationToken, Task<ScriptRunResult>> Script { get; set; } =
            (_, _) => Task.FromResult(new ScriptRunResult(ScriptRunOutcome.Completed));

        internal async Task<ScriptRunReport> RunAsync(Func<IScriptRunHandler, CancellationToken, Task<ScriptRunResult>> script,
            HostRequest? request = null, bool cancelled = false, bool ambient = false, HostRequest? cause = null)
        {
            Script = script;
            var token = cancelled ? new CancellationToken(true) : TestContext.Current.CancellationToken;
            var identity = ModelScript ? ScriptIdentity.ForModelText("Test model", "'x'", "Test purpose")
                : ScriptIdentity.ForReviewedText("Tidy", Fault is "changed-script" ? "'changed'" : "'x'");
            var run = new ScriptRunRequest(request ?? Request, identity,
                new("Tidy", "'x'", TimeSpan.FromMinutes(1)), PresentAsync, () => Admitted);
            var workflow = new ScriptRunWorkflow(Host, Interaction.Authorization, Audit, FileAccess);
            if (!ambient) { return await workflow.RunAsync(run, token); }
            using var parent = HostActivity.BeginRoot(cause ?? Request, HostActivityLayer.Desktop, HostOperation.Request);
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
        public bool IsQuiescent => fixture.Quiescent;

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
