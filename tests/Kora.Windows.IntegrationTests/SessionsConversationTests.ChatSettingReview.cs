using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.ViewModels;
using Kora.Core.Conversation;
using Kora.NativeUxFixture;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    private static ResponseWindow ShowSettingReviewChat(MainViewModel main, SessionsViewModel model,
        SessionsPresentationOwner owner, bool compact)
    {
        var window = new ResponseWindow(main);
        window.AttachSessions(model, owner, static () => throw new InvalidOperationException("The setting review must stay in Chat."));
        window.ShowStartupSessions(expanded: !compact);
        AssertSettingReviewChat(window, compact);
        return window;
    }

    private static async Task<ResponseWindow> OpenSettingReviewChatAsync(
        SessionsWindowController controller, MainViewModel main, bool compact)
    {
        ChatTestWindow.Bind(controller, main);
        ResponseWindow? opened = null;
        using var subscription = Window.WindowOpenedEvent.AddClassHandler<ResponseWindow>((window, _) => opened = window);
        await controller.ShowInteractionAsync(expanded: !compact, static () => true);
        var surface = opened ?? throw new InvalidOperationException("The controller did not open the hosted Chat.");
        AssertSettingReviewChat(surface, compact);
        return surface;
    }

    private static void AssertSettingReviewChat(ResponseWindow window, bool compact)
    {
        window.Activate();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.IsExpanded.Should().Be(!compact);
        window.IsSessionWorkspacePresented.Should().BeTrue();
        window.SessionView.IsConversationPresented.Should().BeTrue();
    }

    private static Button SettingReviewSource(ResponseWindow window, ConversationMessage answer)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        return window.SessionView.GetVisualDescendants().OfType<Button>().Single(button =>
            string.Equals(button.Name, "ReviewRegisteredSettingSuggestion", StringComparison.Ordinal)
            && ReferenceEquals(button.DataContext, answer)
            && button.IsEffectivelyVisible && button.IsEffectivelyEnabled);
    }

    private sealed class SettingReviewChatHost(string root) : IAsyncDisposable
    {
        private readonly NativeUxFixtureSession native = new(root, silentCaption: true);

        internal async Task<ResponseWindow> OpenAsync(SessionsViewModel model, SessionsPresentationOwner owner, bool compact)
        {
            await native.InitializeAsync();
            return ShowSettingReviewChat(native.Main, model, owner, compact);
        }

        public ValueTask DisposeAsync() => native.DisposeAsync();
    }
}
