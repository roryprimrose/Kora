using AwesomeAssertions;
using Kora.Application.UnitTests.Interaction;
using Kora.Application.ViewModels;
using Kora.Application.Interaction;
using Kora.Core.Commands;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using SpokenToolApprovalTarget = Kora.Application.ViewModels.MainViewModel.SpokenToolApprovalTarget;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("accepted")]
    [InlineData("typed")]
    [InlineData("typed-target")]
    [InlineData("typed-admission")]
    [InlineData("privacy")]
    [InlineData("stale-playback")]
    [InlineData("missing-callback")]
    [InlineData("no-target")]
    [InlineData("several-targets")]
    [InlineData("denied")]
    [InlineData("missing-explanation")]
    [InlineData("foreign")]
    [InlineData("withdrawn")]
    [InlineData("admission")]
    [InlineData("not-shown")]
    public async Task ClipboardWhyAndReturnNeverAnswerAndRequireOneCurrentPolicyPermittedTarget(string boundary)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        host.ChangeProposal(Kora.Application.Context.ClipboardPermissionSourceUsePolicy.CreateReadBinding());
        host.Store.Change(s => s with { Permission = SessionPermissionPolicy.Default(s.Session) });
        var question = (await host.RunAsync(() => host.Authorization.RequestGrantAsync(host.Request,
            new("private payload", QuestionKind.SingleChoice, [new("once", "Once")],
                purpose: "authorization", sourceId: "clipboard-read"), CancellationToken.None))).Question!;
        PendingOperationExplanation? shown = null;
        var current = true;
        var invoked = 0;
        SpokenToolApprovalTarget Capture()
        {
            var expected = shown;
            var target = ApprovalTarget(host, question, () => current && ReferenceEquals(shown, expected));
            async Task<HostInteractionDecision> Observe(bool returning, RequestOrigin channel, Func<bool> admitted)
            {
                invoked++;
                channel.Should().Be(boundary.StartsWith("typed", StringComparison.Ordinal) ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice);
                var result = await host.RunAsync(() => host.Authorization.ExplainPendingClipboardReadAsync(
                    question, returning ? shown : null, CancellationToken.None, channel, admitted));
                if (boundary is "withdrawn") { current = false; }
                if (boundary is "admission") { f.ViewModel.BindSpokenToolApprovals(static () => []); }
                if (boundary is "denied") { return new(HostInteractionOutcome.Denied, "synthetic-refusal"); }
                if (boundary is "missing-explanation") { return result with { Explanation = null }; }
                if (boundary is not "not-shown") { shown = returning ? null : result.Explanation; }
                return result;
            }
            return target with
            {
                Question = boundary is "foreign" && invoked > 0 ? question with { Key = question.Key.Next() } : question,
                ExplainAsync = boundary is "missing-callback" ? null : (channel, admitted) => Observe(false, channel, admitted),
                ReturnAsync = (channel, admitted) => Observe(true, channel, admitted),
                PolicyExplanation = shown,
            };
        }
        f.ViewModel.BindSpokenToolApprovals(() => Enumerable.Range(0,
            boundary is "no-target" ? 0 : boundary is "several-targets" ? 2 : 1).Select(_ => Capture()).ToArray());
        if (boundary is "privacy") { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        if (boundary is "stale-playback") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (!string.Equals(args.PropertyName, nameof(f.ViewModel.Transcript), StringComparison.Ordinal)
                || !f.ViewModel.Transcript.StartsWith("Explanation only.", StringComparison.Ordinal)) { return; }
            if (boundary is "typed-target") { current = false; }
            if (boundary is "typed-admission") { f.ViewModel.BindSpokenToolApprovals(static () => []); }
        };
        if (boundary.StartsWith("typed", StringComparison.Ordinal)) { await f.RunAsync("Kora, why is this allowed"); }
        else { await f.RaiseActivatedTranscriptAsync("Kora, why does it need approval", 1); }
        if (boundary is "accepted" or "typed")
        {
            f.ViewModel.Transcript.Should().Contain("No applicable exact grant");
            if (boundary is "typed")
            { await f.RunAsync("Kora, return to same approval"); f.TextToSpeech.SpokenText.Should().BeNull(); }
            else
            {
                f.TextToSpeech.SpokenText.Should().NotContain("private payload");
                await f.RaiseActivatedTranscriptAsync("Kora, return to same approval", 2);
            }
            shown.Should().BeNull();
            f.ViewModel.Transcript.Should().Contain("approval readback again");
            invoked.Should().Be(2);
        }
        else { f.ViewModel.Transcript.Should().Contain("refused"); }
        host.Store.Snapshot.Questions.Should().ContainSingle().Which.Should().BeSameAs(question);
        host.Store.Snapshot.Grants.Should().BeEmpty();
        host.Store.Snapshot.Admissions.Should().BeEmpty();
        f.ClipboardReader.Calls.Should().Be(0);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task ApprovalCannotBeAnsweredWhileItsExplanationIsShown()
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = (await host.RunAsync(() => host.Authorization.PresentAsync(host.Request, CancellationToken.None))).Question!;
        f.ViewModel.BindSpokenToolApprovals(() => [ApprovalTarget(host, question) with
        {
            PolicyExplanation = new(question.Key, question.SessionGeneration, question.ExpiresAt, question.Proposal!,
                SessionPermissionPolicy.Default(host.Store.Snapshot.Session), host.Store.Snapshot.Policy, null),
        }]);
        await f.RaiseActivatedTranscriptAsync("Kora, approve once", 1);
        host.Store.Snapshot.Grants.Should().BeEmpty();
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("launch", "Kora, approve once", "accepted")]
    [InlineData("cleanup", "Kora, approve once", "accepted")]
    [InlineData("launch", "Kora, deny", "accepted")]
    [InlineData("cleanup", "Kora, deny", "accepted")]
    [InlineData("launch", "Kora, approve once", "privacy")]
    [InlineData("cleanup", "Kora, deny", "privacy")]
    [InlineData("cleanup", "Kora, approve once", "stale")]
    [InlineData("launch", "Kora, approve once", "missing-readback")]
    [InlineData("launch", "Kora, approve for session", "not-offered")]
    [InlineData("cleanup", "Kora, approve always", "not-offered")]
    public async Task ProcessRepliesRequireCompletePolicyPermittedCurrentReadbackAndOfferedScope(
        string action, string command, string boundary)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var review = SpokenApprovalReadbackTests.ProcessReview(action);
        var question = await SpokenApprovalReadbackTests.PresentMcp(host, review);
        var readback = SpokenApprovalReadback.ForMcpProcess(question, review)!;
        var current = true;
        var target = ApprovalTarget(host, question, () => current);
        f.ViewModel.BindSpokenToolApprovals(() => [target with
        {
            Readback = boundary is "missing-readback" ? null : readback,
            AnswerAsync = async (reply, channel, admitted) =>
            {
                f.TextToSpeech.SpokenText.Should().Contain(readback.Text)
                    .And.NotContain("private-argument-value").And.NotContain("private-environment-value");
                f.TextToSpeech.IsSpeaking.Should().BeFalse();
                return await target.AnswerAsync(reply, channel, admitted);
            },
        }]);
        if (boundary is "privacy") { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        if (boundary is "stale") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        await f.RaiseActivatedTranscriptAsync(command, 1);
        if (boundary is "accepted")
        {
            host.Store.Snapshot.Questions.Single().AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
            host.Store.Snapshot.Questions.Single().Status.Should().Be(command.EndsWith("deny", StringComparison.Ordinal)
                ? QuestionStatus.Cancelled : QuestionStatus.Answered);
        }
        else
        {
            host.Store.Snapshot.Grants.Should().BeEmpty();
            host.Store.Snapshot.Questions.Single().Should().Be(question);
            f.ViewModel.Transcript.Should().Contain("refused");
        }
        host.Store.Snapshot.Admissions.Should().BeEmpty();
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("Kora, approve once", "accepted")]
    [InlineData("Kora, approve for session", "accepted")]
    [InlineData("Kora, approve always", "accepted")]
    [InlineData("Kora, deny", "accepted")]
    [InlineData("Kora, approve once", "privacy")]
    [InlineData("Kora, approve once", "stale")]
    [InlineData("Kora, approve once", "missing-readback")]
    [InlineData("Kora, approve always", "not-offered")]
    public async Task BundledVoiceReplyRequiresCompletePolicyPermittedCurrentPackageReadback(string command, string boundary)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = await SpokenApprovalReadbackTests.PresentBundled(host, always: boundary is not "not-offered");
        var readback = SpokenApprovalReadback.ForBundledScript(question, SpokenApprovalReadbackTests.BundledScript());
        var current = true;
        var target = ApprovalTarget(host, question, () => current);
        f.ViewModel.BindSpokenToolApprovals(() => [target with
        {
            Readback = boundary is "missing-readback" ? null : readback,
            AnswerAsync = async (reply, channel, admitted) =>
            {
                f.TextToSpeech.SpokenText.Should().Contain(readback.Text);
                f.TextToSpeech.IsSpeaking.Should().BeFalse();
                return await target.AnswerAsync(reply, channel, admitted);
            },
        }]);
        if (boundary is "privacy") { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        if (boundary is "stale") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        await f.RaiseActivatedTranscriptAsync(command, 1);
        if (boundary is "accepted")
        {
            host.Store.Snapshot.Questions.Single().AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
            host.Store.Snapshot.Questions.Single().Status.Should().Be(command.EndsWith("deny", StringComparison.Ordinal)
                ? QuestionStatus.Cancelled : QuestionStatus.Answered);
        }
        else
        {
            host.Store.Snapshot.Grants.Should().BeEmpty();
            host.Store.Snapshot.Questions.Single().Should().Be(question);
            f.ViewModel.Transcript.Should().Contain("refused");
            (await host.RunAsync(() => host.Authorization.ApproveAsync(question.Key, new(["once"]),
                RequestOrigin.LocalUi, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Approved);
        }
        host.Store.Snapshot.Admissions.Should().BeEmpty();
        f.ClipboardReader.Calls.Should().Be(0);
        f.ViewModel.Dispose();
    }

    private static SpokenToolApprovalTarget ApprovalTarget(InteractionFixture host, HostQuestionRecord question,
        Func<bool>? current = null) => new(question, current ?? (static () => true),
        (channel, admitted) => host.RunAsync(() => host.Authorization.ReviewReplyAsync(question,
            channel, admitted, CancellationToken.None)),
        (reply, channel, admitted) => host.RunAsync(() => reply.Decision == SpokenApprovalReply.Operation.Deny
            ? host.Authorization.CancelReplyAsync(question, channel, admitted, CancellationToken.None)
            : host.Authorization.ApproveAsync(question,
                new([reply.Decision == SpokenApprovalReply.Operation.Once ? "once"
                    : reply.Decision == SpokenApprovalReply.Operation.Always ? "perpetual" : "session"]),
                channel, admitted, CancellationToken.None)));

    [Theory]
    [InlineData("approve once", HostInteractionOutcome.Approved)]
    [InlineData("approve for session", HostInteractionOutcome.Approved)]
    [InlineData("deny", HostInteractionOutcome.Cancelled)]
    public async Task TypedApprovalEquivalentAnswersOnlyTheCapturedLiveCard(string command, HostInteractionOutcome outcome)
    {
        var f = new Fixture();
        using var host = new InteractionFixture();
        var question = (await host.RunAsync(() => host.Authorization.PresentAsync(host.Request, CancellationToken.None))).Question!;
        f.ViewModel.BindSpokenToolApprovals(() => [ApprovalTarget(host, question)]);
        await f.RunAsync(command);
        host.Store.Commits.Last().Decision.Outcome.Should().Be(outcome);
        host.Store.Snapshot.Questions.Single().AnswerChannel.Should().Be(RequestOrigin.LocalUi);
        f.TextToSpeech.SpokenText.Should().BeNull();
        f.ClipboardReader.Calls.Should().Be(0);
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task MissingAndAmbiguousCardsNeverReachAnAnswerOrModel(int count)
    {
        var f = new Fixture();
        using var host = new InteractionFixture();
        var question = (await host.RunAsync(() => host.Authorization.PresentAsync(host.Request, CancellationToken.None))).Question!;
        f.ViewModel.BindSpokenToolApprovals(() => Enumerable.Repeat(ApprovalTarget(host, question), count).ToArray());
        await f.RunAsync("Kora, approve once");
        host.Store.Snapshot.Grants.Should().BeEmpty();
        host.Store.Snapshot.Questions.Single().Status.Should().Be(QuestionStatus.Pending);
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("approve once")]
    public async Task VoiceRequiresActivation(string command)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = (await host.RunAsync(() => host.Authorization.PresentAsync(host.Request, CancellationToken.None))).Question!;
        f.ViewModel.BindSpokenToolApprovals(() => [ApprovalTarget(host, question)]);
        await f.RaiseActivatedTranscriptAsync(command, 1);
        host.Store.Snapshot.Grants.Should().BeEmpty();
        host.Store.Snapshot.Questions.Single().Status.Should().Be(QuestionStatus.Pending);
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("Kora, approve once", SpokenApprovalReply.Operation.Once)]
    [InlineData("Kora, approve for session", SpokenApprovalReply.Operation.Session)]
    [InlineData("Kora, approve always", SpokenApprovalReply.Operation.Always)]
    [InlineData("Kora, deny", SpokenApprovalReply.Operation.Deny)]
    public async Task ActivatedVoiceReadsBackBeforeCommittingTheExactAnswer(string command, SpokenApprovalReply.Operation decision)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = (await host.RunAsync(() => host.Authorization.PresentAsync(host.Request, CancellationToken.None))).Question!;
        var answered = false;
        var original = ApprovalTarget(host, question);
        f.ViewModel.BindSpokenToolApprovals(() => [original with
        {
            AnswerAsync = async (reply, channel, admitted) =>
            {
                f.TextToSpeech.SpokenText.Should().Contain(question.Spec.Text).And.Contain(question.Proposal!.Binding.ActionId);
                f.TextToSpeech.IsSpeaking.Should().BeFalse();
                reply.Decision.Should().Be(decision);
                answered = true;
                return await original.AnswerAsync(reply, channel, admitted);
            },
        }]);
        await f.RaiseActivatedTranscriptAsync(command, 1);
        answered.Should().BeTrue();
        host.Store.Snapshot.Questions.Single().AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task TargetWithdrawalDuringReadbackDoesNotAnswerOrRetarget()
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = (await host.RunAsync(() => host.Authorization.PresentAsync(host.Request, CancellationToken.None))).Question!;
        var current = true;
        f.ViewModel.BindSpokenToolApprovals(() => [ApprovalTarget(host, question, () => current)]);
        var speech = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.TextToSpeech.SpeakStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        f.TextToSpeech.BeforeSpeak = () => f.TextToSpeech.SpeakGate = speech;
        var reply = f.RaiseActivatedTranscriptAsync("Kora, approve once", 1);
        try
        {
            await f.TextToSpeech.SpeakStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            f.TextToSpeech.SpokenText.Should().Contain(question.Spec.Text);
            current = false;
        }
        finally
        {
            speech.TrySetResult();
            await reply;
        }
        host.Store.Snapshot.Grants.Should().BeEmpty();
        host.Store.Snapshot.Questions.Single().Status.Should().Be(QuestionStatus.Pending);
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("unbound")]
    [InlineData("closed")]
    [InlineData("native-only")]
    public async Task UnboundClosedAndNativeOnlyTargetsCannotConsumeAnAnswer(string boundary)
    {
        var f = new Fixture();
        using var host = new InteractionFixture();
        var question = (await host.RunAsync(() => host.Authorization.PresentAsync(host.Request, CancellationToken.None))).Question!;
        if (boundary is "native-only")
        {
            question = question with { Spec = new("Native disclosure", QuestionKind.SingleChoice,
                [new("once", "Once")], purpose: "authorization", sourceId: "mcp-local-result-continuation") };
        }

        if (boundary is not "unbound")
        { f.ViewModel.BindSpokenToolApprovals(() => [ApprovalTarget(host, question, () => boundary is not "closed")]); }
        await f.RunAsync("approve once");
        f.ViewModel.Transcript.Should().Contain("refused");
        host.Store.Snapshot.Grants.Should().BeEmpty();
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("Kora, approve once")]
    [InlineData("Kora, approve for session")]
    [InlineData("Kora, deny")]
    public async Task ModelClarificationQuestionsCannotConsumeSpokenApprovalCommands(string command)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = await host.QuestionAsync(new("Choose the exact clarification answer", QuestionKind.SingleChoice,
            [new("once", "Once")], purpose: "conversation-clarification", sourceId: "model-question"));
        f.ViewModel.BindSpokenToolApprovals(() => [ApprovalTarget(host, question, static () => true)]);

        await f.RaiseActivatedTranscriptAsync(command, 1);

        host.Store.Snapshot.Questions.Should().ContainSingle().Which.Should().Be(question);
        host.Store.Snapshot.Grants.Should().BeEmpty();
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("web", "Kora, approve once")]
    [InlineData("web", "Kora, approve for session")]
    [InlineData("web", "Kora, deny")]
    [InlineData("https", "Kora, approve once")]
    [InlineData("https", "Kora, approve for session")]
    [InlineData("https", "Kora, approve always")]
    [InlineData("https", "Kora, deny")]
    [InlineData("stdio", "Kora, approve once")]
    [InlineData("web", "Kora, approve always")]
    [InlineData("continuation", "Kora, approve once")]
    [InlineData("continuation", "Kora, deny")]
    [InlineData("selected-continuation", "Kora, approve once")]
    [InlineData("selected-continuation", "Kora, deny")]
    [InlineData("selected-mcp", "Kora, approve always")]
    [InlineData("connection", "Kora, approve once")]
    [InlineData("connection", "Kora, deny")]
    [InlineData("selection", "Kora, approve for session")]
    [InlineData("selection", "Kora, approve always")]
    [InlineData("selection", "Kora, deny")]
    [InlineData("capability", "Kora, approve once")]
    [InlineData("capability", "Kora, approve for session")]
    [InlineData("capability", "Kora, approve always")]
    [InlineData("capability", "Kora, deny")]
    [InlineData("content", "Kora, approve once")]
    [InlineData("content", "Kora, deny")]
    [InlineData("selected-content", "Kora, approve once")]
    public async Task WebAndMcpAnswersFollowExactDestinationPlayback(string source, string command)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var continuation = source is "continuation" or "selected-continuation" or "content" or "selected-content";
        var review = continuation ? SpokenApprovalReadbackTests.Continuation()
            : SpokenApprovalReadbackTests.Mcp(source is "stdio");
        if (source is "capability" or "content" or "selected-content")
        { review = SpokenApprovalReadbackTests.CapabilityReview(stage: continuation
            ? Kora.Application.Mcp.McpReviewStage.ResultContinuation : Kora.Application.Mcp.McpReviewStage.Invocation); }
        if (source is "selected-continuation" or "selected-mcp" or "selected-content")
        { review = SpokenApprovalReadbackTests.ForSelectedProvider(host, review); }
        if (source is "connection" or "selection")
        { review = review with { Stage = source is "connection" ? Kora.Application.Mcp.McpReviewStage.Connection
            : Kora.Application.Mcp.McpReviewStage.ToolSelection, Arguments = null }; }
        var question = source is "web" ? await SpokenApprovalReadbackTests.PresentPage(host)
            : await SpokenApprovalReadbackTests.PresentMcp(host, review);
        HostInteractionLifetime.IsUntilAnswered(question.ExpiresAt).Should().BeTrue();
        host.Time.Now = host.Time.Now.AddHours(1);
        var readback = source is "web" ? SpokenApprovalReadback.ForWebPage(question, SpokenApprovalReadbackTests.PageAddress)
            : continuation ? SpokenApprovalReadback.ForResultContinuation(question, review)!
            : SpokenApprovalReadback.ForMcpCapability(question, review) ?? SpokenApprovalReadback.ForMcpToolCall(question, review)!;
        var target = ApprovalTarget(host, question);
        f.ViewModel.BindSpokenToolApprovals(() => [target with
        {
            Readback = readback,
            AnswerAsync = async (reply, channel, admitted) =>
            {
                f.TextToSpeech.SpokenText.Should().Contain(readback.Text);
                f.TextToSpeech.IsSpeaking.Should().BeFalse();
                return await target.AnswerAsync(reply, channel, admitted);
            },
        }]);
        await f.RaiseActivatedTranscriptAsync(command, 1);
        host.Store.Snapshot.Questions.Single().AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
        host.Store.Snapshot.Questions.Single().Status.Should().Be(command.EndsWith("deny", StringComparison.Ordinal)
            ? QuestionStatus.Cancelled : QuestionStatus.Answered);
        if (review.Arguments is not null) { f.TextToSpeech.SpokenText.Should().NotContain(review.Arguments); }
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task CapabilityAndContentReadbackRefusalOrStalenessLeavesTheCardClickable(bool content, bool stale)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var review = SpokenApprovalReadbackTests.CapabilityReview(stage: content
            ? Kora.Application.Mcp.McpReviewStage.ResultContinuation : Kora.Application.Mcp.McpReviewStage.Invocation);
        var question = await SpokenApprovalReadbackTests.PresentMcp(host, review);
        var readback = content ? SpokenApprovalReadback.ForResultContinuation(question, review)
            : SpokenApprovalReadback.ForMcpCapability(question, review);
        var current = true;
        f.ViewModel.BindSpokenToolApprovals(() => [ApprovalTarget(host, question, () => current) with { Readback = readback }]);
        if (stale) { f.TextToSpeech.BeforeSpeak = () => current = false; }
        else { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        await f.RaiseActivatedTranscriptAsync("Kora, approve once", 1);
        host.Store.Snapshot.Grants.Should().BeEmpty();
        host.Store.Snapshot.Questions.Single().Should().Be(question);
        (await host.RunAsync(() => host.Authorization.ApproveAsync(question.Key, new(["once"]),
            RequestOrigin.LocalUi, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Approved);
        f.ClipboardReader.Calls.Should().Be(0);
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData(Kora.Application.Mcp.McpReviewStage.Connection, false)]
    [InlineData(Kora.Application.Mcp.McpReviewStage.ToolSelection, false)]
    [InlineData(Kora.Application.Mcp.McpReviewStage.Connection, true)]
    [InlineData(Kora.Application.Mcp.McpReviewStage.ToolSelection, true)]
    public async Task PreparationReadbackRefusalOrWithdrawalDuringPlaybackKeepsNativeApprovalAvailable(
        Kora.Application.Mcp.McpReviewStage stage, bool withdraw)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var review = SpokenApprovalReadbackTests.Mcp(false) with { Stage = stage, Arguments = null };
        var question = await SpokenApprovalReadbackTests.PresentMcp(host, review);
        var current = true;
        var readback = SpokenApprovalReadback.ForMcpToolCall(question, review)!;
        f.ViewModel.BindSpokenToolApprovals(() => [ApprovalTarget(host, question, () => current) with { Readback = readback }]);
        if (withdraw) { f.TextToSpeech.BeforeSpeak = () => current = false; }
        else { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        await f.RaiseActivatedTranscriptAsync("Kora, approve once", 1);
        host.Store.Snapshot.Grants.Should().BeEmpty();
        host.Store.Snapshot.Questions.Single().Should().Be(question);
        (await host.RunAsync(() => host.Authorization.ApproveAsync(question.Key, new(["once"]),
            RequestOrigin.LocalUi, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Approved);
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("stale")]
    [InlineData("output-disabled")]
    [InlineData("missing", true)]
    [InlineData("stale", true)]
    [InlineData("output-disabled", true)]
    [InlineData("missing", true, true)]
    [InlineData("stale", true, true)]
    [InlineData("output-disabled", true, true)]
    public async Task WebReadbackUnavailableLeavesTheCardPendingAndClickable(string boundary, bool continuation = false,
        bool selectedProvider = false)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var review = SpokenApprovalReadbackTests.Continuation();
        if (selectedProvider) { review = SpokenApprovalReadbackTests.ForSelectedProvider(host, review); }
        var question = continuation ? await SpokenApprovalReadbackTests.PresentMcp(host, review)
            : await SpokenApprovalReadbackTests.PresentPage(host);
        var readback = continuation ? SpokenApprovalReadback.ForResultContinuation(question, review)!
            : SpokenApprovalReadback.ForWebPage(question, SpokenApprovalReadbackTests.PageAddress);
        if (boundary is "output-disabled") { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        f.ViewModel.BindSpokenToolApprovals(() => [ApprovalTarget(host,
            boundary is "stale" ? question with { Key = question.Key.Next() } : question) with
            { Readback = boundary is "missing" ? null : readback }]);
        await f.RaiseActivatedTranscriptAsync("Kora, approve once", 1);
        f.ViewModel.Transcript.Should().Contain("refused");
        host.Store.Snapshot.Grants.Should().BeEmpty();
        host.Store.Snapshot.Questions.Single().Should().Be(question);
        (await host.RunAsync(() => host.Authorization.ApproveAsync(question.Key, new(["once"]),
            RequestOrigin.LocalUi, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Approved);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task SpokenAlwaysCannotWidenAOnceOnlyContinuationCard()
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var review = SpokenApprovalReadbackTests.Continuation();
        var question = await SpokenApprovalReadbackTests.PresentMcp(host, review);
        f.ViewModel.BindSpokenToolApprovals(() => [ApprovalTarget(host, question) with
            { Readback = SpokenApprovalReadback.ForResultContinuation(question, review) }]);
        await f.RaiseActivatedTranscriptAsync("Kora, approve always", 1);
        host.Store.Snapshot.Grants.Should().BeEmpty();
        host.Store.Snapshot.Questions.Single().Should().Be(question);
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("admission")]
    [InlineData("target")]
    [InlineData("denied")]
    [InlineData("foreign")]
    public async Task ReviewWithdrawalOrMismatchCannotApproveAnyCard(string boundary)
    {
        var f = new Fixture();
        using var host = new InteractionFixture();
        var question = (await host.RunAsync(() => host.Authorization.PresentAsync(host.Request, CancellationToken.None))).Question!;
        var current = true;
        var target = ApprovalTarget(host, question, () => current) with
        {
            ReviewAsync = (_, _) =>
            {
                if (boundary is "admission") { f.ViewModel.BindSpokenToolApprovals(static () => []); }
                if (boundary is "target") { current = false; }
                return Task.FromResult(new HostInteractionDecision(
                    boundary is "denied" ? HostInteractionOutcome.Denied : HostInteractionOutcome.Presented,
                    "synthetic-review", boundary is "foreign" ? question with { Key = question.Key.Next() } : question));
            },
        };
        f.ViewModel.BindSpokenToolApprovals(() => [target]);
        await f.RunAsync("approve once");
        host.Store.Snapshot.Grants.Should().BeEmpty();
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("admission")]
    [InlineData("target")]
    public async Task AdmissionOrTargetWithdrawalWhenReviewIsDisplayedPreventsCommit(string boundary)
    {
        var f = new Fixture();
        using var host = new InteractionFixture();
        var question = (await host.RunAsync(() => host.Authorization.PresentAsync(host.Request, CancellationToken.None))).Question!;
        var current = true;
        f.ViewModel.BindSpokenToolApprovals(() => [ApprovalTarget(host, question, () => current)]);
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (!string.Equals(args.PropertyName, nameof(f.ViewModel.Transcript), StringComparison.Ordinal)
                || !f.ViewModel.Transcript.StartsWith(question.Spec.Text, StringComparison.Ordinal)) { return; }
            if (boundary is "target") { current = false; }
            else { f.ViewModel.BindSpokenToolApprovals(static () => []); }
        };
        await f.RunAsync("approve once");
        host.Store.Snapshot.Grants.Should().BeEmpty();
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task CommitRefusalIsNotPresentedAsSuccessfulApproval()
    {
        var f = new Fixture();
        using var host = new InteractionFixture();
        var question = (await host.RunAsync(() => host.Authorization.PresentAsync(host.Request, CancellationToken.None))).Question!;
        f.ViewModel.BindSpokenToolApprovals(() => [ApprovalTarget(host, question) with
        {
            AnswerAsync = (_, _, _) => Task.FromResult(new HostInteractionDecision(HostInteractionOutcome.Denied, "synthetic-denial")),
        }]);
        await f.RunAsync("approve once");
        f.ViewModel.Transcript.Should().Contain("refused");
        host.Store.Snapshot.Grants.Should().BeEmpty();
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("invalid-operation")]
    [InlineData("io")]
    [InlineData("access")]
    [InlineData("cancelled")]
    [InlineData("argument")]
    public async Task CaptureFailuresAreExplicitAndNeverCreateAuthority(string failure)
    {
        var f = new Fixture();
        f.ViewModel.BindSpokenToolApprovals(() => throw (failure switch
        {
            "invalid-operation" => new InvalidOperationException("Synthetic owner unavailable"),
            "io" => new IOException("Synthetic storage unavailable"),
            "access" => new UnauthorizedAccessException("Synthetic access withdrawn"),
            "cancelled" => new OperationCanceledException("Synthetic source retired"),
            _ => new ArgumentException("Synthetic invalid target"),
        }));
        await f.RunAsync("approve once");
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.Dispose();
    }
}
