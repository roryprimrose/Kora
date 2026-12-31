using Avalonia.Controls;

namespace Kora;

// While nothing is selected and the editor side has nothing to show, the list and its Locations take the editor's
// width too. Selecting an item, or any status for the editor side, brings the editor column back.
internal sealed partial class CustomizationView
{
    private readonly DockPanel browse = new();
    private readonly DockPanel detail = new();

    private void WatchBrowseWidth()
    {
        foreach (var text in new TextBlock[] { Status, Details, ValidationStatus })
        {
            text.PropertyChanged += (_, change) =>
            { if (change.Property == TextBlock.TextProperty) { UpdateBrowseWidth(); } };
        }
        finishRenamePanel.PropertyChanged += (_, change) =>
        { if (change.Property == IsVisibleProperty) { UpdateBrowseWidth(); } };
    }

    private void UpdateBrowseWidth()
    {
        var shown = !IsKnowledgeSourcesSelected;
        var wide = shown && shownSource is null && !finishRenamePanel.IsVisible
            && string.IsNullOrEmpty(Status.Text) && string.IsNullOrEmpty(Details.Text)
            && string.IsNullOrEmpty(ValidationStatus.Text);
        browse.IsVisible = shown && !IsListCollapsed;
        Kinds.IsVisible = !IsListCollapsed;
        detail.IsVisible = shown && !wide;
        Grid.SetColumnSpan(browse, wide ? 2 : 1);
    }
}
