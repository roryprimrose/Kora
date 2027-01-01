using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;

using Kora.Controls;
using Kora.Core.Configuration;

namespace Kora;

internal sealed partial class CustomizationView
{
    private readonly Grid surface = new();
    private readonly Dictionary<ComponentCategory, bool> locationExpansion = [];
    private IReadOnlyList<ArtifactLocation> locationRows = [];
    private Vector listOffset;
    private string? returnButton;
    internal ContentLocationsView? LocationEditor { get; private set; }
    internal event Action? LocationKindChanged;
    internal event Action? LocationEditorClosed;
    internal event Action? LocationRequested;
    internal Func<bool>? CanOpenLocations { get; set; }

    internal void SetLocationRows(IReadOnlyList<ArtifactLocation> rows) => locationRows = rows;

    private ComponentCategoryLocations? CategoryLocations(ComponentCategory category)
    {
        if (category == ComponentCategory.BuiltIn) { return null; }
        var fixedPath = category == ComponentCategory.Kora;
        var issues = locationRows.Count(row => row.IsFixed == fixedPath && row.Problem is not null);
        return fixedPath && issues == 0 ? null : new(LocationKind == ArtifactSourceKind.McpServerConfiguration,
            issues, (button, focusIssues) => OpenLocationEditor(button, fixedPath, focusIssues));
    }

    private void OpenLocationEditor(Button button, bool fixedPath, bool focusIssues)
    {
        if (!IsNativePresented || LocationEditor is not null || !button.IsEffectivelyEnabled) { return; }
        if (CanOpenLocations?.Invoke() == false)
        {
            Status.Text = "Finish the current action before managing locations.";
            return;
        }
        CaptureListPosition(button);
        LocationEditor = new ContentLocationsView();
        LocationEditor.Configure(LocationKind, fixedPath, focusIssues,
            () => LocationRequested?.Invoke(), () => CloseLocationEditor(restoreFocus: true));
        UpdateLocationSurface();
        LocationRequested?.Invoke();
    }

    // The workbench rail and caption are outside this view. Never leave the modal over another activity.
    private void UpdateLocationSurface(bool closing = false)
    {
        if (LocationEditor is not { } editor) { return; }
        var show = !closing && !disposed && IsNativePresented;
        if (show == (editor.Parent is not null)) { return; }
        if (owner is ResponseWindow workbench) { workbench.ShowLocationEditor(editor, show); }
        else
        {
            if (show) { surface.Children.Add(editor); }
            else { surface.Children.Remove(editor); }
            rootGrid!.IsEnabled = !show;
        }
        if (show) { editor.FocusEditor(); }
    }

    private void CloseLocationEditor(bool restoreFocus)
    {
        if (LocationEditor is null) { return; }
        UpdateLocationSurface(closing: true);
        LocationEditor = null;
        if (!restoreFocus) { return; }
        LocationEditorClosed?.Invoke();
        RestoreListPosition();
    }

    // A delayed catalogue refresh can replace the focused header after the overlay closes.
    private bool CaptureLocationFocus()
    {
        if (owner.FocusManager?.GetFocusedElement() is not Button button || !catalogue.IsKeyboardFocusWithin
            || !(button.Classes.Contains("content-group-manage") || button.Classes.Contains("content-group-warning"))) { return false; }
        CaptureListPosition(button);
        return true;
    }

    private void CaptureListPosition(Button button)
    {
        listOffset = SourceList.Offset;
        returnButton = AutomationProperties.GetAutomationId(button);
        locationExpansion.Clear();
        foreach (var group in catalogue.Children.OfType<Expander>())
        {
            if (group.Tag is ComponentCategory category) { locationExpansion[category] = group.IsExpanded; }
        }
    }

    private void RestoreListPosition()
    {
        locationExpansion.Clear();
        owner.UpdateLayout();
        var buttons = catalogue.GetVisualDescendants().OfType<Button>();
        var target = buttons.FirstOrDefault(button => string.Equals(AutomationProperties.GetAutomationId(button), returnButton, StringComparison.Ordinal))
            ?? buttons.FirstOrDefault(button => button.Classes.Contains("content-group-manage"));
        if (target?.Focus() != true) { Search.Focus(); }
        SourceList.Offset = listOffset;
    }
}
