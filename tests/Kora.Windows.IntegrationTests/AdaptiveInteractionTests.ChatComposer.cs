using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Fact]
    public async Task NewChatOpensAnEmptySessionInPlaceAndKeepsTheOtherSessionsUnsentInput()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Model.ComposerBody = "kept for the first topic";
            var windows = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<NewRequestWindow>((_, _) => windows++);
            var view = f.Window!.SessionView;
            view.FindControl<Button>("NewConversation")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            Dispatcher.UIThread.RunJobs();

            var created = f.Model.SelectedSessionRecord!;
            created.Metadata!.Name.Value.Should().Be(SessionsViewModel.NewChatName);
            created.Authority.IsActive.Should().BeTrue();
            created.Authority.SessionId.Should().NotBe(f.Conversation.Authority.SessionId);
            f.Model.Sessions.Should().Contain(created, "the new session is listed immediately");
            f.Model.ConversationMessages.Should().BeEmpty();
            f.Model.ComposerBody.Should().BeEmpty();
            f.Model.CanCompose.Should().BeTrue("the new session is ready to type into");
            f.Window.IsSessionWorkspacePresented.Should().BeTrue();
            windows.Should().Be(0, "a new session opens in place, not in the New request window");

            await f.SelectConversation();
            f.Model.ComposerBody.Should().Be("kept for the first topic");
        });
    }

    [Fact]
    public async Task ChatMicrophoneIsPushToTalkRatherThanDictation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            Dispatcher.UIThread.RunJobs();
            var view = f.Window!.SessionView;
            var microphone = view.FindControl<Button>("SessionPushToTalk")!;
            f.Native.Main.IsPushToTalkVisible.Should().BeTrue("this fixture has no wake-word listener");
            microphone.IsEffectivelyVisible.Should().BeTrue();
            microphone.IsEnabled.Should().Be(f.Native.Main.CanPushToTalk);
            Avalonia.Automation.AutomationProperties.GetName(microphone).Should().Be("Push to talk; hold while speaking");
            view.GetVisualDescendants().OfType<SessionDictationButton>().Should().BeEmpty(
                "the primary session offers push-to-talk, not literal dictation");
        });
    }
}
