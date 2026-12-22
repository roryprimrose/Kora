using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.NativeUxFixture;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    private sealed class HostedActionFixture(NativeUxFixtureSession native, SessionsViewModel model) : IAsyncDisposable
    {
        private readonly SessionsPresentationOwner owner = new(model);
        private bool closed;
        internal ResponseWindow Window { get; } = new(native.Main);
        internal SessionInteractionView Chat => Window.SessionView;
        internal Task CloseOperation => owner.CloseOperation;
        internal void Revoke() => owner.Revoke();

        internal void Show(bool expanded = true)
        {
            Window.Closed += (_, _) => closed = true;
            Window.AttachSessions(model, owner, static () => { });
            Window.ShowSessions(expanded);
            Dispatcher.UIThread.RunJobs();
        }

        internal T Review<T>() where T : Control
        {
            Window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            return Window.FindControl<ContentControl>("NativeReviewContent")!.GetVisualDescendants().OfType<T>().Single();
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                if (!closed) { owner.Revoke(); }
                await owner.CloseOperation;
            }
            finally { await native.DisposeAsync(); }
        }
    }

    private static async Task<HostedActionFixture> OpenHostedActionAsync(SessionsViewModel model, bool expanded = true)
    {
        var native = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
        HostedActionFixture? hosted = null;
        try
        {
            await native.InitializeAsync();
            hosted = new HostedActionFixture(native, model);
            hosted.Show(expanded);
            await hosted.Chat.AutomaticSelection;
            return hosted;
        }
        catch
        {
            if (hosted is null) { await native.DisposeAsync(); }
            else { await hosted.DisposeAsync(); }
            throw;
        }
    }

    private static void ClickHostedAction(Control view, string name)
    {
        view.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var button = view.FindControl<Button>(name)!;
        button.IsEffectivelyVisible.Should().BeTrue(name);
        button.IsEffectivelyEnabled.Should().BeTrue(name);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
}
