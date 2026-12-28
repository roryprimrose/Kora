using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

using Kora.Core.Mcp;

namespace Kora;

internal sealed class McpAccessReviewWindow : Window
{
    internal McpAccessReviewWindow(McpAccessReview review, Func<bool> admitted)
    {
        var signIn = review.Issuer is not null;
        Title = signIn ? "Review MCP sign-in" : "Review MCP access check";
        Width = 620;
        Height = signIn ? 520 : 360;
        MinWidth = 400;
        MinHeight = 280;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var details = new StackPanel { Spacing = 8 };
        var addresses = new List<TextBlock>
        {
            AddDetail(details, "Exact server address", review.Endpoint.Address.AbsoluteUri),
        };
        TextBox? clientId = null;
        if (review.Issuer is { } issuer)
        {
            addresses.Add(AddDetail(details, "Sign-in provider", issuer.AbsoluteUri));
            addresses.Add(AddDetail(details, "Requested access",
                string.IsNullOrWhiteSpace(review.Scopes) ? "No access scopes were listed." : review.Scopes));
            details.Children.Add(Wrapped("Kora will open your browser to sign in, save the sign-in on this Windows device and renew it when you connect to this server. "
                + "Continue only if you trust this provider. This does not grant tool permissions or share your conversations."));
            clientId = new TextBox { PlaceholderText = "Public client ID (optional)", IsUndoEnabled = false };
            AutomationProperties.SetName(clientId, "Optional pre-registered public client ID");
            details.Children.Add(Wrapped("If the provider gave you a public client ID for Kora, enter it below. "
                + "Leave this blank to let Kora ask the provider to register it. Do not enter a password or a client secret."));
            details.Children.Add(clientId);
        }
        else
        {
            details.Children.Add(Wrapped("Kora will contact this exact address without signing in to see how the server responds. "
                + "It won't send your saved sign-in or conversations, list or run tools, or change permissions."));
        }

        var cancel = new Button { Content = "Cancel" };
        var confirm = new Button { Content = signIn ? "Continue to browser sign-in" : "Check this address" };
        var buttons = new WrapPanel { Margin = new(0, 12, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);
        var panel = new DockPanel { Margin = new(16) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(new ScrollViewer { Content = details });
        Content = panel;

        cancel.Click += (_, _) => Close();
        confirm.Click += (_, _) =>
        {
            if (IsVisible && admitted()) { Close(clientId?.Text?.Trim() ?? string.Empty); }
            else { Close(); }
        };
        AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.Key != Key.Escape) { return; }
            args.Handled = true;
            Close();
        }, RoutingStrategies.Tunnel);
        Opened += (_, _) => cancel.Focus();
        var closing = false;
        Closing += (_, _) => closing = true;
        Deactivated += (_, _) => { if (!closing) { Close(); } };
        Closed += (_, _) =>
        {
            foreach (var value in addresses) { value.Text = string.Empty; }
            if (clientId is not null) { clientId.Text = string.Empty; }
            Content = null;
        };
    }

    private static TextBlock AddDetail(Panel panel, string label, string value)
    {
        panel.Children.Add(new TextBlock { Text = label, FontWeight = FontWeight.SemiBold });
        var detail = Wrapped(value);
        panel.Children.Add(detail);
        return detail;
    }

    private static TextBlock Wrapped(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
}
