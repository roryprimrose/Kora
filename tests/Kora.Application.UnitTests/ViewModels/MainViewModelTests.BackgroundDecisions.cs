using System.Diagnostics;
using System.Reflection;

using AwesomeAssertions;

using Kora.Application.Interaction;
using Kora.Application.UnitTests.Interaction;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    // Exercise denied host inputs at the routing seam; the public input owners reject these before dispatch.
    private static Func<SpokenApprovalReply?, QuestionVoiceCommand?, WaitingDecisionVoiceCommand?, string,
        SecurityAuditInitiator, Task> BackgroundRoute(MainViewModel model) =>
        typeof(MainViewModel).GetMethod("ExecuteBackgroundDecisionAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Func<SpokenApprovalReply?, QuestionVoiceCommand?, WaitingDecisionVoiceCommand?, string,
                SecurityAuditInitiator, Task>>(model);

    private static MainViewModel.BackgroundDecisionTarget BackgroundTarget(InteractionFixture host,
        HostQuestionRecord question, string name, Func<bool>? current = null, Action? beforeCommit = null) =>
        new(name, false, question, current ?? (static () => true),
            (_, admitted) => Task.FromResult(new HostInteractionDecision(
                admitted() ? HostInteractionOutcome.Presented : HostInteractionOutcome.Denied, "synthetic-review", question)),
            async (answer, approval, admitted) =>
            {
                answer.SessionId.Should().Be(question.Key.Request.SessionId);
                answer.DecisionId.Should().Be(question.Key.QuestionId.Value);
                answer.DecisionRevision.Should().Be(question.Key.Revision.Value);
                var root = HostActivity.RequireCurrent();
                root.Request.SessionId.Should().Be(answer.SessionId);
                root.Request.Origin.Should().Be(answer.AnswerChannel);
                root.Request.InvocationId.Should().BeNull();
                root.Activity!.ParentId.Should().BeNull();
                root.Activity.Links.Should().NotBeEmpty();
                beforeCommit?.Invoke();
                return await host.RunAsync(() => question.Proposal is null
                    ? host.Questions.CancelAsync(question, answer.AnswerChannel, admitted, CancellationToken.None)
                    : approval?.Decision == SpokenApprovalReply.Operation.Deny
                        ? host.Authorization.CancelReplyAsync(question, answer.AnswerChannel, admitted, CancellationToken.None, answer)
                        : host.Authorization.ApproveAsync(question, new([approval?.Decision switch
                        {
                            SpokenApprovalReply.Operation.Once => "once",
                            SpokenApprovalReply.Operation.Session => "session",
                            _ => "perpetual",
                        }]), answer.AnswerChannel, admitted, CancellationToken.None, answer));
            }, _ => Task.FromResult(true));

    [Theory]
    [InlineData("approve once", false)]
    [InlineData("approve for session", false)]
    [InlineData("approve always", false)]
    [InlineData("deny", false)]
    [InlineData("cancel question", false)]
    [InlineData("approve once", true)]
    [InlineData("cancel question", true)]
    public async Task SingleBackgroundDecisionReadsItsSessionAndFullDecisionBeforeTheExactCommit(string phrase, bool typed)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var ordinary = phrase is "cancel question";
        var question = ordinary ? await host.QuestionAsync()
            : (await host.RunAsync(() => host.Authorization.PresentAsync(host.Request, CancellationToken.None))).Question!;
        var before = host.Store.Commits.Count;
        var target = BackgroundTarget(host, question, "Budget review", beforeCommit: () =>
        {
            f.TextToSpeech.SpokenText.Should().StartWith("In Budget review, a ");
            f.TextToSpeech.SpokenText.Should().Contain(question.Spec.Text);
            f.TextToSpeech.IsSpeaking.Should().BeFalse();
            host.Store.Commits.Count.Should().Be(before);
        });
        f.ViewModel.BindBackgroundDecisions(() => [target], host.Time);
        if (typed) { await f.RunAsync("Kora, " + phrase); }
        else { await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1); }
        var stored = host.Store.Snapshot.Questions.Single();
        stored.Status.Should().Be(ordinary || phrase is "deny" ? QuestionStatus.Cancelled : QuestionStatus.Answered);
        stored.AnswerChannel.Should().Be(typed ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice);
        host.Store.Commits[^1].Audit.Initiator.Should().Be(typed ? SecurityAuditInitiator.TypedCommand : SecurityAuditInitiator.VoiceCommand);
        if (phrase is "approve for session")
        { host.Store.Snapshot.Grants.Single().ApprovedProposal.Request.SessionId.Should().Be(question.Key.Request.SessionId); }
        f.ViewModel.Transcript.Should().Contain("Budget review").And.NotContain(question.Spec.Text);
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("answer question", true)]
    [InlineData("hear then answer", true)]
    [InlineData("answer question", false)]
    public async Task BackgroundQuestionOpeningUsesCompleteReadbackWithoutCommitting(string phrase, bool opened)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = await host.QuestionAsync();
        var called = false;
        var target = BackgroundTarget(host, question, "Trip notes") with
        {
            OpenReplyAsync = admitted =>
            {
                called = true;
                admitted().Should().BeTrue();
                f.TextToSpeech.SpokenText.Should().Contain("Option 1: First.").And.Contain("Answer this question by voice.");
                return Task.FromResult(opened);
            },
        };
        f.ViewModel.BindBackgroundDecisions(() => [target], host.Time);
        await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1);
        called.Should().BeTrue();
        host.Store.Snapshot.Questions.Single().Should().Be(question);
        f.ViewModel.Transcript.Should().Contain(opened ? "opened in Trip notes" : "refused");
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task AmbiguityProducesFrozenContentFreeListAndChoiceDoesNotAnswer()
    {
        var f = await ReplyHostAsync();
        using var first = new InteractionFixture();
        using var second = new InteractionFixture();
        var a = (await first.RunAsync(() => first.Authorization.PresentAsync(first.Request, CancellationToken.None))).Question!;
        var b = (await second.RunAsync(() => second.Authorization.PresentAsync(second.Request, CancellationToken.None))).Question!;
        var targets = new[] { BackgroundTarget(first, a, "Budget review"), BackgroundTarget(second, b, "Trip notes") };
        f.ViewModel.BindBackgroundDecisions(() => targets, first.Time);
        await f.RaiseActivatedTranscriptAsync("Kora, approve once", 1);
        f.TextToSpeech.SpokenText.Should().Contain("1: Budget review, tool approval.").And.Contain("2: Trip notes, tool approval.")
            .And.NotContain(a.Spec.Text);
        await f.RaiseActivatedTranscriptAsync("Kora, choose waiting decision 2", 2);
        first.Store.Snapshot.Grants.Should().BeEmpty();
        second.Store.Snapshot.Grants.Should().BeEmpty();
        f.TextToSpeech.SpokenText.Should().StartWith("In Trip notes, a tool approval is waiting.")
            .And.Contain("Say approve once");
        targets = targets.Reverse().ToArray();
        await f.RaiseActivatedTranscriptAsync("Kora, approve once", 3);
        first.Store.Snapshot.Grants.Should().BeEmpty();
        second.Store.Snapshot.Grants.Should().ContainSingle();
        f.TextToSpeech.SpokenText.Should().StartWith("In Trip notes");
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("stale")]
    [InlineData("privacy")]
    [InlineData("owner")]
    [InlineData("output")]
    [InlineData("review-denied")]
    [InlineData("review-foreign")]
    [InlineData("commit-denied")]
    [InlineData("option")]
    [InlineData("kind")]
    [InlineData("form")]
    [InlineData("clipboard")]
    [InlineData("unsupported")]
    [InlineData("missing-readback")]
    [InlineData("binding")]
    public async Task BackgroundDecisionFailuresNeverAnswerOrGuessAnotherCard(string boundary)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = (await host.RunAsync(() => host.Authorization.PresentAsync(host.Request, CancellationToken.None))).Question!;
        var current = true;
        var target = BackgroundTarget(host, question, "Budget review", () => current);
        if (boundary is "review-denied")
        { target = target with { ReviewAsync = (_, _) => Task.FromResult(new HostInteractionDecision(HostInteractionOutcome.Denied, "denied")) }; }
        if (boundary is "review-foreign")
        { target = target with { ReviewAsync = (_, _) => Task.FromResult(new HostInteractionDecision(HostInteractionOutcome.Presented, "foreign", question with { Key = question.Key.Next() })) }; }
        if (boundary is "commit-denied")
        { target = target with { CommitAsync = (_, _, _) => Task.FromResult(new HostInteractionDecision(HostInteractionOutcome.Denied, "denied")) }; }
        if (boundary is "option") { target = target with { Question = question with { Spec = new(question.Spec.Text, QuestionKind.SingleChoice, [new("once", "Once")], purpose: "authorization", sourceId: "host-operation") } }; }
        if (boundary is "form") { target = target with { Question = question with { Spec = new("Form", QuestionKind.Form, [], fields: [new("f", "F", QuestionKind.Text, [], 10, 20)]) } }; }
        if (boundary is "clipboard") { target = target with { Question = question with { Spec = new(question.Spec.Text, QuestionKind.SingleChoice, question.Spec.Options, purpose: "authorization", sourceId: "clipboard-read") } }; }
        if (boundary is "unsupported") { target = target with { Question = question with { Spec = InteractionFixture.Choice() } }; }
        if (boundary is "missing-readback")
        { target = target with { Question = question with { Spec = new(question.Spec.Text, QuestionKind.SingleChoice, question.Spec.Options, purpose: "authorization", sourceId: "script-review") } }; }
        f.ViewModel.BindBackgroundDecisions(() => [target], host.Time);
        if (boundary is "output") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "stale") { current = false; }
            if (boundary is "privacy") { f.Session.IsUnlocked = false; }
            if (boundary is "owner") { f.ViewModel.BindVoiceOwnershipGate(static () => false); }
            if (boundary is "binding") { f.ViewModel.BindBackgroundDecisions(static () => [], host.Time); }
        };
        await f.RaiseActivatedTranscriptAsync(boundary is "kind" ? "Kora, cancel question"
            : boundary is "option" ? "Kora, approve always" : "Kora, approve once", 1);
        host.Store.Snapshot.Questions.Single().Should().Be(question);
        host.Store.Snapshot.Grants.Should().BeEmpty();
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("no-list")]
    [InlineData("out-of-range")]
    [InlineData("expiry")]
    [InlineData("changed")]
    [InlineData("choice-stale")]
    [InlineData("choice-expired")]
    [InlineData("wrong-kind")]
    public async Task FrozenChoiceRefusesMissingExpiredChangedOrWrongKindDecisions(string boundary)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = await host.QuestionAsync();
        var current = true;
        var target = BackgroundTarget(host, question, "Trip notes", () => current);
        f.ViewModel.BindBackgroundDecisions(() => [target], host.Time);
        if (boundary is not "no-list") { await f.RunAsync("Kora, waiting decisions"); }
        if (boundary is "expiry") { host.Time.Now += TimeSpan.FromMinutes(2); }
        if (boundary is "changed") { current = false; }
        await f.RunAsync(boundary is "out-of-range" ? "Kora, choose waiting decision 2" : "Kora, choose waiting decision 1");
        if (boundary is "choice-stale" or "choice-expired" or "wrong-kind")
        {
            if (boundary is "choice-stale") { current = false; }
            if (boundary is "choice-expired") { host.Time.Now += TimeSpan.FromMinutes(2); }
            await f.RunAsync(boundary is "wrong-kind" ? "Kora, approve once" : "Kora, cancel question");
        }
        f.ViewModel.Transcript.Should().Contain("refused");
        host.Store.Snapshot.Questions.Single().Should().Be(question);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task ForegroundAnswerWinsAndItsListEntryUsesThisConversationWithoutDisclosure()
    {
        var f = await ReplyHostAsync();
        using var foreground = new InteractionFixture();
        using var background = new InteractionFixture();
        var a = (await foreground.RunAsync(() => foreground.Authorization.PresentAsync(foreground.Request, CancellationToken.None))).Question!;
        var b = (await background.RunAsync(() => background.Authorization.PresentAsync(background.Request, CancellationToken.None))).Question!;
        f.ViewModel.BindSpokenToolApprovals(() => [ApprovalTarget(foreground, a)]);
        f.ViewModel.BindBackgroundDecisions(() => [BackgroundTarget(foreground, a, "Open chat") with { IsForeground = true },
            BackgroundTarget(background, b, "Other chat")], foreground.Time);
        await f.RunAsync("Kora, waiting decisions");
        f.TextToSpeech.SpokenText.Should().Contain("1: this conversation, tool approval.");
        await f.RunAsync("Kora, choose waiting decision 1");
        await f.RunAsync("Kora, approve once");
        foreground.Store.Snapshot.Grants.Should().ContainSingle();
        background.Store.Snapshot.Grants.Should().BeEmpty();
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("no-name")]
    [InlineData("name-unavailable")]
    [InlineData("initiator")]
    [InlineData("no-host")]
    [InlineData("invocation")]
    [InlineData("system")]
    [InlineData("privacy")]
    [InlineData("invalid")]
    public async Task BackgroundRoutingRejectsNonUserOrUnadmittedInputBeforeReadingAnyTarget(string boundary)
    {
        var f = new Fixture();
        if (boundary is "name-unavailable")
        { f.NamePreferences.Name = "Supported Commands"; await f.ViewModel.InitializeAsync(); }
        var captures = 0;
        f.ViewModel.BindBackgroundDecisions(() => { captures++; return []; }, TimeProvider.System);
        if (boundary is "privacy") { f.Session.IsUnlocked = false; }
        var request = HostRequest.Create(boundary is "system" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi);
        if (boundary is "invocation")
        { request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid())); }
        using var root = boundary is "no-host" ? null
            : HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await BackgroundRoute(f.ViewModel)(null, null,
            WaitingDecisionVoiceCommand.Parse(boundary is "invalid" ? "choose waiting decision zero" : "waiting decisions", "Kora")!,
            boundary is "no-name" ? "waiting decisions" : "Kora, waiting decisions",
            boundary is "initiator" ? SecurityAuditInitiator.ModelSuggestion : SecurityAuditInitiator.TypedCommand);
        captures.Should().Be(0);
        f.TextToSpeech.SpokenText.Should().BeNull();
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WaitingListIsEmptyWithoutBindingAndRetiresWhenPrivateAdmissionChanges(bool revoke)
    {
        var f = await ReplyHostAsync();
        if (revoke)
        {
            f.ViewModel.BindBackgroundDecisions(static () => [], TimeProvider.System);
            f.ViewModel.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(MainViewModel.IsSpeaking), StringComparison.Ordinal) && !f.ViewModel.IsSpeaking)
                { f.Session.IsUnlocked = false; }
            };
        }
        await f.RunAsync("Kora, waiting decisions");
        f.TextToSpeech.SpokenText.Should().StartWith("0 decisions are waiting.");
        f.ViewModel.Transcript.Should().Contain(revoke ? "refused" : "0 decisions");
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task ReentrantWaitingListCannotReplaceAnInFlightBackgroundReadback()
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = await host.QuestionAsync();
        f.ViewModel.BindBackgroundDecisions(() => [BackgroundTarget(host, question, "Trip notes") with
        {
            ReviewAsync = async (_, _) =>
            {
                await BackgroundRoute(f.ViewModel)(null, null, WaitingDecisionVoiceCommand.Parse("waiting decisions", "Kora")!,
                    "Kora, waiting decisions", SecurityAuditInitiator.TypedCommand);
                f.ViewModel.Transcript.Should().Contain("refused");
                return new(HostInteractionOutcome.Presented, "review", question);
            },
        }], host.Time);
        await f.RunAsync("Kora, cancel question");
        host.Store.Snapshot.Questions.Single().Status.Should().Be(QuestionStatus.Cancelled);
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("invalid-operation")]
    [InlineData("io")]
    [InlineData("permission")]
    [InlineData("cancellation")]
    [InlineData("argument")]
    [InlineData("unexpected")]
    public async Task BackgroundReviewFailuresNeverCommitOrConvertUnexpectedErrorsIntoSuccess(string boundary)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = await host.QuestionAsync();
        Exception error = boundary switch
        {
            "invalid-operation" => new InvalidOperationException("Unavailable"),
            "io" => new IOException("Unavailable"),
            "permission" => new UnauthorizedAccessException("Unavailable"),
            "cancellation" => new OperationCanceledException("Retired"),
            "argument" => new ArgumentException("Invalid"),
            _ => new NotSupportedException("Unexpected"),
        };
        f.ViewModel.BindBackgroundDecisions(() => [BackgroundTarget(host, question, "Trip notes") with
        { ReviewAsync = (_, _) => throw error }], host.Time);
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        var run = () => BackgroundRoute(f.ViewModel)(null, QuestionVoiceCommand.Parse("cancel question", "Kora"), null,
            "Kora, cancel question", SecurityAuditInitiator.TypedCommand);
        if (boundary is "unexpected") { await run.Should().ThrowAsync<NotSupportedException>(); }
        else { await run(); f.ViewModel.Transcript.Should().Contain("refused"); }
        host.Store.Snapshot.Questions.Single().Should().Be(question);
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("key", false)]
    [InlineData("session", false)]
    [InlineData("revision", false)]
    [InlineData("channel", false)]
    [InlineData("host-scope", false)]
    [InlineData("key", true)]
    [InlineData("session", true)]
    [InlineData("revision", true)]
    [InlineData("channel", true)]
    [InlineData("host-scope", true)]
    public async Task BackgroundApprovalProofCannotBeAppliedToAnotherDecisionOrChannel(string boundary, bool deny)
    {
        using var host = new InteractionFixture();
        var question = (await host.RunAsync(() => host.Authorization.PresentAsync(host.Request, CancellationToken.None))).Question!;
        DecisionAnswer answer;
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request))
        {
            answer = boundary is "host-scope"
                ? DecisionAnswer.CaptureHost(question.Key.QuestionId.Value, question.Key.Revision.Value, RequestOrigin.LocalUi, !deny)
                : DecisionAnswer.Capture(boundary is "key" ? Guid.NewGuid() : question.Key.QuestionId.Value,
                boundary is "session" ? new(Guid.NewGuid()) : question.Key.Request.SessionId,
                question.Key.Revision.Value + (boundary is "revision" ? 1 : 0), RequestOrigin.LocalUi, !deny);
        }
        var channel = boundary is "channel" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
        var result = await host.RunAsync(() => deny
            ? host.Authorization.CancelReplyAsync(question, channel, static () => true, CancellationToken.None, answer)
            : host.Authorization.ApproveAsync(question, new(["once"]), channel, static () => true, CancellationToken.None, answer));
        result.Outcome.Should().Be(HostInteractionOutcome.Denied);
        result.Reason.Should().Be("exact-background-answer-unavailable");
        host.Store.Snapshot.Questions.Single().Should().Be(question);
        host.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Theory]
    [InlineData("accepted")]
    [InlineData("readback-mismatch")]
    [InlineData("retired-after-playback")]
    public async Task BackgroundBundledReadbackMustMatchAndRemainCurrentThroughPlaybackCompletion(string boundary)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = await SpokenApprovalReadbackTests.PresentBundled(host);
        var readback = SpokenApprovalReadback.ForBundledScript(
            boundary is "readback-mismatch" ? question with { Key = question.Key.Next() } : question,
            SpokenApprovalReadbackTests.BundledScript());
        var current = true;
        var target = BackgroundTarget(host, question, "Maintenance", () => current) with { Readback = readback };
        f.ViewModel.BindBackgroundDecisions(() => [target], host.Time);
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (boundary is "retired-after-playback"
                && string.Equals(args.PropertyName, nameof(MainViewModel.IsSpeaking), StringComparison.Ordinal) && !f.ViewModel.IsSpeaking)
            { current = false; }
        };
        await f.RunAsync("Kora, approve once");
        if (boundary is "accepted")
        {
            f.TextToSpeech.SpokenText.Should().Contain(readback.Text);
            host.Store.Snapshot.Questions.Single().Status.Should().Be(QuestionStatus.Answered);
        }
        else
        {
            f.ViewModel.Transcript.Should().Contain("refused");
            host.Store.Snapshot.Questions.Single().Should().Be(question);
        }
        f.ViewModel.Dispose();
    }
}
