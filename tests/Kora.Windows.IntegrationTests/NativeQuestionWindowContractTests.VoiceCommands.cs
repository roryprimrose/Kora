using AwesomeAssertions;
using Kora.Application;
using Kora.Application.Interaction;
using Kora.Application.Hosting;
using Kora.Application.Voice;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Windows.Audio;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class NativeQuestionWindowContractTests
{
    [Theory]
    [InlineData("live")]
    [InlineData("edit")]
    [InlineData("edit-back")]
    [InlineData("hidden")]
    [InlineData("competing")]
    [InlineData("admission")]
    [InlineData("commit-admission")]
    [InlineData("expiry")]
    public async Task FormCommandBindsTheExactDraftRevisionAndCommitsOnlyTheUnchangedVoiceAnswer(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            var spec = Kora.Core.Dependencies.LocalModelQuestionPolicy.CreateSpec(NativeForm());
            var question = (await fixture.RunAsync(() => fixture.Questions.CreateAsync(fixture.Request, spec,
                fixture.Time.Now.AddMinutes(1), fixture.Token))).Question!;
            var model = new NativeQuestionViewModel(question, fixture.Questions, fixture.Authorization,
                new(fixture.Store, fixture.Time), static () => true, fixture.Time, NullLogger<NativeQuestionViewModel>.Instance);
            var visible = true;
            model.BindVisibleVoicePresenter(() => visible);
            var answer = new QuestionAnswer([], fields: [new("field-0", "Readers"), new("field-1", Choice: "option-1")]);
            model.Edit(answer);
            var target = model.CaptureQuestionVoiceCommand(static () => true)!;
            target.FormAnswer.Should().BeSameAs(answer);
            (await target.ReviewAsync(static () => true)).Outcome.Should().Be(HostInteractionOutcome.Presented);
            if (boundary is "edit" or "edit-back") { model.EditField(new("field-0", "Changed")); }
            if (boundary is "edit-back") { model.Edit(answer); }
            if (boundary is "hidden") { visible = false; }
            if (boundary is "competing") { model.BindVisibleVoicePresenter(static () => true); }
            if (boundary is "expiry") { fixture.Time.Now = question.ExpiresAt; }
            var observations = 0;
            var result = await target.SubmitFormAsync!(RequestOrigin.ActivatedVoice, () =>
                boundary is not "admission" && (boundary is not "commit-admission" || ++observations < 2));
            result.Outcome.Should().Be(boundary is "live" ? HostInteractionOutcome.Answered : HostInteractionOutcome.Denied);
            var stored = (await fixture.Store.ReadQuestionsAsync(question.Key.Request.SessionId, fixture.Token)).Single();
            stored.Status.Should().Be(boundary is "live" ? QuestionStatus.Answered : QuestionStatus.Pending);
            if (boundary is "live")
            {
                stored.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
                stored.Draft!.Fields.Should().Equal(answer.Fields);
                model.Completion.IsCompletedSuccessfully.Should().BeTrue();
                (await target.SubmitFormAsync!(RequestOrigin.ActivatedVoice, static () => true)).Outcome
                    .Should().Be(HostInteractionOutcome.Denied);
            }
            else { stored.Draft.Should().BeNull(); }
            fixture.Count("scoped_grants").Should().Be(0);
        });
    }

    [Fact]
    public async Task CapturedQuestionCommandOpensTheExistingReplyServiceAndCommitsOnlyThatVoiceAnswer()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            var model = await CreateModelAsync(fixture, static () => true);
            using var privacy = new ActivatedVoiceRecognitionTests.FakePrivacy();
            var factory = new ActivatedVoiceRecognitionTests.FakeFactory();
            var native = new ActivatedVoiceRecognitionTests.FakeCapture();
            factory.OpenResult.SetResult(native);
            await using var capture = new WindowsVoiceRecognitionService(NullLogger<WindowsVoiceRecognitionService>.Instance,
                privacy, factory, VoiceCaptureLimits.Default);
            await using var replies = new HostQuestionVoiceReplyService(fixture.Questions, capture, fixture.Time,
                new ReplyUiDispatcher(), () => new QuestionVoiceAdmission(new("mic", "Synthetic"), 1, 1, 1),
                (_, _, _) => throw new InvalidOperationException("Command readback has already completed."),
                NullLogger<HostQuestionVoiceReplyService>.Instance);
            model.BindVoiceReplies(replies, static () => true);
            model.BindVisibleVoicePresenter(static () => true);
            var target = model.CaptureQuestionVoiceCommand(static () => true)!;
            (await target.ReviewAsync(static () => true)).Outcome.Should().Be(HostInteractionOutcome.Presented);
            (await target.OpenReplyAsync(static () => true)).Should().BeTrue();
            native.Transcript("Show local version");
            var result = await model.Completion.WaitAsync(fixture.Token);
            await replies.Quiescence;
            result.Outcome.Should().Be(HostInteractionOutcome.Answered);
            result.Question!.Key.Should().Be(target.Question.Key.Next());
            result.Question.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
            result.Question.Key.Request.Should().Be(target.Question.Key.Request);
            factory.OpenCount.Should().Be(1);
        });
    }

    [Theory]
    [InlineData("live")]
    [InlineData("hidden")]
    [InlineData("competing")]
    [InlineData("draft")]
    [InlineData("admission")]
    public async Task QuestionCancellationUsesTheExactVisibleRecordAndVoiceChannel(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            var model = await CreateModelAsync(fixture, static () => true);
            var visible = true;
            model.BindVisibleVoicePresenter(() => visible);
            var target = model.CaptureQuestionVoiceCommand(static () => true)!;
            if (boundary is "hidden") { visible = false; }
            if (boundary is "competing") { model.BindVisibleVoicePresenter(static () => true); }
            if (boundary is "draft") { model.Edit(new(["show"])); }
            var result = await target.CancelAsync(RequestOrigin.ActivatedVoice, () => boundary is not "admission");
            result.Outcome.Should().Be(boundary is "live" ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Denied);
            var stored = (await fixture.Store.ReadQuestionsAsync(target.Question.Key.Request.SessionId, fixture.Token)).Single();
            stored.Status.Should().Be(boundary is "live" ? QuestionStatus.Cancelled : QuestionStatus.Pending);
            if (boundary is "live")
            {
                stored.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
                stored.Key.Request.Should().Be(target.Question.Key.Request);
            }
            else { model.Completion.IsCompleted.Should().BeFalse(); }
        });
    }

    [Fact]
    public async Task SpokenCancelOfVersionWaitUsesTheExistingAtomicTaskCancellationWithoutDispatch()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            using var host = new NativeQuestionHost(fixture.Store, fixture.Time, NullLogger<NativeQuestionViewModel>.Instance);
            host.BindGate(static () => true);
            host.BindAdmissionRevision(static () => 1);
            host.BindPrivateRevision(static () => 1);
            host.BindWorkspace(WindowsSqliteSessionWorkspaceTests.Service(fixture, new()));
            var shown = new TaskCompletionSource<NativeQuestionViewModel>(TaskCreationOptions.RunContinuationsAsynchronously);
            var query = new DurableVersionQuery(new(fixture.Tasks), new Kora.Application.Auditing.LoggerSecurityAuditLog(
                NullLogger<Kora.Application.Auditing.LoggerSecurityAuditLog>.Instance), NullLogger<DurableVersionQuery>.Instance);
            var dispatched = false;
            var run = query.RunAsync(RequestOrigin.LocalUi, () =>
            {
                dispatched = true;
                return Task.CompletedTask;
            }, fixture.Token, _ => host.AskVersionAsync(model =>
            {
                model.BindVisibleVoicePresenter(static () => true);
                shown.SetResult(model);
                return Task.CompletedTask;
            }, fixture.Token));
            await shown.Task.WaitAsync(fixture.Token);
            var target = host.CaptureQuestionVoiceCommands().Should().ContainSingle().Subject;
            var result = await target.CancelAsync(RequestOrigin.ActivatedVoice, static () => true);
            result.Outcome.Should().Be(HostInteractionOutcome.Cancelled);
            (await run.WaitAsync(fixture.Token)).State.Should().Be(HostTaskState.Cancelled);
            dispatched.Should().BeFalse();
            host.CaptureQuestionVoiceCommands().Should().BeEmpty();
        });
    }
}
