using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Conversation;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Fact]
    public async Task KoraCommandTypedInAChatKeepsKorasReplyInThatChatWithoutAModelTurn()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == f.Conversation.Authority));
            var view = f.Window!.SessionView;
            f.Model.ComposerBody = "Kora, what version are you running";

            view.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            Dispatcher.UIThread.RunJobs();

            var entry = f.Model.KoraEntries.Should().ContainSingle().Subject;
            entry.Request.SessionId.Should().Be(f.Conversation.Authority.SessionId);
            entry.Command.Should().Be("Kora, what version are you running");
            entry.Retention.Should().Be(KoraEntryRetention.Content);
            entry.Title.Should().Be(f.Native.Main.ResponseTitle);
            f.Model.ConversationMessages.Should().BeEmpty("a Kora command is not a model message");
            f.Admission.Calls.Should().Be(0);
            f.Model.ComposerBody.Should().BeEmpty();
            view.FindControl<ItemsControl>("LeadingKoraEntryItems")!.ItemCount.Should().Be(1);
            var feedback = view.GetVisualDescendants().OfType<Kora.Controls.FeedbackActionsView>()
                .Single(current => ReferenceEquals(current.Entry, entry));
            feedback.Model.Should().BeSameAs(f.Native.Main);
            feedback.Entry.Should().BeSameAs(entry);
            feedback.FeedbackFactory.Should().NotBeNull();

            await f.Model.OpenAsync(f.Model.Sessions.First(row => row.Authority.SessionId != f.Conversation.Authority.SessionId
                && row.Authority.IsActive));
            f.Model.KoraEntries.Should().BeEmpty("another session shows only its own replies");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority.SessionId == f.Conversation.Authority.SessionId));
            f.Model.KoraEntries.Should().ContainSingle().Which.Should().Be(entry);
        });
    }

    [Fact]
    public async Task SpokenCommandReplyIsKeptInTheCurrentChat()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture(voice: true);
            await f.Initialize();
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == f.Conversation.Authority));
            var kept = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            f.Model.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(SessionsViewModel.KoraEntries), StringComparison.Ordinal)
                    && f.Model.KoraEntries.Count != 0) { kept.TrySetResult(); }
            };
            f.Native.Main.BindVoiceOwnershipGate(static () => true);
            await f.Native.Main.SetVoiceConsentAsync(true);
            await f.Native.Main.BeginPushToTalkAsync();
            await f.Native.Main.EndPushToTalkAsync();

            f.Native.Voice.PublishTranscript(f.Native.Main.AssistantName + ", what version are you running");
            var deadline = Environment.TickCount64 + 30_000;
            while (!kept.Task.IsCompleted && Environment.TickCount64 < deadline)
            {
                Dispatcher.UIThread.RunJobs();
                await Task.WhenAny(kept.Task, Task.Delay(50, f.Native.Token));
            }

            var entry = f.Model.KoraEntries.Should().ContainSingle().Subject;
            entry.Request.Origin.Should().Be(Kora.Core.Hosting.RequestOrigin.ActivatedVoice);
            entry.Request.SessionId.Should().Be(f.Conversation.Authority.SessionId);
            entry.Retention.Should().Be(KoraEntryRetention.Content);
            f.Model.ConversationMessages.Should().BeEmpty();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task ArtifactSlashSuggestionsInTheChatExposeCommandNamesWithoutRunningAnything()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == f.Conversation.Authority));
            var view = f.Window!.SessionView;

            f.Model.ComposerBody = "/";
            f.Window.UpdateLayout();

            var list = view.FindControl<ListBox>("ComposerCommandList")!;
            list.IsEffectivelyVisible.Should().BeTrue();
            var item = list.GetVisualDescendants().OfType<ListBoxItem>().Should().ContainSingle().Subject;
            Avalonia.Automation.AutomationProperties.GetName(item).Should().Be("/inspect-fixture");
            var button = item.GetVisualDescendants().OfType<Button>().Single();
            Avalonia.Automation.AutomationProperties.GetName(button).Should().Be("/inspect-fixture");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            f.Model.ComposerBody.Should().Be("/inspect-fixture ");
            f.Model.KoraEntries.Should().BeEmpty("choosing a suggestion only fills in the message box");
        });
    }

    [Fact]
    public async Task UnrecognizedAssistantNameTextIsSentToThatChatAsAMessage()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            f.Admission.AllowUnavailable = true;
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == f.Conversation.Authority));
            var view = f.Window!.SessionView;
            f.Model.ComposerBody = "Kora, please draft a short release note";

            view.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            Dispatcher.UIThread.RunJobs();

            f.Model.KoraEntries.Should().BeEmpty();
            f.Model.ComposerBody.Should().BeEmpty("the text was sent to this session as a message");
            await f.Model.ReadConversationAsync();
            f.Model.ConversationMessages.Should().ContainSingle()
                .Which.Body.Should().Be("Kora, please draft a short release note");
        });
    }
}
