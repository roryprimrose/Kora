using Avalonia.Controls;
using Avalonia.Interactivity;

using AwesomeAssertions;

using Kora.Application.Interaction;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class NativeQuestionWindowContractTests
{
    [Theory]
    [InlineData("live")]
    [InlineData("expiry")]
    [InlineData("privacy")]
    [InlineData("withdrawn")]
    [InlineData("presentation")]
    public async Task NavigationCaptureIsReadOnlyOffDispatcherAndNeverRevivesRetiredQuestions(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            var privateOpen = true;
            var model = await CreateModelAsync(f, () => privateOpen);
            var current = model.CaptureNavigationEligibility();
            current.Should().NotBeNull();
            if (boundary is "expiry") { f.Time.Now = model.Question.ExpiresAt; }
            if (boundary is "privacy") { privateOpen = false; }
            if (boundary is "withdrawn") { model.Dismiss(); }
            if (boundary is "presentation") { model.RetireReviewPresentation(); }
            var original = model.Question;
            var status = model.Status;
            var completed = model.Completion.IsCompleted;
            var notifications = 0;
            model.PropertyChanged += (_, _) => notifications++;
            var audits = f.Count("security_audit_events");
            (await Task.Run(() => current!())).Should().Be(string.Equals(boundary, "live", StringComparison.Ordinal));
            notifications.Should().Be(0);
            model.Question.Should().BeSameAs(original);
            model.Status.Should().Be(status);
            model.Completion.IsCompleted.Should().Be(completed);
            f.Count("security_audit_events").Should().Be(audits);
            (await f.Store.ReadQuestionsAsync(f.Request.SessionId, f.Token)).Single().Status.Should().Be(QuestionStatus.Pending);
            (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEmpty();
            model.Close("Synthetic navigation test complete.");
        });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SelectedQuestionMutationRechecksSelectionAndEpochAtTheFinalCommitBoundary(bool approval, bool returnToOriginal)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            var checkpoint = new InteractionTransactionCheckpoint();
            f.Reopen(checkpoint);
            await f.InitializeAsync();
            HostQuestionRecord record;
            if (approval)
            {
                await NativeQuestionTests.PublishRealFixtureProposalAsync(f);
                record = await f.PresentAsync();
            }
            else
            {
                record = (await f.RunAsync(() => f.Questions.CreateAsync(f.Request,
                    new("Exact ordinary question", QuestionKind.SingleChoice, [new("show", "Show")]),
                    f.Time.Now.AddMinutes(5), f.Token))).Question!;
            }
            var selection = 1;
            var selected = true;
            Func<bool> Capture(HostRequest request)
            {
                var epoch = selection;
                return () => selected && request == f.Request && selection == epoch;
            }
            var guarded = new NativeInteractionStore(f.Store, static () => true,
                captureQuestionInput: Capture);
            var model = new NativeQuestionViewModel(record, new(guarded, f.Time), new(guarded, f.Time),
                new(guarded, f.Time), static () => true, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            model.BindSelectedQuestion(() => Capture(record.Key.Request));
            model.Edit(new([approval ? "once" : "show"]));
            if (approval)
            {
                await model.ReviewAsync();
                model.CompleteReviewPresentation(model.ReviewText);
            }
            var original = (await f.Store.ReadQuestionsAsync(f.Request.SessionId, f.Token)).Single();
            var audits = f.Count("security_audit_events");
            checkpoint.Commit = (_, _) => { selected = returnToOriginal; selection++; };
            var submit = model.SubmitAsync();
            await submit;
            model.Completion.IsCompleted.Should().BeFalse("a lost selection cannot terminate or answer the pending question");
            (await f.Store.ReadQuestionsAsync(f.Request.SessionId, f.Token)).Single().Should().BeEquivalentTo(original);
            f.Count("security_audit_events").Should().Be(audits);
            (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEmpty();
            model.Status.Should().Contain("selected conversation changed");
            checkpoint.Commit = null;
            selected = true;
            selection++;
            model.Edit(new([approval ? "once" : "show"]));
            if (approval)
            {
                await model.ReviewAsync();
                model.CompleteReviewPresentation(model.ReviewText);
            }
            await model.SubmitAsync();
            (await model.Completion).Outcome.Should().Be(approval ? HostInteractionOutcome.Approved : HostInteractionOutcome.Answered);
        });
    }

    [Theory]
    [InlineData("hide")]
    [InlineData("expiry")]
    [InlineData("privacy")]
    public async Task SessionAttentionCannotReviveWithdrawnOrExpiredQuestionAuthority(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var native = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
            await native.InitializeAsync();
            using var f = new InteractionStorageFixture();
            var privateOpen = true;
            var model = await CreateModelAsync(f, () => privateOpen);
            var questionSession = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var chat = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(f, access),
                native.Evidence, access, NullLogger<SessionsViewModel>.Instance);
            var owner = new ResponseWindow(native.Main);
            owner.AttachSessions(chat, new SessionsPresentationOwner(chat), static () => { });
            owner.Show();
            owner.Activate();
            try
            {
                await chat.RefreshAsync();
                var original = chat.Sessions.Single(entry => entry.Authority.SessionId == questionSession);
                var other = chat.Sessions.Single(entry => entry.Authority.SessionId != questionSession);
                await chat.OpenAsync(other);
                model.BindSelectedQuestion(() => owner.CaptureSessionQuestionInput(model.Key.Request));
                var view = new QuestionView(model, new(NullLogger<NativeDetailRenderer>.Instance), owner,
                    passivePresentation: true);
                owner.ShowSessionQuestion(view);
                view.IsPresented.Should().BeFalse();
                model.Completion.IsCompleted.Should().BeFalse();
                await chat.OpenNextAttentionAsync();
                chat.SelectedSessionRecord.Should().Be(original);
                await view.Operation;
                view.IsPresented.Should().BeTrue();
                model.Edit(new(["show"]));
                var focus = view.CaptureFocusLifetime();
                if (string.Equals(boundary, "hide", StringComparison.Ordinal)) { owner.Hide(); }
                else if (string.Equals(boundary, "expiry", StringComparison.Ordinal)) { f.Time.Now = model.Question.ExpiresAt; model.RefreshEligibility(); }
                else { privateOpen = false; model.RefreshEligibility(); }
                await model.SubmitAsync();
                (await f.Store.ReadQuestionsAsync(questionSession, f.Token)).Single().Status.Should().Be(QuestionStatus.Pending);
                if (string.Equals(boundary, "hide", StringComparison.Ordinal))
                {
                    model.Completion.IsCompleted.Should().BeFalse("hiding only withdraws presentation");
                    owner.Show();
                    view.IsPresented.Should().BeFalse("showing a window is not revalidation");
                    view.FindControl<Button>("ReopenQuestion")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await view.Operation;
                    view.IsPresented.Should().BeTrue();
                    focus().Should().BeFalse();
                    await model.SubmitAsync();
                    (await model.Completion).Outcome.Should().Be(HostInteractionOutcome.Answered);
                }
                else
                {
                    model.IsEditable.Should().BeFalse();
                    await chat.OpenAsync(other);
                    await chat.OpenNextAttentionAsync();
                    view.IsPresented.Should().BeFalse();
                    view.FindControl<Button>("ReopenQuestion")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await view.Operation;
                    (await f.Store.ReadQuestionsAsync(questionSession, f.Token)).Single().Status.Should().Be(QuestionStatus.Pending);
                    model.HasPresentation.Should().BeFalse();
                }
                view.Close();
            }
            finally { owner.Close(); chat.Close(); }
        });
    }

}
