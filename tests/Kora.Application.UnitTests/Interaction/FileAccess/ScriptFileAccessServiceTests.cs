using AwesomeAssertions;

using Kora.Application.Interaction.FileAccess;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Hosting;

using Microsoft.Extensions.Logging;

using static Kora.Application.UnitTests.Interaction.FileAccess.FileAccessHarness;

namespace Kora.Application.UnitTests.Interaction.FileAccess;

[Collection("Host tracing")]
public sealed class ScriptFileAccessServiceTests
{
    [Theory]
    [InlineData("success")]
    [InlineData("changed")]
    [InlineData("ended")]
    [InlineData("admission")]
    public async Task RemovalBatchIsOneTruthfullyAttributedAtomicDecision(string boundary)
    {
        using var f = new FileAccessHarness();
        var first = f.Seed(Folder(@"C:\Data"));
        var second = f.Seed(Folder(@"C:\Private"), FileAccessRuleEffect.Never);
        var control = HostRequest.Create(RequestOrigin.ActivatedVoice);
        if (boundary is "changed") { f.Store.Rules[second.Id] = second.Narrow(Folder(@"C:\Private\child")); }
        if (boundary is "ended") { f.Store.Rules[second.Id] = second.End(FileAccessRule.RemovedReason); }
        var remove = () => In(control, () => f.Service.RevokeRulesAsync(control, [first, second],
            () => boundary is not "admission", TestContext.Current.CancellationToken));
        if (boundary is "admission") { await remove.Should().ThrowAsync<InvalidOperationException>(); }
        else
        {
            var result = await remove();
            result.Outcome.Should().Be(boundary is "success" ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Denied);
            result.Rules.Should().HaveCount(boundary is "success" ? 2 : 0);
            result.ReviewedRules.Should().Equal(first, second);
            f.Store.Audits.Should().ContainSingle().Which.Commit.Initiator.Should().Be(SecurityAuditInitiator.VoiceCommand);
        }
        f.Store.Transactions.Should().Be(1);
        f.Store.Rules[first.Id].Should().Be(boundary is "success" ? first.End(FileAccessRule.RemovedReason) : first);
        f.Broker.Opened.Should().BeEmpty();
        f.Prompt.Cards.Should().BeEmpty();
    }

    [Fact]
    public async Task RemovalBatchRefusesNonUserAndInvocationInputsBeforeTheStore()
    {
        using var f = new FileAccessHarness();
        var rule = f.Seed(Folder(@"C:\Data"));
        foreach (var request in new[] { HostRequest.Create(RequestOrigin.HostSystem), f.Run })
        {
            var remove = () => In(request, () => f.Service.RevokeRulesAsync(request, [rule], () => true,
                TestContext.Current.CancellationToken));
            await remove.Should().ThrowAsync<InvalidOperationException>();
        }
        f.Store.Transactions.Should().Be(0);
    }

    [Fact]
    public void RegistrationRequiresAnExactInvocationAndQualifiedContainment()
    {
        using var f = new FileAccessHarness(qualified: false);
        var contained = () => f.Register();
        contained.Should().Throw<InvalidOperationException>();
        f.Register(containment: ScriptExecutionContainment.Ambient).Containment.Should().Be(ScriptExecutionContainment.Ambient);
        var root = new HostRequest(f.Run.RequestId, f.Run.SessionId, f.Run.TaskId, f.Run.Origin);
        ((Action)(() => f.Register(root))).Should().Throw<ArgumentException>();
        ((Action)(() => f.Register(containment: (ScriptExecutionContainment)9))).Should().Throw<ArgumentException>();
        ((Action)(() => f.Service.RegisterRun(null!, f.Script, ScriptExecutionContainment.Ambient))).Should().Throw<ArgumentNullException>();
        ((Action)(() => f.Service.RegisterRun(f.Run, null!, ScriptExecutionContainment.Ambient))).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task AmbientRunsAreRefusedAsNotEnforceableWithoutResolvingOrPrompting()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register(containment: ScriptExecutionContainment.Ambient);
        var outcome = await f.RequestAsync(run);
        outcome.Should().Be(FileAccessOutcome.Denied("not-enforceable"));
        f.Broker.Resolves.Should().Be(0);
        f.Prompt.Cards.Should().BeEmpty();
        f.Store.Audits.Should().ContainSingle().Which.Commit.Action.Should().Be(FileAccessAuditAction.Deny);
    }

    [Fact]
    public async Task RequestsMustRunInsideTheirOwnHostRequest()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        var outside = () => f.Service.RequestAsync(run, @"C:\a", FileAccessTargetKind.File, FileAccessKind.Read, TestContext.Current.CancellationToken);
        await outside.Should().ThrowAsync<InvalidOperationException>();
        var foreign = () => In(NewRun(run.Request.SessionId), () => f.Service.RequestAsync(run, @"C:\a",
            FileAccessTargetKind.File, FileAccessKind.Read, TestContext.Current.CancellationToken));
        await foreign.Should().ThrowAsync<InvalidOperationException>();
        await ((Func<Task>)(() => f.Service.RequestAsync(null!, @"C:\a", FileAccessTargetKind.File, FileAccessKind.Read, TestContext.Current.CancellationToken)))
            .Should().ThrowAsync<ArgumentNullException>();
        f.Store.Audits.Should().BeEmpty();
    }

    [Theory]
    [InlineData(FileAccessResolutionStatus.InvalidPath, "invalid-path")]
    [InlineData(FileAccessResolutionStatus.Unsupported, "unsupported-location")]
    [InlineData(FileAccessResolutionStatus.NotFound, "target-not-found")]
    [InlineData(FileAccessResolutionStatus.KindMismatch, "target-kind-mismatch")]
    public async Task UnresolvableTargetsAreDeniedWithTypedReasons(FileAccessResolutionStatus status, string reason)
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Broker.Resolutions[@"\\server\share\a"] = FileAccessResolution.Failed(status);
        (await f.RequestAsync(run, @"\\server\share\a")).Should().Be(FileAccessOutcome.Denied(reason));
        f.Prompt.Cards.Should().BeEmpty();
        f.Store.Audits.Should().ContainSingle().Which.Commit.ReasonCode.Should().Be(reason);
    }

    [Fact]
    public async Task UnknownRequestKindsAreDenied()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        (await f.RequestAsync(run, kind: (FileAccessTargetKind)9)).ReasonCode.Should().Be("invalid-request");
        (await f.RequestAsync(run, access: (FileAccessKind)9)).ReasonCode.Should().Be("invalid-request");
        f.Broker.Resolves.Should().Be(0);
    }

    [Fact]
    public async Task ProtectedLocationsAreDeniedEvenWithAnAllowRuleAndApproveAll()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Seed(Folder(@"C:\Users\me\AppData"));
        f.Store.Level = SessionPermissionLevel.ApproveAll;
        var outcome = await f.RequestAsync(run, @"C:\Users\me\AppData\Local\Kora\interaction.db");
        outcome.Should().Be(FileAccessOutcome.Denied("protected-resource"));
        f.Broker.Opened.Should().BeEmpty();
        f.Prompt.Cards.Should().BeEmpty();
    }

    [Fact]
    public async Task InactiveSessionsAreDenied()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Store.Sessions[run.Request.SessionId] = new(run.Request.SessionId, new(1), false);
        (await f.RequestAsync(run)).ReasonCode.Should().Be("session-not-active");
    }

    [Fact]
    public async Task AnApplicableAllowRuleIsUsedWithoutACardAndRecordsTheUse()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        var rule = f.Seed(Folder(@"C:\Data"));
        var outcome = await f.RequestAsync(run);
        outcome.Kind.Should().Be(FileAccessOutcomeKind.Granted);
        outcome.ReasonCode.Should().Be("rule-allowed");
        outcome.Handle!.FinalLocation.IsSame(At(@"C:\Data\photos\a.jpg")).Should().BeTrue();
        f.Store.Rules[rule.Id].UseCount.Should().Be(1);
        f.Store.Audits.Should().ContainSingle().Which.Commit.Action.Should().Be(FileAccessAuditAction.Use);
        f.Prompt.Cards.Should().BeEmpty();
    }

    [Fact]
    public async Task ApproveAllAdmitsTheExactPathAutomaticallyWithoutCreatingARule()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Store.Level = SessionPermissionLevel.ApproveAll;
        var outcome = await f.RequestAsync(run);
        outcome.Should().Be(new FileAccessOutcome(FileAccessOutcomeKind.Granted, "approve-all", f.Broker.Opened.Single()));
        f.Store.Rules.Should().BeEmpty();
        f.Store.Audits.Single().Commit.Action.Should().Be(FileAccessAuditAction.Automatic);
    }

    [Fact]
    public async Task ApproveAllStillShowsAOnceOnlyCardForBroadRoots()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Store.Level = SessionPermissionLevel.ApproveAll;
        f.Prompt.Behavior = f.Prompt.Answers(FileAccessDecision.AllowOnce);
        var outcome = await f.RequestAsync(run, @"C:\Windows\win.ini");
        outcome.Kind.Should().Be(FileAccessOutcomeKind.Granted);
        var card = f.Prompt.Cards.Single();
        card.OffersAllowAlways.Should().BeFalse();
        card.OffersAllowSession.Should().BeFalse();
        f.Store.Rules.Values.Single().Lifetime.Should().Be(OperationGrantScope.Once);
    }

    [Fact]
    public async Task AlwaysForTheParentFolderCoversSiblingsWithoutAnotherCard()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Prompt.Behavior = f.Prompt.Answers(FileAccessDecision.AllowAlways, FileAccessScopeChoice.ParentFolder);
        var first = await f.RequestAsync(run);
        first.ReasonCode.Should().Be("rule-allowed");
        var rule = f.Store.Rules.Values.Single();
        rule.Should().Match<FileAccessRule>(r => r.Effect == FileAccessRuleEffect.Allow && r.Lifetime == OperationGrantScope.Perpetual
            && r.Scope == Folder(@"C:\Data\photos") && r.UseCount == 1 && r.CreatorChannel == RequestOrigin.LocalUi && r.RunId == null);
        var decide = f.Store.Audits.Single().Commit;
        decide.Should().Match<Kora.Core.Authorization.FileAccess.FileAccessRuleCommit>(c => c.Action == FileAccessAuditAction.Decide
            && c.Outcome == SecurityAuditOutcome.Succeeded && c.ReasonCode == "user-always" && c.Initiator == SecurityAuditInitiator.LocalUser);
        f.Prompt.Behavior = null;
        (await f.RequestAsync(run, @"C:\Data\photos\b.jpg")).Kind.Should().Be(FileAccessOutcomeKind.Granted);
        f.Prompt.Cards.Should().ContainSingle();
        f.Service.CurrentCard.Should().BeNull();
    }

    [Fact]
    public async Task SessionAnswersRecordTheVoiceChannel()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Prompt.Behavior = f.Prompt.Answers(FileAccessDecision.AllowSession, channel: RequestOrigin.ActivatedVoice);
        (await f.RequestAsync(run)).Kind.Should().Be(FileAccessOutcomeKind.Granted);
        f.Store.Rules.Values.Single().Should().Match<FileAccessRule>(r => r.Lifetime == OperationGrantScope.Session
            && r.CreatorChannel == RequestOrigin.ActivatedVoice);
        f.Store.Audits.Single().Commit.Initiator.Should().Be(SecurityAuditInitiator.VoiceCommand);
    }

    [Fact]
    public async Task NeverAllowDeniesNowAndLaterAndSurvivesAScriptRevision()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Prompt.Behavior = f.Prompt.Answers(FileAccessDecision.NeverAllow, FileAccessScopeChoice.ParentFolder);
        (await f.RequestAsync(run)).Should().Be(FileAccessOutcome.Denied("user-never"));
        f.Store.Audits.Single().Commit.Outcome.Should().Be(SecurityAuditOutcome.Denied);
        f.Broker.Opened.Should().BeEmpty();
        using var revised = f.Register(NewRun(f.Run.SessionId), new("user.scripts", "photo-tidy", HashB));
        (await f.RequestAsync(revised, @"C:\Data\photos\b.jpg")).Should().Be(FileAccessOutcome.Denied("never-rule"));
        f.Prompt.Cards.Should().ContainSingle();
    }

    [Fact]
    public async Task DenySuppressesOnlyTheIdenticalRequestForTheSession()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Prompt.Behavior = f.Prompt.Answers(FileAccessDecision.Deny, FileAccessScopeChoice.ParentFolder);
        (await f.RequestAsync(run)).ReasonCode.Should().Be("user-deny");
        f.Store.Rules.Values.Single().Scope.Should().Be(Exact(@"C:\Data\photos\a.jpg"));
        (await f.RequestAsync(run)).ReasonCode.Should().Be("denied-this-session");
        f.Prompt.Cards.Should().ContainSingle();
        f.Prompt.Behavior = f.Prompt.Answers(FileAccessDecision.AllowOnce);
        (await f.RequestAsync(run, access: FileAccessKind.Write)).Kind.Should().Be(FileAccessOutcomeKind.Granted);
        f.Prompt.Cards.Should().HaveCount(2);
    }

    [Fact]
    public async Task OnceLastsForTheRunAndEndsAtReleaseWhichClosesHandles()
    {
        using var f = new FileAccessHarness();
        var run = f.Register();
        f.Prompt.Behavior = f.Prompt.Answers(FileAccessDecision.AllowOnce, FileAccessScopeChoice.ParentFolder);
        var granted = await f.RequestAsync(run);
        var rule = f.Store.Rules.Values.Single();
        rule.RunId.Should().Be(run.Request.InvocationId);
        f.Prompt.Behavior = null;
        (await f.RequestAsync(run, @"C:\Data\photos\b.jpg")).Kind.Should().Be(FileAccessOutcomeKind.Granted);

        using var other = f.Register(NewRun(f.Run.SessionId));
        (await f.RequestAsync(other, @"C:\Data\photos\b.jpg")).ReasonCode.Should().Be("no-answer");

        await In(run.Request, () => f.Service.ReleaseRunAsync(run, TestContext.Current.CancellationToken));
        f.Store.Rules[rule.Id].Status.Should().Be(OperationGrantStatus.Consumed);
        f.Store.Audits.Last().Commit.Action.Should().Be(FileAccessAuditAction.ReleaseRun);
        ((FakeHandle)granted.Handle!).Disposed.Should().BeTrue();
        (await f.RequestAsync(run)).Should().Be(FileAccessOutcome.Denied("run-released"));
        var audits = f.Store.Audits.Count;
        await In(run.Request, () => f.Service.ReleaseRunAsync(run, TestContext.Current.CancellationToken));
        f.Store.Audits.Should().HaveCount(audits);
        run.Dispose();
    }

    [Fact]
    public async Task ReleasingARunWithoutOnceRulesWritesNothing()
    {
        using var f = new FileAccessHarness();
        var run = f.Register();
        f.Seed(Folder(@"C:\Data"));
        await In(run.Request, () => f.Service.ReleaseRunAsync(run, TestContext.Current.CancellationToken));
        f.Store.Audits.Should().BeEmpty();
        await ((Func<Task>)(() => f.Service.ReleaseRunAsync(null!, TestContext.Current.CancellationToken))).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task ClosingTheCardWithoutAnAnswerDeniesWithoutARule()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Prompt.Behavior = (card, _) => { card.Cancel(); return Task.CompletedTask; };
        (await f.RequestAsync(run)).Should().Be(FileAccessOutcome.Denied("no-answer"));
        f.Store.Rules.Should().BeEmpty();
    }

    [Fact]
    public async Task CancellationWhileTheCardIsOpenCancelsItWithoutAnAnswerOrAudit()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        using var cancellation = new CancellationTokenSource();
        FileAccessCardViewModel? shown = null;
        f.Prompt.Behavior = async (card, token) =>
        {
            shown = card;
            f.Service.CurrentCard.Should().BeSameAs(card);
            await cancellation.CancelAsync();
            await Task.Delay(Timeout.Infinite, token);
        };
        var request = () => f.RequestCancellableAsync(run, cancellation.Token);
        await request.Should().ThrowAsync<OperationCanceledException>();
        (await shown!.Completion).Should().BeNull();
        f.Store.Audits.Should().BeEmpty();
        f.Service.CurrentCard.Should().BeNull();
    }

    [Fact]
    public async Task ReleasingTheRunWhileTheCardIsOpenRetiresTheCard()
    {
        using var f = new FileAccessHarness();
        var run = f.Register();
        f.Prompt.Behavior = async (card, token) =>
        {
            await In(run.Request, () => f.Service.ReleaseRunAsync(run, TestContext.Current.CancellationToken));
            await Task.Delay(Timeout.Infinite, token);
        };
        var request = () => f.RequestAsync(run);
        await request.Should().ThrowAsync<OperationCanceledException>();
        (await f.Prompt.Cards.Single().Completion).Should().BeNull();
        run.Dispose();
    }

    [Fact]
    public async Task APromptFailureCancelsTheCardAndPropagates()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Prompt.Behavior = (_, _) => throw new IOException("Synthetic native presentation failure.");
        await ((Func<Task>)(() => f.RequestAsync(run))).Should().ThrowAsync<IOException>();
        (await f.Prompt.Cards.Single().Completion).Should().BeNull();
        f.Prompt.Behavior = (_, _) => Task.FromException(new IOException("Synthetic asynchronous failure."));
        await ((Func<Task>)(() => f.RequestAsync(run))).Should().ThrowAsync<IOException>();
        f.Service.CurrentCard.Should().BeNull();
        f.Store.Rules.Should().BeEmpty();
    }

    [Fact]
    public async Task ANeverRuleCreatedWhileTheCardWasOpenWins()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        var answer = f.Prompt.Answers(FileAccessDecision.AllowAlways);
        f.Prompt.Behavior = async (card, token) =>
        {
            f.Seed(Folder(@"C:\Data"), FileAccessRuleEffect.Never, script: new("user.scripts", "photo-tidy", HashB));
            await answer(card, token);
        };
        (await f.RequestAsync(run)).Should().Be(FileAccessOutcome.Denied("never-rule"));
        f.Store.Rules.Values.Should().ContainSingle(rule => rule.Effect == FileAccessRuleEffect.Never);
    }

    [Fact]
    public async Task ClassificationChangedWhileTheCardWasOpenRejectsAnAnswerItNoLongerOffers()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        var answer = f.Prompt.Answers(FileAccessDecision.AllowAlways, FileAccessScopeChoice.ParentFolder);
        f.Prompt.Behavior = async (card, token) =>
        {
            await answer(card, token);
            f.Broker.Locations = new([At(@"C:\Users\me\AppData\Local\Kora")], [], [At(@"C:\Data")]);
        };
        (await f.RequestAsync(run)).Should().Be(FileAccessOutcome.Denied("answer-not-offered"));
        f.Store.Rules.Should().BeEmpty();
    }

    [Fact]
    public async Task ALostAdmissionAtCommitCreatesNoRule()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        var admitted = true;
        var answer = f.Prompt.Answers(FileAccessDecision.AllowAlways, admitted: () => admitted);
        f.Prompt.Behavior = async (card, token) =>
        {
            await answer(card, token);
            admitted = false;
        };
        await ((Func<Task>)(() => f.RequestAsync(run))).Should().ThrowAsync<InvalidOperationException>();
        f.Store.Rules.Should().BeEmpty();
        f.Broker.Opened.Should().BeEmpty();
    }

    [Fact]
    public async Task TheSessionEndingWhileTheCardWasOpenDeniesTheAnswer()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        var answer = f.Prompt.Answers(FileAccessDecision.AllowAlways);
        f.Prompt.Behavior = async (card, token) =>
        {
            await answer(card, token);
            f.Store.Sessions[run.Request.SessionId] = new(run.Request.SessionId, new(2), true);
            f.Store.Sessions[run.Request.SessionId] = f.Store.Sessions[run.Request.SessionId] with { IsActive = false };
        };
        (await f.RequestAsync(run)).ReasonCode.Should().Be("session-not-active");
        f.Store.Rules.Should().BeEmpty();
    }

    [Fact]
    public async Task OpenFailuresAreAuditedAsFailedWithoutAHandle()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Seed(Folder(@"C:\Data"));
        f.Broker.OpenFailure = new UnauthorizedAccessException("Synthetic denial.");
        (await f.RequestAsync(run)).Should().Be(FileAccessOutcome.Denied("open-failed"));
        f.Store.Audits.Last().Commit.Outcome.Should().Be(SecurityAuditOutcome.Failed);
        f.Broker.OpenFailure = new InvalidDataException("Synthetic unexpected failure.");
        await ((Func<Task>)(() => f.RequestAsync(run))).Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task AReparseEscapeDetectedFromTheOpenedHandleClosesItAndDenies()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Seed(Folder(@"C:\Data"));
        f.Broker.Final = _ => At(@"C:\Users\me\AppData\Local\Kora\keys.db");
        (await f.RequestAsync(run)).Should().Be(FileAccessOutcome.Denied("final-location-outside-scope"));
        f.Broker.Opened.Single().Disposed.Should().BeTrue();
    }

    [Fact]
    public async Task RevocationBeforeReleaseStopsTheNewHandle()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        var rule = f.Seed(Folder(@"C:\Data"));
        f.Store.BeforeTransition = call =>
        {
            if (call == 2) { f.Store.Rules[rule.Id] = f.Store.Rules[rule.Id].End(FileAccessRule.RemovedReason); }
        };
        (await f.RequestAsync(run)).Should().Be(FileAccessOutcome.Denied("revoked-before-release"));
        f.Broker.Opened.Single().Disposed.Should().BeTrue();
    }

    [Fact]
    public async Task SessionEndBeforeReleaseStopsAnAutomaticHandle()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Store.Level = SessionPermissionLevel.ApproveAll;
        f.Store.BeforeTransition = call =>
        {
            if (call == 2) { f.Store.Sessions[run.Request.SessionId] = new(run.Request.SessionId, new(1), false); }
        };
        (await f.RequestAsync(run)).ReasonCode.Should().Be("revoked-before-release");
    }

    [Fact]
    public async Task ANeverRuleAddedBeforeReleaseStopsTheNewHandle()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Seed(Folder(@"C:\Data"));
        f.Store.BeforeTransition = call =>
        {
            if (call == 2) { f.Seed(Folder(@"C:\Data\photos"), FileAccessRuleEffect.Never); }
        };
        (await f.RequestAsync(run)).ReasonCode.Should().Be("revoked-before-release");
    }

    [Fact]
    public async Task ReleaseDuringTheFinalCheckClosesTheNewHandle()
    {
        using var f = new FileAccessHarness();
        var run = f.Register();
        f.Seed(Folder(@"C:\Data"));
        f.Store.BeforeTransition = call =>
        {
            if (call == 2) { run.Release().Should().BeTrue(); }
        };
        (await f.RequestAsync(run)).Should().Be(FileAccessOutcome.Denied("run-released"));
        f.Broker.Opened.Single().Disposed.Should().BeTrue();
        f.Store.Rules.Should().ContainSingle("the denial cannot create or revive file authority");
        var denial = f.Store.Audits.Last();
        denial.Request.Should().Be(run.Request);
        denial.Commit.Outcome.Should().Be(SecurityAuditOutcome.Denied);
        denial.Commit.Rules.Should().BeEmpty();
        var audits = f.Store.Audits.Count;
        (await f.RequestAsync(run)).Should().Be(FileAccessOutcome.Denied("run-released"));
        f.Broker.Opened.Should().ContainSingle();
        f.Store.Audits.Should().HaveCount(audits);
        run.Dispose();
    }

    [Fact]
    public async Task OnlyOneCardIsShownAtATime()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        var firstShown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = f.Prompt.Answers(FileAccessDecision.AllowOnce);
        f.Prompt.Behavior = async (card, token) =>
        {
            if (f.Prompt.Cards.Count == 1)
            {
                firstShown.SetResult();
                await releaseFirst.Task;
            }
            await answer(card, token);
        };
        var first = f.RequestAsync(run);
        await firstShown.Task;
        var second = f.RequestAsync(run, @"C:\Data\video\b.mp4");
        f.Prompt.Cards.Should().ContainSingle();
        releaseFirst.SetResult();
        (await first).Kind.Should().Be(FileAccessOutcomeKind.Granted);
        (await second).Kind.Should().Be(FileAccessOutcomeKind.Granted);
        f.Prompt.Cards.Should().HaveCount(2);
    }

    [Fact]
    public void Released_runs_cannot_bind_a_new_generation_or_track_a_late_handle()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        run.MatchesGeneration(new(1)).Should().BeTrue();
        run.MatchesGeneration(new(1)).Should().BeTrue();
        run.MatchesGeneration(new(2)).Should().BeFalse();
        run.Release().Should().BeTrue();
        run.MatchesGeneration(new(1)).Should().BeFalse();
        run.MatchesGeneration(new(2)).Should().BeFalse();
        var handle = new FileAccessHarness.FakeHandle(At(@"C:\Data\a.txt"));
        run.TryTrack(handle).Should().BeFalse();
        handle.Dispose();
        f.Store.Audits.Should().BeEmpty();
        f.Broker.Opened.Should().BeEmpty();
    }

    [Fact]
    public async Task Release_after_the_final_check_still_closes_the_untracked_handle()
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        f.Store.Level = SessionPermissionLevel.ApproveAll;
        f.Store.AfterTransition = call =>
        {
            if (call == 2) { run.Release().Should().BeTrue(); }
        };
        (await f.RequestAsync(run)).Should().Be(FileAccessOutcome.Denied("run-released"));
        f.Broker.Opened.Should().ContainSingle().Which.Disposed.Should().BeTrue();
        f.Store.Rules.Should().BeEmpty();
        var denial = f.Store.Audits.Last();
        denial.Request.Should().Be(run.Request);
        denial.Commit.Outcome.Should().Be(SecurityAuditOutcome.Denied);
        denial.Commit.Rules.Should().BeEmpty();
        var audits = f.Store.Audits.Count;
        (await f.RequestAsync(run)).Should().Be(FileAccessOutcome.Denied("run-released"));
        f.Store.Audits.Should().HaveCount(audits);
        f.Broker.Opened.Should().ContainSingle();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Permission_wait_notifications_restore_the_running_clock_on_answer_or_prompt_failure(bool fail)
    {
        using var f = new FileAccessHarness();
        using var run = f.Register();
        var waiting = new List<bool>();
        f.Prompt.Behavior = fail ? (_, _) => throw new IOException("synthetic prompt failure")
            : f.Prompt.Answers(FileAccessDecision.AllowOnce);
        var request = () => FileAccessHarness.In(run.Request, () => f.Service.RequestAsync(run,
            @"C:\Data\a.txt", FileAccessTargetKind.File, FileAccessKind.Read, TestContext.Current.CancellationToken, waiting.Add));
        if (fail)
        {
            await request.Should().ThrowAsync<IOException>();
            f.Broker.Opened.Should().BeEmpty();
        }
        else { (await request()).Kind.Should().Be(FileAccessOutcomeKind.Granted); }
        waiting.Should().Equal(true, false);
        f.Broker.Effects.Should().Be(0);
    }

    [Fact]
    public async Task AnObservedScriptChangeRevokesAllowRulesButKeepsNeverRules()
    {
        using var f = new FileAccessHarness();
        var stale = f.Seed(Folder(@"C:\Data"));
        var never = f.Seed(Folder(@"C:\Private"), FileAccessRuleEffect.Never);
        var current = new FileAccessScriptIdentity("user.scripts", "photo-tidy", HashB);
        var kept = f.Seed(Folder(@"C:\Other"), script: current);
        var count = await In(f.Run, () => f.Service.ObserveScriptContentAsync(f.Run, current, () => true, TestContext.Current.CancellationToken));
        count.Should().Be(1);
        f.Store.Rules[stale.Id].Should().Match<FileAccessRule>(r => r.Status == OperationGrantStatus.Revoked
            && r.EndReason == FileAccessRule.ContentChangedReason);
        f.Store.Rules[never.Id].IsActive.Should().BeTrue();
        f.Store.Rules[kept.Id].IsActive.Should().BeTrue();
        (await In(f.Run, () => f.Service.ObserveScriptContentAsync(f.Run, current, () => true, TestContext.Current.CancellationToken))).Should().Be(0);
        f.Store.Audits.Should().ContainSingle();
        await ((Func<Task>)(() => f.Service.ObserveScriptContentAsync(null!, current, () => true, TestContext.Current.CancellationToken))).Should().ThrowAsync<ArgumentNullException>();
        await ((Func<Task>)(() => f.Service.ObserveScriptContentAsync(f.Run, null!, () => true, TestContext.Current.CancellationToken))).Should().ThrowAsync<ArgumentNullException>();
        await ((Func<Task>)(() => f.Service.ObserveScriptContentAsync(f.Run, current, null!, TestContext.Current.CancellationToken))).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task ManagementRevokesOrNarrowsOnlyTheInspectedRevision()
    {
        using var f = new FileAccessHarness();
        var rule = f.Seed(Folder(@"C:\Data"));
        var control = new HostRequest(new(Guid.NewGuid()), f.Run.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        var narrowed = await In(control, () => f.Service.NarrowRuleAsync(control, rule, Folder(@"C:\Data\photos"), () => true, TestContext.Current.CancellationToken));
        narrowed.Scope.Should().Be(Folder(@"C:\Data\photos"));
        f.Store.Audits.Last().Commit.Should().Match<Kora.Core.Authorization.FileAccess.FileAccessRuleCommit>(c =>
            c.Action == FileAccessAuditAction.Narrow && c.ReasonCode == "user-narrowed" && c.Initiator == SecurityAuditInitiator.LocalUser);
        var stale = () => In(control, () => f.Service.RevokeRuleAsync(control, rule, () => true, TestContext.Current.CancellationToken));
        await stale.Should().ThrowAsync<InvalidOperationException>();
        var voice = new HostRequest(new(Guid.NewGuid()), f.Run.SessionId, new(Guid.NewGuid()), RequestOrigin.ActivatedVoice);
        var revoked = await In(voice, () => f.Service.RevokeRuleAsync(voice, narrowed, () => true, TestContext.Current.CancellationToken));
        revoked.Status.Should().Be(OperationGrantStatus.Revoked);
        f.Store.Audits.Last().Commit.Initiator.Should().Be(SecurityAuditInitiator.VoiceCommand);
        var system = new HostRequest(new(Guid.NewGuid()), f.Run.SessionId, new(Guid.NewGuid()), RequestOrigin.HostSystem);
        await ((Func<Task>)(() => In(system, () => f.Service.RevokeRuleAsync(system, revoked, () => true, TestContext.Current.CancellationToken))))
            .Should().ThrowAsync<InvalidOperationException>();
        await ((Func<Task>)(() => f.Service.RevokeRuleAsync(null!, rule, () => true, TestContext.Current.CancellationToken))).Should().ThrowAsync<ArgumentNullException>();
        await ((Func<Task>)(() => f.Service.RevokeRuleAsync(control, null!, () => true, TestContext.Current.CancellationToken))).Should().ThrowAsync<ArgumentNullException>();
        await ((Func<Task>)(() => f.Service.RevokeRuleAsync(control, rule, null!, TestContext.Current.CancellationToken))).Should().ThrowAsync<ArgumentNullException>();
        await ((Func<Task>)(() => f.Service.NarrowRuleAsync(control, rule, null!, () => true, TestContext.Current.CancellationToken))).Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task DiagnosticsCarryOnlyOutcomeReasonAndFailureTypeNeverPaths()
    {
        var logger = new CapturingLogger();
        using var f = new FileAccessHarness(logger: logger);
        using var run = f.Register();
        f.Seed(Folder(@"C:\Data"));
        await f.RequestAsync(run);
        f.Broker.OpenFailure = new InvalidDataException(@"C:\Data\photos\a.jpg private failure body");
        await ((Func<Task>)(() => f.RequestAsync(run))).Should().ThrowAsync<InvalidDataException>();
        logger.Messages.Should().Equal("Script file-access request Granted: rule-allowed",
            "Script file-access request failed: InvalidDataException");
        logger.Messages.Should().NotContain(message => message.Contains(@"C:\", StringComparison.OrdinalIgnoreCase)
            || message.Contains("photos", StringComparison.OrdinalIgnoreCase) || message.Contains("private", StringComparison.Ordinal));
    }

    private sealed class CapturingLogger : ILogger<ScriptFileAccessService>
    {
        internal List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }
}
