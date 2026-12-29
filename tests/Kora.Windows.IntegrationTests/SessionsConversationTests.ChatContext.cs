using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Definitions;
using Kora.Controls;
using Kora.Core.Artifacts;
using Kora.Core.Configuration;
using Kora.Core.Conversation;
using Kora.Core.Memory;
using Kora.Core.Storage;
using Kora.Core.Voice;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    private static async Task ChooseChatSource(SessionInteractionView chat, string name)
    {
        chat.FindControl<ToggleButton>("ChatMenuButton")!.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        var button = chat.FindControl<Button>(name)!;
        foreach (var group in button.GetLogicalAncestors().OfType<Expander>()) { group.IsExpanded = true; }
        Dispatcher.UIThread.RunJobs();
        button.IsEffectivelyVisible.Should().BeTrue(name);
        button.IsEffectivelyEnabled.Should().BeTrue(name);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await chat.Operation;
    }

    private static async Task ClickMessageAction(SessionInteractionView chat, string name, ConversationMessage message)
    {
        chat.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var button = chat.GetVisualDescendants().OfType<Button>().Single(item =>
            string.Equals(item.Name, name, StringComparison.Ordinal) && ReferenceEquals(item.DataContext, message) && item.IsEffectivelyVisible);
        button.IsEffectivelyEnabled.Should().BeTrue();
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await chat.Operation;
    }

    [Fact]
    public async Task ChatMemoriesRevealOnlyTheRequestedValueAndRequireSeparateConsentToForget()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new MemoryAnswerAdapter();
            await using var composition = new Composition(f, memoryContext: true, adapter: adapter);
            var model = composition.Model;
            await PrepareMemoryContext(model);
            model.ComposerBody = "my other question";
            var chat = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = chat, Width = 1050, Height = 780 };
            window.Show();
            try
            {
                var memory = model.MemoryRecords.Single();
                await ChooseChatSource(chat, "ShowMemories");
                window.UpdateLayout();
                var panel = (ChatMemoryView)chat.FindControl<ContentControl>("ChatMemoryHost")!.Content!;
                model.SelectedMemory.Should().BeNull();
                model.InspectedMemoryText.Should().BeEmpty();
                var text = string.Join(" ", panel.GetVisualDescendants().OfType<TextBlock>().Select(item => item.Text));
                text.Should().NotContain(memory.Id.ToString("D")).And.NotContain(memory.Scope.Identity.ToString("D"))
                    .And.NotContain("private reviewed session decision");
                async Task Choose(string name)
                {
                    window.UpdateLayout();
                    var button = panel.GetVisualDescendants().OfType<Button>().Single(item => string.Equals(item.Name, name, StringComparison.Ordinal));
                    button.IsEffectivelyVisible.Should().BeTrue(name);
                    button.IsEffectivelyEnabled.Should().BeTrue(name);
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await panel.Operation;
                }
                await Choose("ReadMemory");
                model.InspectedMemoryText.Should().Be("private reviewed session decision");
                model.MemoryContextRequest = "Explain this decision";
                await Choose("ReviewQuestion");
                model.ChatMemoryReview.Should().Contain(model.InspectedMemoryText).And.Contain("Explain this decision")
                    .And.NotContain(memory.Id.ToString("D")).And.NotContain(memory.Scope.Identity.ToString("D"));
                await Choose("CancelQuestion");
                model.CanConfirmMemoryContext.Should().BeFalse();
                await Choose("Forget");
                await Choose("Keep");
                model.MemoryRecords.Single().Should().Be(memory);
                await Choose("Forget");
                await Choose("ConfirmForget");
                model.InspectedMemoryText.Should().BeEmpty();
                model.ChatMemoryRows.Should().BeEmpty();
                await model.ListMemoriesAsync();
                model.MemoryRecords.Single().Retention.Should().Be(MemoryRetentionState.Forgotten);
                model.ComposerBody.Should().Be("my other question");
                adapter.Calls.Should().Be(0);
            }
            finally { window.Close(); model.Close(); }
        });
    }

    [Fact]
    public async Task ChatMemoryActionsKeepApprovalSeparateAndNeverCarryASelectionAcrossScopes()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composition = new Composition(f, memoryContext: true);
            var model = composition.Model;
            await PrepareMemoryContext(model);
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await ChooseChatSource(window.Chat, "ShowMemories");
                var panel = (ChatMemoryView)window.Chat.FindControl<ContentControl>("ChatMemoryHost")!.Content!;
                async Task Choose(string name)
                {
                    window.UpdateLayout();
                    var button = panel.GetVisualDescendants().OfType<Button>().Single(b => string.Equals(b.Name, name, StringComparison.Ordinal));
                    button.IsEffectivelyVisible.Should().BeTrue(name);
                    button.IsEffectivelyEnabled.Should().BeTrue(name);
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await panel.Operation;
                }
                await Choose("ReadMemory");
                await Choose("KeepSessionMemory");
                model.ChatMemoryCopyReview.Should().Contain(model.InspectedMemoryText).And.NotContain(model.SelectedMemory!.Id.ToString("D"));
                model.SessionMemoryCopyClass.Should().BeNull();
                panel.FindControl<ComboBox>("SessionMemoryCopyClass")!.SelectedItem = MemoryContentClass.Decision;
                await Choose("ProposeSessionMemoryCopy");
                await Choose("AcceptSessionMemoryCopy");
                f.Count("reviewed_memory").Should().Be(1);
                await Choose("AdmitSessionMemoryCopy");
                f.Count("reviewed_memory").Should().Be(2);
                await Choose("SelectMemories");
                var list = panel.FindControl<ListBox>("MemoryBatchRecords")!;
                list.SelectedItems!.Count.Should().Be(0);
                list.SelectedIndex = 0;
                await Choose("ReviewMemoryBatch");
                model.ChatBatchReadback.Should().Contain("private reviewed session decision");
                await Choose("AccountMemories");
                model.ChatBatchReadback.Should().BeEmpty();
                model.CanConfirmMemoryBatch.Should().BeFalse();
                model.MemoryRecords.Single().Retention.Should().Be(MemoryRetentionState.Enabled);
                await Choose("ReadMemory");
                await Choose("DisableMemory");
                model.MemoryRecords.Single().Retention.Should().Be(MemoryRetentionState.Disabled);
                model.ChatMemoryReadback.Should().NotContain("private reviewed session decision");
                await Choose("SessionMemories");
                model.MemoryRecords.Single().Retention.Should().Be(MemoryRetentionState.Enabled);
                await Choose("SelectMemories");
                list.SelectedItems!.Count.Should().Be(0);
                list.SelectedIndex = 0;
                await Choose("ReviewMemoryBatch");
                await Choose("ConfirmMemoryBatch");
                model.ChatBatchReadback.Should().Contain("Turned off").And.NotContain("private reviewed session decision");
                model.MemoryRecords.Single().Retention.Should().Be(MemoryRetentionState.Disabled);
            }
            finally { window.ClosePrivate(); }
        });
    }

    [Fact]
    public async Task ChatOffersOneMessageReplyModesAndRetiresTheReviewOnLeavingChat()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composition = new Composition(f, adapter: new LocalProfileAdapter());
            using var native = new NativeUxFixtureSession(Path.GetFullPath("."));
            await native.InitializeAsync();
            native.Main.BindSessionCommands(composition.Workspace,
                new(composition.Workspace, composition.Conversation, composition.Access, f.Time));
            var model = composition.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            var owner = new SessionsPresentationOwner(model, native.Main);
            var window = new ChatTestWindow(model, owner);
            try
            {
                window.Show();
                const string body = "  My question\r\nunchanged  ";
                model.ComposerBody = body;
                var panel = window.FindControl<TaskResponseOutputPanel>("TaskOutputPanel")!;
                var size = window.FindControl<NamedTextBlock>("DraftSizeFeedback")!;
                panel.IsEffectivelyVisible.Should().BeFalse();
                size.IsEffectivelyVisible.Should().BeFalse();
                await ChooseChatSource(window.Chat, "ChooseTaskOutput");
                window.UpdateLayout();
                panel.IsEffectivelyVisible.Should().BeTrue();
                size.IsEffectivelyVisible.Should().BeTrue();
                size.Text.Should().Be(model.ComposerDraftSizeFeedback);
                panel.Children.OfType<ComboBox>().Single().SelectedItem = TaskResponseMode.VisualOnly;
                model.TaskOutputMode.Should().Be(TaskResponseMode.VisualOnly, "the picker must apply to this message only");
                var review = panel.Children.OfType<Button>().Single(button => button.Name is "ReviewTaskOutput");
                review.IsEffectivelyEnabled.Should().BeTrue();
                review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await panel.Operation;
                model.CanConfirmTaskOutput.Should().BeTrue(model.ConversationStatus);
                model.TaskOutputReviewText.Should().Contain(body).And.Contain("Declared output: VisualOnly");
                f.Count("conversation_messages").Should().Be(0);
                window.Chat.ShowReviewTarget(activity: true);
                window.Chat.ShowReviewTarget(activity: false);
                panel.IsEffectivelyVisible.Should().BeFalse();
                model.CanConfirmTaskOutput.Should().BeFalse();
                model.TaskOutputReviewText.Should().NotContain(body);
                model.ComposerBody.Should().Be(body);
                f.Count("conversation_messages").Should().Be(0);

                await ChooseChatSource(window.Chat, "ChooseTaskOutput");
                review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await panel.Operation;
                model.CanConfirmTaskOutput.Should().BeTrue(model.ConversationStatus);
                model.TaskOutputReviewText.Should().Contain(body).And.Contain("Declared output: VisualOnly");
                f.Count("conversation_messages").Should().Be(0);
                var confirm = panel.GetLogicalDescendants().OfType<Button>().Single(button => button.Name is "ConfirmTaskOutput");
                confirm.IsEffectivelyVisible.Should().BeTrue();
                confirm.IsEffectivelyEnabled.Should().BeTrue(model.ConversationStatus);
                confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await panel.Operation;
                var sent = model.ConversationMessages.Single();
                sent.Body.Should().Be(body);
                sent.AssistantResponse!.Body.Should().Be("Genuine chosen local answer");
                native.Main.ResponseBody.Should().Be(sent.AssistantResponse.Body);
                f.Count("conversation_messages").Should().Be(1);
                model.ComposerBody.Should().BeEmpty();
                model.CanConfirmTaskOutput.Should().BeFalse();
            }
            finally { window.ClosePrivate(); await owner.CloseOperation; }
        });
    }

    [Fact]
    public async Task ChatExactRetentionCheckReadsOnlyDatesAndChangingTheIdRetiresConfirmation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composition = new Composition(f);
            var model = composition.Model;
            var clock = await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token);
            f.Time.Now = clock.DeleteDue;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                window.Chat.KeepChatSelected();
                window.FindControl<Button>("ReadExactRetention").Should().BeNull();
                var field = HostedSearchFixture.OpenContentQuery(window);
                field.Text = f.Request.SessionId.Value.ToString("D");
                await model.ContentSearchOperation;
                model.CanHistory.Should().BeFalse();
                model.CanRefreshRetention.Should().BeFalse();
                model.SelectedSessionRecord.Should().BeNull();
                field.Text = string.Empty;
                model.HistorySessionId = f.Request.SessionId.Value.ToString("D");
                await model.ReadExactRetentionAsync();
                var panel = window.FindControl<StackPanel>("RetentionPanel")!;
                panel.IsEffectivelyVisible.Should().BeFalse("the search field no longer opens ID-based retention");
                model.SelectedSessionRecord.Should().BeNull();
                model.HistoryRecords.Should().BeEmpty();
                model.RetentionStatus.Should().Contain("already due");
                model.PreviewRetention(keep: true);
                model.CanConfirmRetention.Should().BeTrue();
                var stale = model.CaptureRetentionDecision(false);
                model.HistorySessionId = Guid.NewGuid().ToString("D");
                await stale();
                model.CanConfirmRetention.Should().BeFalse();
                panel.IsEffectivelyVisible.Should().BeFalse();
                (await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token)).Should().Be(clock);
            }
            finally { window.ClosePrivate(); }
        });
    }

    [Fact]
    public async Task ChatFailureOffersANewAttemptButNotExpiredTextOrAnImplicitSend()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new FailedRetryAdapter();
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "this message will fail";
            await model.SubmitConversationAsync();
            var failed = model.ConversationMessages.Single();
            model.ComposerBody = "independent unsent question";
            var chat = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = chat, Width = 1050, Height = 780 };
            window.Show();
            try
            {
                await ClickMessageAction(chat, "ReviewFailedRetry", failed);
                model.CanConfirmFailedRetry.Should().BeTrue(model.ConversationStatus);
                model.FailedRetryReviewText.Should().Contain(failed.Body);
                chat.GetVisualDescendants().OfType<Button>().Should().NotContain(button =>
                    string.Equals(button.Name, "ReviewExpiredOrdinary", StringComparison.Ordinal) && button.IsEffectivelyVisible);
                var stale = model.CaptureFailedRetryDecision();
                window.Hide();
                window.Show();
                await stale();
                model.CanConfirmFailedRetry.Should().BeFalse();
                model.ComposerBody.Should().Be("independent unsent question");
                adapter.Calls.Should().Be(1);
                f.Count("conversation_messages").Should().Be(1);
            }
            finally { window.Close(); model.Close(); }
        });
    }

    [Fact]
    public async Task ChatExpiredTextNeedsAFreshReviewAndCannotBeConfirmedAfterEditingInput()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            f.Time.UseFrozenTimers = true;
            var adapter = new PendingTurnAdapter();
            await using var composition = new Composition(f, adapter: adapter);
            var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
            var expired = await ExpireNativeOrdinaryAsync(f, composition, adapter, target);
            var pending = await composition.Conversation.ReadPendingConversationAsync(target, () => true, f.Token);
            await composition.Conversation.ResumePendingConversationAsync(target, pending.Revision, () => true, f.Token);
            var model = composition.Model;
            model.CaptureFreshOrdinaryInput = () => () => true;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            var message = model.ConversationMessages.Single(item => item.Request == expired.Request);
            var chat = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = chat, Width = 1050, Height = 780 };
            window.Show();
            try
            {
                await ClickMessageAction(chat, "ReviewExpiredOrdinary", message);
                model.CanConfirmExpiredOrdinary.Should().BeTrue(model.ConversationStatus);
                model.ExpiredOrdinaryReviewText.Should().Contain(message.Body);
                chat.GetVisualDescendants().OfType<Button>().Should().NotContain(button =>
                    ReferenceEquals(button.DataContext, message) && button.IsEffectivelyVisible
                    && (string.Equals(button.Name, "ReviewFailedRetry", StringComparison.Ordinal)
                        || string.Equals(button.Name, "RetryConversationMessage", StringComparison.Ordinal)));
                model.ComposerBody = "different message";
                chat.FindControl<Button>("ConfirmExpiredOrdinary")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await chat.Operation;
                model.CanConfirmExpiredOrdinary.Should().BeFalse();
                model.ComposerBody.Should().Be("different message");
                adapter.Calls.Should().Be(1);
                f.Count("conversation_messages").Should().Be(2);
            }
            finally { adapter.ReleaseAll(); window.Close(); model.Close(); }
        });
    }

    [Fact]
    public async Task ChatInstructionNeedsAReviewAndAppliesToOneMessageOnly()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var source = new NativeInstructionSource();
            var revisions = new InstructionRevisionCatalogue(f.Paths);
            var snapshot = source.Snapshot!;
            using var catalogue = new ArtifactCatalogue(revisions.Reconcile(
                [snapshot.Document.Definition with { OwnedInstructionRevision = snapshot.Revision }]));
            await using var composed = new Composition(f, adapter: new InstructionAnswerAdapter(),
                instructionFactory: access => new(catalogue, revisions, source, f.Store, access, f.Time));
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "Use concise guidance for this answer.";
            var chat = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = chat, Width = 1050, Height = 780 };
            window.Show();
            try
            {
                await ChooseChatSource(chat, "UseInstruction");
                source.Reads.Should().Be(0);
                chat.FindControl<ComboBox>("InstructionSelection")!.SelectedItem = model.InstructionChoices.Single();
                chat.FindControl<Button>("ReviewInstruction")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await chat.Operation;
                model.InstructionReviewText.Should().Contain(snapshot.Document.Text).And.Contain(model.ComposerBody);
                f.Count("conversation_messages").Should().Be(0);
                chat.FindControl<Button>("SubmitInstruction")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await chat.Operation;
                model.ConversationMessages.Single().AssistantResponse!.Body.Should().Be("An actual retained local answer.");
                model.CanSubmitInstruction.Should().BeFalse();
                model.ComposerBody = "Next ordinary request";
                await model.SubmitConversationAsync();
                model.ConversationMessages[^1].AssistantResponse!.Body.Should().Be("An ordinary answer without instruction evidence.");
            }
            finally { window.Close(); model.Close(); }
        });
    }

    [Fact]
    public async Task ChatShowsASettingProposalAtItsAnswerAndAppliesOnlyAfterSeparateConfirmation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var native = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
            await native.InitializeAsync();
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var preferences = new LocalAppearancePreferences(new LocalPreferenceStore(f.Paths), NullLogger<LocalAppearancePreferences>.Instance);
            var audit = new AuditLog();
            var appearance = new AppearanceConfigurationService(preferences, audit, NullLogger<AppearanceConfigurationService>.Instance);
            var adapter = new AppearanceAnswerAdapter("set settings.appearance.theme-and-reading.theme to dark");
            await using var composed = new Composition(f, adapter: adapter, appearance: appearance);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "Suggest a dark theme.";
            await model.SubmitConversationAsync();
            var message = model.ConversationMessages.Single();
            model.ComposerBody = "unrelated unsent question";
            var window = new ResponseWindow(native.Main);
            var owner = new SessionsPresentationOwner(model);
            window.AttachSessions(model, owner);
            window.ShowSessions(expanded: true);
            try
            {
                var chat = window.SessionView;
                await ClickMessageAction(chat, "ReviewRegisteredSettingSuggestion", message);
                await owner.RegisteredSettingOperation;
                var readback = chat.FindControl<TextBlock>("RegisteredSettingReviewReadback")!;
                readback.IsEffectivelyVisible.Should().BeTrue(model.ConversationStatus);
                readback.Text.Should().Contain("proposed dark mode");
                preferences.LoadThemeMode().Should().BeNull();
                chat.FindControl<Button>("ConfirmRegisteredSettingSuggestion")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await owner.RegisteredSettingOperation;
                preferences.LoadThemeMode().Should().Be(ApplicationThemeMode.Dark);
                model.ComposerBody.Should().Be("unrelated unsent question");
                adapter.Calls.Should().Be(1);
            }
            finally { window.Close(); await owner.CloseOperation; }
        });
    }
}
