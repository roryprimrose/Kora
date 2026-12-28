using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

using Kora.Core.Mcp;

namespace Kora;

internal sealed partial class CustomizationView
{
    internal readonly TextBox McpUrl = new() { PlaceholderText = "https://server.example/mcp", IsUndoEnabled = false };
    private readonly StackPanel McpFields = new() { Spacing = 8, Orientation = Orientation.Vertical, IsVisible = false };

    private void BindMcpFields(Action<string> run)
    {
        McpFields.Children.Add(new TextBlock
        {
            Text = "HTTPS server address. Kora shows it here and in your review, not to AI. Saving turns off this server and removes it from use. "
                + "To check the saved address, turn the server back on, refresh the list, and choose Check access on its row.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        });
        McpFields.Children.Add(McpUrl);
        AutomationProperties.SetName(McpUrl, "HTTPS server address, not shared with AI");
        McpUrl.PropertyChanged += (_, change) =>
        { if (change.Property == TextBox.TextProperty) { run("Mcp input"); } };
    }

    internal async Task<string?> ReviewMcpAccess(McpAccessReview access, Func<bool> admitted, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!IsNativePresented || !admitted()) { return null; }
        CancelReview();
        bool Current() => !token.IsCancellationRequested && admitted() && IsNativePresented;
        var dialog = new McpAccessReviewWindow(access, Current);
        review = dialog;
        dialog.Closed += (_, _) =>
        {
            if (ReferenceEquals(review, dialog)) { review = null; }
        };
        using var registration = token.Register(() => Dispatcher.UIThread.Post(() =>
        {
            if (ReferenceEquals(review, dialog)) { dialog.Close(); }
        }));
        try
        {
            openingReview = true;
            Task<string?> reply;
            try { reply = dialog.ShowDialog<string?>(owner); }
            finally { openingReview = false; }
            if (!Current() && dialog.IsVisible) { dialog.Close(); }
            var answer = await reply;
            return Current() ? answer : null;
        }
        finally
        {
            if (ReferenceEquals(review, dialog)) { dialog.Close(); }
        }
    }
}
