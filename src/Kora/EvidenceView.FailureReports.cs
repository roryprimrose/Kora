using Avalonia.Controls;
using Avalonia.VisualTree;

using Kora.Core.Diagnostics;

namespace Kora;

internal sealed partial class EvidenceView
{
    private IReadOnlyList<EvidenceRecord>? failureReportPage;
    private readonly Dictionary<EvidenceReference, EvidenceReference> supportingReports = [];
    private readonly HashSet<EvidenceReference> expandedReports = [];

    private void RefreshFailureReports(EvidenceViewModel model, bool revealSelection = false)
    {
        if (!ReferenceEquals(failureReportPage, model.Records))
        {
            failureReportPage = model.Records;
            supportingReports.Clear();
            expandedReports.Clear();
            foreach (var record in failureReportPage)
            {
                foreach (var supporting in ActivityDisplay.SupportingFailureReports(record, failureReportPage))
                { supportingReports[supporting.Reference] = record.Reference; }
            }
        }
        if (revealSelection && model.SelectedRecord is { } selected && supportingReports.TryGetValue(selected.Reference, out var parent))
        { expandedReports.Add(parent); }
        foreach (var item in Records.GetVisualDescendants().OfType<ListBoxItem>())
        {
            item.IsVisible = item.DataContext is not EvidenceRecord record
                || !supportingReports.TryGetValue(record.Reference, out var owner) || expandedReports.Contains(owner);
            if (item.DataContext is not EvidenceRecord primary) { continue; }
            foreach (var disclosure in item.GetVisualDescendants().OfType<Button>().Where(button =>
                string.Equals(button.Name, "SupportingFailureReports", StringComparison.Ordinal)))
            {
                var label = expandedReports.Contains(primary.Reference) ? "Hide supporting reports (2)" : "Show supporting reports (2)";
                disclosure.Content = label;
                Avalonia.Automation.AutomationProperties.SetName(disclosure, label + ": " + model.RecordStatement(primary));
            }
        }
    }

    private int GroupedReportCount => supportingReports.Count(pair => !expandedReports.Contains(pair.Value));
}
