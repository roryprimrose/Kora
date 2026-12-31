using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace Kora.Windows.IntegrationTests.KnowledgeSources;

/// <summary>Finds the knowledge source list for the one category that holds a test's sources.</summary>
internal static class KnowledgeSourceLists
{
    internal static ListBox Shown(Layoutable root)
    {
        root.UpdateLayout();
        return root.GetVisualDescendants().OfType<ListBox>().Single(list =>
            list.IsVisible && AutomationProperties.GetName(list)?.EndsWith(" knowledge sources", StringComparison.Ordinal) == true);
    }
}
