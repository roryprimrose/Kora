using Avalonia.Controls;
using Avalonia.Threading;
using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PassiveWorkLifecycleRefreshRetiresAllNativeComposerControlsWithoutLosingSessionInput(bool expanded)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var original = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var model = composed.Model;
            await using var hosted = await OpenHostedActionAsync(model, expanded);
            var interaction = hosted.Chat;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
                const string body = "  exact unsent e\u0301\r\noriginal topic  ";
                hosted.Window.IsExpanded.Should().Be(expanded);
                var composer = interaction.FindControl<TextBox>("SessionComposer")!;
                var submit = interaction.FindControl<Button>("SubmitMessage")!;
                composer.Text = body;
                composer.IsEnabled.Should().BeTrue();
                composer.Text.Should().Be(body);
                model.ComposerBody.Should().Be(body);
                submit.IsEnabled.Should().BeTrue();

                await composed.Workspace.ChangeLifecycleAsync(original, new(1), false, Kora.Core.Hosting.RequestOrigin.LocalUi, f.Token);
                var audit = WindowsSqliteConversationTests.AuditText(f);
                var retention = await f.Store.ReadRetentionAsync(original, f.Token);
                await model.RefreshWorkAsync();
                model.SelectedSessionRecord!.Authority.IsActive.Should().BeFalse();
                model.CanCompose.Should().BeFalse();
                composer.IsEnabled.Should().BeFalse();
                composer.Text.Should().Be(body);
                submit.IsEnabled.Should().BeFalse();
                model.ConversationStatus.Should().Contain("Your unsent message is kept");
                interaction.FindControl<TextBlock>("ConversationStatusMessage")!.Text.Should().Be(model.ConversationStatus);
                WindowsSqliteConversationTests.AuditText(f).Should().Be(audit);
                (await f.Store.ReadRetentionAsync(original, f.Token)).Should().Be(retention);
                await model.SubmitConversationAsync();
                f.Count("conversation_messages").Should().Be(0);

                await composed.Workspace.ChangeLifecycleAsync(original, new(2), true, Kora.Core.Hosting.RequestOrigin.LocalUi, f.Token);
                await model.RefreshWorkAsync();
                model.SelectedSessionRecord!.Authority.IsActive.Should().BeTrue();
                model.CanCompose.Should().BeFalse("an observed Active generation does not renew the original composer source");
                composer.IsEnabled.Should().BeFalse();
                composer.Text.Should().Be(body);
                submit.IsEnabled.Should().BeFalse();
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId != original));
                composer.Text = "independent other topic";
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
                model.ComposerBody.Should().Be(body);
                model.CanCompose.Should().BeFalse();
                await model.ReadConversationAsync();
                composer.IsEnabled.Should().BeTrue();
                composer.Text.Should().Be(body);
                submit.IsEnabled.Should().BeTrue();

                ClickHostedAction(interaction, "SubmitMessage");
                await interaction.Operation;
                model.ComposerBody.Should().BeEmpty();
                model.ConversationStatus.Should().Be(ModelUnavailableStatus);
                interaction.FindControl<TextBlock>("ConversationStatusMessage")!.Text.Should().Be(model.ConversationStatus);
                (await f.Store.ReadConversationPageAsync(original, null, 25, f.Token)).Messages.Single().Body.Should().Be(body);
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId != original));
                composer.Text.Should().Be("independent other topic");
                f.Count("conversation_drafts").Should().Be(0);
                f.Count("host_questions").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
                hosted.Revoke();
                composer.IsEnabled.Should().BeFalse();
                composer.Text.Should().BeNullOrEmpty();
            }
            finally { hosted.Revoke(); }
        });
    }

    [Fact]
    public async Task ClosingTheLastViewSavesAllSessionBuffersEvenWhenSelectedInputIsEmpty()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var original = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var model = composed.Model;
            await using var hosted = await OpenHostedActionAsync(model);
            var window = hosted.Window;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
                model.ComposerBody = "unsent in another topic";
                model.SelectedSessionRecord!.Authority.SessionId.Should().Be(original);
                var composer = hosted.Chat.FindControl<TextBox>("SessionComposer")!;
                string.Equals(composer.Text, model.ComposerBody, StringComparison.Ordinal).Should().BeTrue();
                var other = model.Sessions.Single(row => row.Authority.SessionId == f.Request.SessionId);
                other.Authority.IsActive.Should().BeTrue();
                other.Authority.SessionId.Should().NotBe(original);
                var untouched = await f.Store.ReadConversationDraftAsync(other.Authority.SessionId, f.Token);
                window.Width = 1180;
                window.UpdateLayout();
                var list = hosted.Chat.FindControl<ListBox>("ActiveSessionList")!;
                list.IsEffectivelyVisible.Should().BeTrue();
                list.IsEffectivelyEnabled.Should().BeTrue();
                list.SelectedItem = other;
                await hosted.Chat.Operation.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                model.SelectedSessionRecord!.Authority.Should().Be(other.Authority);
                composer.Text.Should().BeNullOrEmpty();
                model.ComposerBody.Should().BeEmpty();
                model.HasUnsentMessages.Should().BeTrue();
                f.Count("conversation_drafts").Should().Be(0);
                f.Count("conversation_messages").Should().Be(0);
                model.DecideComposerDraft = () => throw new InvalidOperationException("Saved text needs no discard review.");
                window.Close();
                await hosted.CloseOperation.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                window.IsVisible.Should().BeFalse("the saved text needs no further review");
                (await f.Store.ReadConversationDraftAsync(original, f.Token)).Draft.Body.Should().Be("unsent in another topic");
                (await f.Store.ReadConversationDraftAsync(other.Authority.SessionId, f.Token)).Should().Be(untouched);
                f.Count("conversation_drafts").Should().Be(1);
                f.Count("conversation_messages").Should().Be(0);
            }
            finally { hosted.Revoke(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitDiscardRequiresDecisionAndLeavesOtherTopicAndLegacyTextUnchanged(bool discard)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var original = f.Request.SessionId;
        var legacy = await WindowsSqliteConversationTests.Save(f,
            await f.Store.ReadConversationDraftAsync(original, f.Token), "legacy retained");
        f.Request = InteractionStorageFixture.NewRequest();
        await f.AdmitAsync(newSession: true);
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var composed = new Composition(f);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
        model.ComposerBody = "first input";
        await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId != original));
        model.ComposerBody = "second input";
        model.DecideComposerDraft = () => Task.FromResult(discard ? ComposerDraftDecision.Discard : ComposerDraftDecision.Cancel);
        await model.DiscardComposerBufferAsync();
        model.ComposerBody.Should().Be(discard ? "" : "second input");
        await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
        model.ComposerBody.Should().Be("first input");
        (await f.Store.ReadConversationDraftAsync(original, f.Token)).Should().Be(legacy);
    }

    [Fact]
    public async Task HistoryStaysReadableWhenSavedUnsentTextCannotBeRestored()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        for (var index = 0; index < 26; index++)
        { await WindowsSqliteConversationTests.Submit(f, f.Request.SessionId, "original " + index); }
        var reader = new SearchReader(f.Store.ReadConversationPageAsync, f.Store.ReadConversationDraftAsync, f.Store.ReadMetadataAsync)
        { DenyDraftReads = true };
        await using var composed = new Composition(f, conversationReader: reader);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        model.ComposerBody = "independent unsent input";
        await model.ReadConversationAsync();
        reader.DraftReads.Should().Be(0, "text being written is never replaced, so nothing is read");
        model.ConversationMessages.Should().HaveCount(25);
        model.CanNextConversation.Should().BeTrue();
        await model.ReadConversationAsync(next: true);
        model.ConversationMessages.Should().ContainSingle().Which.Body.Should().Be("original 25");
        model.ComposerBody.Should().Be("independent unsent input");
        model.CanCompose.Should().BeTrue();
        model.DecideComposerDraft = () => Task.FromResult(ComposerDraftDecision.Discard);
        await model.DiscardComposerBufferAsync();
        await model.ReadConversationAsync();
        reader.DraftReads.Should().Be(1);
        model.ConversationStatus.Should().Contain("couldn't bring back");
        model.ConversationMessages.Should().HaveCount(25);
        model.ComposerBody.Should().BeEmpty();
        model.CanCompose.Should().BeTrue("a restore failure does not stop writing a new message");
        await model.ReadConversationAsync();
        model.ConversationMessages.Should().HaveCount(25);
        reader.DraftReads.Should().Be(1, "a failed restore is tried again only in the next run");
        f.Count("conversation_drafts").Should().Be(0);
    }

    [Fact]
    public async Task OpeningAConversationWithoutSavedTextWritesNothing()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var reader = new SearchReader(f.Store.ReadConversationPageAsync, f.Store.ReadConversationDraftAsync, f.Store.ReadMetadataAsync);
        await using var composed = new Composition(f, conversationReader: reader);
        var model = composed.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        var audit = WindowsSqliteConversationTests.AuditText(f);
        var retention = await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token);
        await model.ReadConversationAsync();
        model.ShowsConversationStatus.Should().BeFalse();
        model.ComposerBody.Should().BeEmpty();
        model.CanCompose.Should().BeTrue();
        reader.DraftReads.Should().Be(1);
        WindowsSqliteConversationTests.AuditText(f).Should().Be(audit);
        (await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token)).Should().Be(retention);
        f.Count("conversation_drafts").Should().Be(0);
        f.Count("conversation_messages").Should().Be(0);
    }

    [Fact]
    public async Task UnconfirmedSubmissionHoldSurvivesTopicSwitchAndPassiveRefreshWithoutRetargeting()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var original = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            await WindowsSqliteConversationTests.FinishInitial(f);
            SessionsViewModel? model = null;
            SessionWorkspaceEntry? other = null;
            f.Reopen(new SelectionCheckpoint(() => model!.SelectAsync(other).IsCompletedSuccessfully.Should().BeTrue()));
            await f.Store.InitializeAsync(f.Token);
            await using var composed = new Composition(f);
            model = composed.Model;
            await model.RefreshAsync();
            other = model.Sessions.Single(row => row.Authority.SessionId != original);
            await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
            var terminal = new TaskCompletionSource<(SessionWorkspaceEntry Target, ConversationTurnCompletion Completion)>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            void Completed(SessionWorkspaceEntry target, ConversationTurnCompletion completion)
            {
                terminal.TrySetResult((target, completion));
            }
            composed.Conversation.SubmittedConversationCompleted += Completed;
            try
            {
                model.ComposerBody = "held exact input";
                await model.SubmitConversationAsync();
                var completed = await terminal.Task.WaitAsync(f.Token);
                completed.Target.Authority.SessionId.Should().Be(original);
                completed.Completion.Receipt.Should().BeNull();
                completed.Completion.Failure.Should().BeOfType<ConversationSubmissionUnconfirmedException>();
                Dispatcher.UIThread.RunJobs();
                model.CanReadConversation.Should().BeTrue("the hold must outlive the busy operation");
                model.CanSubmitConversation.Should().BeFalse();
                model.SelectedSessionRecord!.Authority.SessionId.Should().Be(original);
                model.ComposerBody.Should().Be("held exact input");
                var held = model.SelectedSessionRecord!;
                await model.ChangeNativeLifecycleAsync(held, false, static () => true);
                model.SelectedSessionRecord.Should().Be(held);
                model.CanSubmitConversation.Should().BeFalse();
                await model.SelectAsync(other);
                await model.ChangeNativeLifecycleAsync(held, false, static () => true);
                (await f.Store.ReadMetadataAsync(original, f.Token)).Should().Be(held);
                model.ComposerBody.Should().BeEmpty();
                model.CanCompose.Should().BeTrue("the unconfirmed request cannot hold or retarget another topic");
                await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
                model.ComposerBody.Should().Be("held exact input");
                await model.ReadConversationAsync();
                model.CanSubmitConversation.Should().BeFalse();
                await model.SubmitConversationAsync();
                model.CanSubmitConversation.Should().BeFalse();
                model.ComposerBody.Should().Be("held exact input");
                f.Count("conversation_messages").Should().Be(0);
                f.Count("conversation_drafts").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
            }
            finally { composed.Conversation.SubmittedConversationCompleted -= Completed; }
        });
    }
}
