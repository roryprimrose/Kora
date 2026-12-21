using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Kora;

internal sealed partial class CustomizationView
{
    internal readonly TextBox McpUrl = new() { PlaceholderText = "https://server.example/mcp", IsUndoEnabled = false };
    private readonly StackPanel McpFields = new() { Spacing = 8, Orientation = Orientation.Vertical, IsVisible = false };

    private void BindMcpFields(Action<string> run)
    {
        McpFields.Children.Add(new TextBlock
        {
            Text = "HTTPS server address. Only you can see it here and during review. Saving turns off this server and removes it from use. Kora can't connect to HTTPS servers in this build.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        });
        McpFields.Children.Add(McpUrl);
        AutomationProperties.SetName(McpUrl, "HTTPS server address, not shared with AI");
        McpUrl.PropertyChanged += (_, change) =>
        { if (change.Property == TextBox.TextProperty) { run("Mcp input"); } };
    }
}
