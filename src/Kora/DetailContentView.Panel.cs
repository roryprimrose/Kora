using Avalonia.Controls;
using Avalonia.Controls.Primitives;

using Kora.Controls;

namespace Kora;

public sealed partial class DetailContentView
{
    // Moves the XAML-named parts into the shared document panel. Names stay registered so the
    // reader keeps one name scope for its privacy, Find and copy logic.
    private DocumentPanel ComposePanel()
    {
        var parts = Required<Panel>("DetailParts");
        Control Take(string name)
        {
            var control = Required<Control>(name);
            parts.Children.Remove(control);
            return control;
        }

        var composed = new DocumentPanel { Name = "DetailDocumentPanel", Margin = new(12) };
        composed.UseTitle((TextBlock)Take("DetailTitle"));
        composed.Subheader = Take("ProvenanceViewport");
        composed.Document = Take("DetailDocument");
        composed.FindContent = Take("FindBarContent");
        composed.MoreFlyout = new Flyout { Content = Take("MoreActions"), Placement = PlacementMode.BottomEdgeAlignedRight };
        composed.BannerContent = Take("DisclosureConfirmation");
        composed.Footer = Take("DetailFooter");
        Content = composed;
        return composed;
    }

    internal DocumentPanel DocumentPanel => panel;

    private void UpdatePanelChrome()
    {
        panel.MoreVisible = source.IsVisible || readingText.IsVisible || wrapText.IsVisible
            || Required<StackPanel>("CopyActions").IsVisible;
        panel.RefreshBanner();
        var footer = Required<ScrollViewer>("ActionsViewport");
        footer.IsVisible = Required<Control>("ConversationHostLabel").IsVisible || Required<Control>("CloseDetail").IsVisible
            || Required<Control>("ConversationAssistantLabel").IsVisible;
    }
}
