using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Kora.Windows.IntegrationTests;

internal static class HostedSearchFixture
{
    internal static TextBox Composer(Window window) =>
        window.FindControl<TextBox>(window is ChatTestWindow ? "SessionComposer" : "ConversationComposer")!;

    internal static Button Submit(Window window) =>
        window.FindControl<Button>(window is ChatTestWindow ? "SubmitMessage" : "SubmitConversation")!;

    internal static TextBox OpenContentQuery(ChatTestWindow window)
    {
        window.FindControl<ToggleButton>("ToggleSessionSearch")!.IsChecked = true;
        return window.FindControl<TextBox>("ContentQuery")!;
    }
}
