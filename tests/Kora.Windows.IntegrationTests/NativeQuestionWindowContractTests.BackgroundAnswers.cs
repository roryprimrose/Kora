using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Interaction;
using Kora.Application.Voice;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Voice;
using Kora.NativeUxFixture;
using Kora.Windows.Audio;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class NativeQuestionWindowContractTests
{
    [Theory]
    [InlineData("approval")]
    [InlineData("session")]
    [InlineData("deny")]
    [InlineData("question")]
    [InlineData("deferred")]
    [InlineData("privacy")]
    [InlineData("expiry")]
    public async Task BackgroundAnswerCommitsOnlyItsOwnUnselectedSessionAndRechecksTheNativeCommitBoundary(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var native = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
            await native.InitializeAsync();
            using var f = new InteractionStorageFixture();
            var checkpoint = new InteractionTransactionCheckpoint();
            f.Reopen(checkpoint);
            await f.InitializeAsync();
            var originalRequest = f.Request;
            var ordinary = boundary is "question" or "deferred";
            HostQuestionRecord record;
            if (ordinary)
            {
                record = (await f.RunAsync(() => f.Questions.CreateAsync(f.Request,
                    new("Private ordinary question", QuestionKind.SingleChoice, [new("show", "Show")]),
                    f.Time.Now.AddMinutes(5), f.Token))).Question!;
            }
            else
            {
                await NativeQuestionTests.PublishRealFixtureProposalAsync(f);
                record = await f.PresentAsync();
            }
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var chat = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(f, access),
                native.Evidence, access, NullLogger<SessionsViewModel>.Instance);
            var owner = new ResponseWindow(native.Main);
            owner.AttachSessions(chat, new SessionsPresentationOwner(chat), static () => { });
            owner.Show();
            owner.Activate();
            var privateOpen = true;
            var guarded = new NativeInteractionStore(f.Store, () => privateOpen,
                captureQuestionInput: owner.CaptureSessionQuestionInput, captureBackgroundAnswer: owner.CaptureBackgroundAnswer);
            var model = new NativeQuestionViewModel(record, new(guarded, f.Time), new(guarded, f.Time),
                new(guarded, f.Time), () => privateOpen, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            using var privacy = new ActivatedVoiceRecognitionTests.FakePrivacy();
            var factory = new ActivatedVoiceRecognitionTests.FakeFactory();
            var syntheticCapture = new ActivatedVoiceRecognitionTests.FakeCapture();
            factory.OpenResult.SetResult(syntheticCapture);
            await using var capture = new WindowsVoiceRecognitionService(NullLogger<WindowsVoiceRecognitionService>.Instance,
                privacy, factory, VoiceCaptureLimits.Default);
            await using var replies = new HostQuestionVoiceReplyService(new(guarded, f.Time), capture, f.Time,
                new ReplyUiDispatcher(), () => new QuestionVoiceAdmission(new("mic", "Synthetic"), 1, 1, 1),
                (_, _, _) => throw new InvalidOperationException("The exact command already completed its readback."),
                NullLogger<HostQuestionVoiceReplyService>.Instance);
            model.BindVoiceReplies(replies, static () => true);
            try
            {
                await chat.RefreshAsync();
                await chat.OpenAsync(chat.Sessions.Single(entry => entry.Authority.SessionId == f.Request.SessionId));
                var foreground = chat.SelectedSessionRecord;
                model.BindSelectedQuestion(() => owner.CaptureSessionQuestionInput(originalRequest));
                model.BindBackgroundAnswers(() => owner.CaptureBackgroundQuestion(record), async (expected, admitted) =>
                {
                    var records = await f.Store.ReadQuestionsAsync(expected.Key.Request.SessionId, f.Token);
                    return admitted() && records.Any(item => HostAuthorizationService.MatchesReplyTarget(expected, item))
                        ? new(HostInteractionOutcome.Presented, "passive-background-review", expected)
                        : new(HostInteractionOutcome.Denied, "unavailable");
                });
                var view = new QuestionView(model, new(NullLogger<NativeDetailRenderer>.Instance), owner, passivePresentation: true);
                owner.ShowSessionQuestion(view);
                view.IsPresented.Should().BeFalse();
                model.CaptureSpokenToolApproval(static () => true).Should().BeNull();
                var target = model.CaptureBackgroundDecision(static () => true)!;
                target.Should().NotBeNull();
                target.IsForeground.Should().BeFalse();
                var audits = f.Count("security_audit_events");
                (await target.ReviewAsync(RequestOrigin.ActivatedVoice, static () => true)).Outcome.Should().Be(HostInteractionOutcome.Presented);
                f.Count("security_audit_events").Should().Be(audits);
                var aQuestions = await f.Store.ReadQuestionsAsync(f.Request.SessionId, f.Token);
                checkpoint.Commit = (_, _) =>
                {
                    if (boundary is "privacy") { privateOpen = false; }
                    if (boundary is "expiry") { f.Time.Now = record.ExpiresAt; }
                };
                using var user = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                    HostActivityLayer.Application, HostOperation.Request);
                var answer = DecisionAnswer.Capture(record.Key.QuestionId.Value, originalRequest.SessionId,
                    record.Key.Revision.Value, RequestOrigin.ActivatedVoice, boundary is not "deny");
                var phrase = boundary is "session" ? "approve for session" : boundary is "deny" ? "deny" : "approve once";
                var commit = () => target.CommitAsync(answer, ordinary ? null : SpokenApprovalReply.Parse(phrase, "Kora"), static () => true);
                if (boundary is "deferred")
                {
                    (await target.OpenReplyAsync(static () => true)).Should().BeTrue();
                    f.Count("security_audit_events").Should().Be(audits);
                    syntheticCapture.Transcript("Show");
                    await replies.Quiescence;
                    var result = await model.Completion.WaitAsync(f.Token);
                    result.Outcome.Should().Be(HostInteractionOutcome.Answered);
                    result.Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
                    result.Question.Draft!.Choices.Should().Equal("show");
                    factory.OpenCount.Should().Be(1);
                }
                else if (boundary is "privacy" or "expiry")
                {
                    await commit.Should().ThrowAsync<InvalidOperationException>();
                    f.Count("security_audit_events").Should().Be(audits);
                    (await f.Store.ReadQuestionsAsync(originalRequest.SessionId, f.Token)).Single().Status.Should().Be(QuestionStatus.Pending);
                    (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEmpty();
                }
                else
                {
                    var result = await commit();
                    result.Outcome.Should().Be(ordinary || boundary is "deny" ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Approved);
                    result.Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
                    (await target.CommitAsync(answer, ordinary ? null : SpokenApprovalReply.Parse(phrase, "Kora"), static () => true))
                        .Outcome.Should().Be(HostInteractionOutcome.Denied);
                    if (boundary is "session")
                    { (await f.Store.ReadGrantsAsync(f.Token)).Single().ApprovedProposal.Request.SessionId.Should().Be(originalRequest.SessionId); }
                }
                chat.SelectedSessionRecord.Should().BeSameAs(foreground);
                (await f.Store.ReadQuestionsAsync(f.Request.SessionId, f.Token)).Should().BeEquivalentTo(aQuestions);
                checkpoint.Commit = null;
                view.Close();
            }
            finally { owner.Close(); chat.Close(); }
        });
    }

    [Fact]
    public async Task BackgroundAdmissionCannotBeBorrowedByAnotherNativeActivityOrReusedForASecondTransition()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var record = (await f.RunAsync(() => f.Questions.CreateAsync(f.Request,
                new("Exact", QuestionKind.SingleChoice, [new("show", "Show")]), f.Time.Now.AddMinutes(5), f.Token))).Question!;
            using var user = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Request);
            var answer = DecisionAnswer.Capture(record.Key.QuestionId.Value, record.Key.Request.SessionId,
                record.Key.Revision.Value, RequestOrigin.ActivatedVoice, true);
            using var owning = HostActivity.BeginRoot(record.Key.Request, HostActivityLayer.Desktop, HostOperation.Request, answer.Causes);
            using var admission = new ResponseWindow.BackgroundQuestionAdmission(record, answer, static () => true, static () => { });
            var guarded = new NativeInteractionStore(f.Store, static () => true,
                captureQuestionInput: _ => static () => false,
                captureBackgroundAnswer: request => admission.Owns(request) ? admission : null);
            var questions = new HostQuestionService(guarded, f.Time);
            var audits = f.Count("security_audit_events");
            var native = () => f.RunAsync(() => questions.SubmitNativeReplyAsync(record.Key, record.SessionGeneration,
                new(["show"]), static () => true, f.Token));
            await native.Should().ThrowAsync<InvalidOperationException>();
            f.Count("security_audit_events").Should().Be(audits);
            var result = await questions.SubmitReplyAsync(record.Key, record.SessionGeneration, new(["show"]), static () => true, f.Token);
            result.Outcome.Should().Be(HostInteractionOutcome.Answered);
            var replay = async () => await questions.SubmitReplyAsync(record.Key, record.SessionGeneration,
                new(["show"]), static () => true, f.Token);
            await replay.Should().ThrowAsync<InvalidOperationException>();
            (await f.Store.ReadQuestionsAsync(f.Request.SessionId, f.Token)).Single().Key.Should().Be(record.Key.Next());
        });
    }
}
