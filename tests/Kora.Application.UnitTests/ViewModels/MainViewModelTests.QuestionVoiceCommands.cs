using AwesomeAssertions;
using Kora.Application.Interaction;
using Kora.Application.UnitTests.Interaction;
using Kora.Application.ViewModels;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("detail")]
    public async Task McpFormSubmissionReadsPresentValuesAndOmittedOptionalFieldsWithoutCreatingApproval(string? optional)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var spec = new QuestionSpec("MCP input, not approval", QuestionKind.Form, [], sourceId: "mcp-tool-arguments",
            fields: [new("field-0", "Query", QuestionKind.Text, [], 40, 100),
                new("field-1", "Context", QuestionKind.Text, [], 40, 100, required: false)]);
        var question = await host.QuestionAsync(spec);
        var fields = new List<QuestionFieldAnswer> { new("field-0", "reference") };
        if (optional is not null) { fields.Add(new("field-1", optional)); }
        var answer = new QuestionAnswer([], fields: fields);
        f.ViewModel.BindQuestionVoiceCommands(() => [QuestionCommandTarget(host, question) with
        {
            FormAnswer = answer,
            SubmitFormAsync = (channel, admitted) =>
            {
                channel.Should().Be(RequestOrigin.ActivatedVoice);
                f.TextToSpeech.SpokenText.Should().Contain("Query: reference.")
                    .And.Contain(optional is "detail" ? "Context: detail." : "Context: omitted.");
                return host.RunAsync(() => host.Questions.SubmitReplyAsync(question.Key, question.SessionGeneration,
                    answer, admitted, CancellationToken.None));
            },
        }]);
        await f.RaiseActivatedTranscriptAsync("Kora, submit answer", 1);
        var stored = host.Store.Snapshot.Questions.Single();
        stored.Status.Should().Be(QuestionStatus.Answered);
        stored.Draft!.Fields.Should().HaveCount(optional is "detail" ? 2 : 1);
        stored.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
        host.Store.Snapshot.Grants.Should().BeEmpty();
        f.ViewModel.Dispose();
    }

    private static QuestionSpec SubmitFormSpec() => new("Describe the answer", QuestionKind.Form, [],
        purpose: Kora.Core.Dependencies.LocalModelQuestionPolicy.Purpose,
        sourceId: Kora.Core.Dependencies.LocalModelQuestionPolicy.SourceId,
        fields: [new("audience", "Audience", QuestionKind.Text, [], maximumTextLength: 40, maximumTextUtf8Bytes: 100),
            new("style", "Style", QuestionKind.SingleChoice, [new("compact", "Compact"), new("detailed", "Detailed")])]);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SubmitAnswerReadsEveryFieldValueBeforeCommittingTheExactCapturedForm(bool voice)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = await host.QuestionAsync(SubmitFormSpec());
        var answer = new QuestionAnswer([], fields: [new("style", Choice: "detailed"), new("audience", "Readers")]);
        f.ViewModel.BindQuestionVoiceCommands(() => [QuestionCommandTarget(host, question) with
        {
            FormAnswer = answer,
            SubmitFormAsync = (channel, admitted) =>
            {
                f.TextToSpeech.SpokenText.Should().EndWith("Audience: Readers. Style: Detailed. Submit this complete answer.");
                f.TextToSpeech.IsSpeaking.Should().BeFalse();
                return host.RunAsync(() => channel == RequestOrigin.ActivatedVoice
                    ? host.Questions.SubmitReplyAsync(question.Key, question.SessionGeneration, answer, admitted, CancellationToken.None)
                    : host.Questions.SubmitNativeReplyAsync(question.Key, question.SessionGeneration, answer, admitted, CancellationToken.None));
            },
        }]);
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, submit answer", 1); }
        else { await f.RunAsync("submit answer"); }
        var stored = host.Store.Snapshot.Questions.Single();
        stored.Status.Should().Be(QuestionStatus.Answered);
        stored.AnswerChannel.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        stored.Draft!.Fields.Should().Equal(new QuestionFieldAnswer("audience", "Readers"), new("style", Choice: "detailed"));
        f.ViewModel.Transcript.Should().Contain("submitted");
        host.Store.Snapshot.Grants.Should().BeEmpty();
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("non-form")]
    [InlineData("source")]
    [InlineData("missing-answer")]
    [InlineData("missing-submit")]
    [InlineData("partial")]
    [InlineData("denied")]
    [InlineData("output")]
    [InlineData("call")]
    [InlineData("stale")]
    public async Task SubmitAnswerRefusesUnsupportedIncompleteUnspokenOrChangedForms(string boundary)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var spec = SubmitFormSpec();
        if (boundary is "non-form") { spec = InteractionFixture.Choice(); }
        if (boundary is "source")
        { spec = new(spec.Text, QuestionKind.Form, [], fields: spec.Fields); }
        var question = await host.QuestionAsync(spec);
        var current = true;
        var submitted = false;
        var target = QuestionCommandTarget(host, question, () => current) with
        {
            FormAnswer = boundary is "missing-answer" ? null : new([], fields: boundary is "partial"
                ? [new("audience", "Readers")] : [new("audience", "Readers"), new("style", Choice: "detailed")]),
            SubmitFormAsync = boundary is "missing-submit" ? null : (_, _) =>
            {
                submitted = true;
                return Task.FromResult(new HostInteractionDecision(HostInteractionOutcome.Denied, "synthetic-denial"));
            },
        };
        f.ViewModel.BindQuestionVoiceCommands(() => [target]);
        if (boundary is "output") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(Kora.Core.Communication.CallState.Active); }
        if (boundary is "stale") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        await f.RaiseActivatedTranscriptAsync("Kora, submit answer", 1);
        submitted.Should().Be(boundary is "denied");
        f.ViewModel.Transcript.Should().Contain("refused");
        host.Store.Snapshot.Questions.Single().Should().Be(question);
        f.ViewModel.Dispose();
    }

    private static MainViewModel.QuestionVoiceCommandTarget QuestionCommandTarget(
        InteractionFixture host, HostQuestionRecord question, Func<bool>? current = null) =>
        new(question, current ?? (static () => true),
            admitted => host.RunAsync(() => host.Questions.ReviewReplyAsync(question.Key, question.SessionGeneration,
                admitted, CancellationToken.None)),
            _ => Task.FromResult(true),
            (channel, admitted) => host.RunAsync(() => host.Questions.CancelAsync(question, channel, admitted, CancellationToken.None)));

    [Theory]
    [InlineData("answer question", false)]
    [InlineData("hear then answer", false)]
    [InlineData("cancel question", false)]
    [InlineData("Kora, answer question", true)]
    [InlineData("Kora, hear then answer", true)]
    [InlineData("Kora, cancel question", true)]
    public async Task ExactQuestionCommandReadsBackThenOpensOrCancelsOnlyItsCapturedTarget(string input, bool voice)
    {
        var f = voice || input is "hear then answer" ? await ReplyHostAsync() : new Fixture();
        using var host = new InteractionFixture();
        var question = await host.QuestionAsync();
        var opened = false;
        f.ViewModel.BindQuestionVoiceCommands(() => [QuestionCommandTarget(host, question) with
        {
            OpenReplyAsync = admitted =>
            {
                admitted().Should().BeTrue();
                if (voice || input is "hear then answer")
                { f.TextToSpeech.SpokenText.Should().Contain(question.Spec.Text).And.Contain("Option 1: First."); }
                f.TextToSpeech.IsSpeaking.Should().BeFalse();
                opened = true;
                return Task.FromResult(true);
            },
        }]);
        if (voice) { await f.RaiseActivatedTranscriptAsync(input, 1); }
        else { await f.RunAsync(input); }
        opened.Should().Be(!input.EndsWith("cancel question", StringComparison.Ordinal));
        var stored = host.Store.Snapshot.Questions.Single();
        stored.Status.Should().Be(opened ? QuestionStatus.Pending : QuestionStatus.Cancelled);
        if (!opened) { stored.AnswerChannel.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi); }
        host.Store.Snapshot.Grants.Should().BeEmpty();
        f.Session.LockCalls.Should().Be(0);
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("unbound")]
    [InlineData("none")]
    [InlineData("ambiguous")]
    [InlineData("closed")]
    [InlineData("approval")]
    [InlineData("form")]
    [InlineData("syntax")]
    public async Task MissingAmbiguousOrUnsupportedQuestionNeverOpensOrCancels(string boundary)
    {
        var f = new Fixture();
        using var host = new InteractionFixture();
        var question = boundary is "approval"
            ? (await host.RunAsync(() => host.Authorization.PresentAsync(host.Request, CancellationToken.None))).Question!
            : await host.QuestionAsync();
        if (boundary is "form")
        { question = question with { Spec = new("Form", QuestionKind.Form, [],
            fields: [new QuestionField("name", "Name", QuestionKind.Text, [], maximumTextLength: 16, maximumTextUtf8Bytes: 64)]) }; }
        var called = false;
        var target = QuestionCommandTarget(host, question, () => boundary is not "closed") with
        {
            OpenReplyAsync = _ => { called = true; return Task.FromResult(true); },
            CancelAsync = (_, _) => { called = true; throw new InvalidOperationException("No cancellation allowed"); },
        };
        if (boundary is not "unbound")
        { f.ViewModel.BindQuestionVoiceCommands(() => Enumerable.Repeat(target, boundary is "none" ? 0 : boundary is "ambiguous" ? 2 : 1).ToArray()); }
        await f.RunAsync(boundary is "syntax" ? "answer question extra" : "answer question");
        called.Should().BeFalse();
        host.Store.Snapshot.Questions.Single().Status.Should().Be(QuestionStatus.Pending);
        f.ViewModel.Transcript.Should().Contain(boundary is "form" ? "unavailable" : "refused");
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("activation")]
    [InlineData("output")]
    [InlineData("call")]
    [InlineData("owner")]
    public async Task QuestionVoiceCommandPreservesNameOutputCallAndOwnershipPolicies(string boundary)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = await host.QuestionAsync();
        f.ViewModel.BindQuestionVoiceCommands(() => [QuestionCommandTarget(host, question)]);
        if (boundary is "output") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(Kora.Core.Communication.CallState.Active); }
        if (boundary is "owner") { f.ViewModel.BindVoiceOwnershipGate(static () => false); }
        await f.RaiseActivatedTranscriptAsync(boundary is "activation" ? "cancel question" : "Kora, cancel question", 1);
        host.Store.Snapshot.Questions.Single().Should().Be(question);
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("target")]
    [InlineData("binding")]
    public async Task QuestionReplacementDuringReadbackNeverOpensOrCancelsTheReplacement(string boundary)
    {
        var f = await ReplyHostAsync();
        using var host = new InteractionFixture();
        var question = await host.QuestionAsync();
        var current = true;
        f.ViewModel.BindQuestionVoiceCommands(() => [QuestionCommandTarget(host, question, () => current)]);
        var playback = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.TextToSpeech.SpeakStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        f.TextToSpeech.BeforeSpeak = () => f.TextToSpeech.SpeakGate = playback;
        var command = f.RaiseActivatedTranscriptAsync("Kora, cancel question", 1);
        try
        {
            await f.TextToSpeech.SpeakStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
            if (boundary is "target") { current = false; }
            else { f.ViewModel.BindQuestionVoiceCommands(static () => []); }
        }
        finally { playback.TrySetResult(); await command; }
        host.Store.Snapshot.Questions.Single().Should().Be(question);
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("target")]
    [InlineData("binding")]
    public async Task QuestionCommandRevalidatesAfterReviewAndBeforeTheFinalOperation(string boundary)
    {
        var f = new Fixture();
        using var host = new InteractionFixture();
        var question = await host.QuestionAsync();
        var observations = 0;
        var opened = false;
        var target = QuestionCommandTarget(host, question, () =>
        {
            observations++;
            if (boundary is "binding" && observations == 2) { f.ViewModel.BindQuestionVoiceCommands(static () => []); }
            return observations < 3;
        }) with
        {
            OpenReplyAsync = _ => { opened = true; return Task.FromResult(true); },
        };
        f.ViewModel.BindQuestionVoiceCommands(() => [target]);
        await f.RunAsync("answer question");
        opened.Should().BeFalse();
        f.ViewModel.Transcript.Should().Contain("refused");
        host.Store.Snapshot.Questions.Single().Should().Be(question);
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("review-denied")]
    [InlineData("review-mismatch")]
    [InlineData("review-target")]
    [InlineData("review-binding")]
    [InlineData("open-denied")]
    [InlineData("cancel-denied")]
    public async Task ExactQuestionRefusalsNeverReportSuccessfulCompletion(string boundary)
    {
        var f = new Fixture();
        using var host = new InteractionFixture();
        var question = await host.QuestionAsync();
        var current = true;
        var original = QuestionCommandTarget(host, question, () => current);
        f.ViewModel.BindQuestionVoiceCommands(() => [original with
        {
            ReviewAsync = async admitted =>
            {
                var result = await original.ReviewAsync(admitted);
                if (boundary is "review-denied") { return new(HostInteractionOutcome.Denied, "synthetic-denial"); }
                if (boundary is "review-mismatch") { return result with { Question = question with { SessionGeneration = new(2) } }; }
                if (boundary is "review-target") { current = false; }
                if (boundary is "review-binding") { f.ViewModel.BindQuestionVoiceCommands(static () => []); }
                return result;
            },
            OpenReplyAsync = _ => Task.FromResult(false),
            CancelAsync = (_, _) => Task.FromResult(new HostInteractionDecision(HostInteractionOutcome.Denied, "synthetic-denial")),
        }]);
        await f.RunAsync(boundary is "cancel-denied" ? "cancel question" : "answer question");
        f.ViewModel.Transcript.Should().Contain("refused");
        host.Store.Snapshot.Questions.Single().Should().Be(question);
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("invalid-operation")]
    [InlineData("io")]
    [InlineData("access")]
    [InlineData("cancelled")]
    [InlineData("argument")]
    public async Task QuestionCommandFailuresAreVisibleAndDoNotFallThroughToAnotherOperation(string failure)
    {
        var f = new Fixture();
        f.ViewModel.BindQuestionVoiceCommands(() => throw (failure switch
        {
            "invalid-operation" => new InvalidOperationException("Synthetic unavailable owner"),
            "io" => new IOException("Synthetic unavailable storage"),
            "access" => new UnauthorizedAccessException("Synthetic withdrawn access"),
            "cancelled" => new OperationCanceledException("Synthetic cancelled request"),
            _ => new ArgumentException("Synthetic invalid question"),
        }));
        await f.RunAsync("answer question");
        f.ViewModel.Transcript.Should().Contain("refused");
        f.Session.LockCalls.Should().Be(0);
        f.ViewModel.Dispose();
    }
}
