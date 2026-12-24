using System.Xml.Linq;

using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed class ExactGrantsWindowContractTests
{
    [Fact]
    public void NativeShellSeparatesTypedInventoryFromLegacyPreferencesAndExposesNamedExactConfirmationControls()
    {
        var source = Read("ExactGrantsView.axaml");
        var document = XDocument.Parse(source);
        foreach (var binding in new[] { "RefreshCommand", "NextCommand", "InspectCommand", "RevokeCommand", "Inspection", "PermissionSearch", "PermissionType", "Message",
            "UriPatternInput", "AddUriRuleCommand", "RemoveUriRuleCommand", "ClearUriRulesCommand",
            "PreviewBatchCommand", "ConfirmBatchRemovalCommand", "BatchInspection",
            "ReadHistoryCommand", "NextHistoryCommand", "HistoryDisplayRows", "HistorySummary",
            "HistoryOutcomeFilter}", "SelectedHistoryInitiator", "HistoryReasonCodeFilter", "ClearHistoryFiltersCommand",
            "HistoryRetentionFilter}", "HistoryCommittedFromUtc", "HistoryCommittedUntilUtc", "HistoryDueFromUtc", "HistoryDueUntilUtc",
            "HistoryAuditCorrelationId", "HistoryApprovalFilter}", "HistoryApprovalId",
            "HistorySessionId", "HistoryRequestId", "HistoryTaskId",
            "HistoryMinimumOtherChanges", "HistoryMaximumOtherChanges",
            "HistoryMinimumOtherRequestedGrants", "HistoryMaximumOtherRequestedGrants",
            "FileAccessInspection", "NarrowFileAccessRuleCommand",
            "FileAccessRemovalInspection", "PreviewFileAccessRemovalCommand", "ConfirmFileAccessRemovalCommand",
            "CancelFileAccessRemovalCommand" })
        {
            var expression = "{Binding " + binding.TrimEnd('}');
            var control = document.Descendants().Where(element =>
                !string.Equals(element.Name.LocalName, "KeyBinding", StringComparison.Ordinal)).Single(element =>
                element.Attributes().Any(attribute => attribute.Value.StartsWith(expression + "}", StringComparison.Ordinal)
                    || attribute.Value.StartsWith(expression + ",", StringComparison.Ordinal)));
            control.Attribute("AutomationProperties.Name")!.Value.Should().NotBeNullOrWhiteSpace();
        }
        source.Should().Contain("Saved permissions don't guarantee an action is allowed now.")
            .And.Contain("{Binding InspectionOverview}").And.Contain("{Binding BatchOverview}")
            .And.Contain("Remove permission").And.NotContain("{Binding Reviewed}");
        var status = document.Descendants().Single(element =>
            string.Equals(element.Attribute("Text")?.Value, "{Binding Message}", StringComparison.Ordinal));
        status.Attribute("AutomationProperties.LiveSetting")!.Value.Should().Be("Polite");
        var lists = document.Descendants().Where(element =>
            string.Equals(element.Attribute("Classes")?.Value, "permission-rows", StringComparison.Ordinal)).ToArray();
        lists.Should().HaveCount(2).And.OnlyContain(element =>
            string.Equals(element.Name.LocalName, "ScrollableListBox", StringComparison.Ordinal)
            && string.Equals((string?)element.Attribute("SelectionMode"), "Multiple", StringComparison.Ordinal)
            && !string.IsNullOrWhiteSpace((string?)element.Attribute("AutomationProperties.Name")));
        document.Descendants().Where(element => string.Equals(element.Name.LocalName, "Button", StringComparison.Ordinal))
            .Should().Contain(element => (string?)element.Attribute("Click") == "OnReviewRowRemoval")
            .And.Contain(element => (string?)element.Attribute("Command") == "{Binding NarrowFileAccessRuleCommand}");
        document.Descendants().Single(element =>
            string.Equals(element.Attribute("ItemsSource")?.Value, "{Binding HistoryDisplayRows}", StringComparison.Ordinal))
            .Name.LocalName.Should().Be("ScrollableListBox");
        source.Should().Contain("SelectionMode=\"Multiple\"").And.NotContain("{Binding BatchReviewed}")
            .And.Contain("SelectionChanged=\"OnSelectionChanged\"");
        source.Should().NotContain("Saved status").And.NotContain("InventoryTroubleshooting")
            .And.NotContain("ShowRetainedHistory").And.NotContain("{Binding InventorySummary}")
            .And.NotContain("Watermark=");
        Read("App.ExactGrants.cs").Should().Contain("IExactGrantStore").And.Contain("ExactGrantControlAdmission");
        Read("SettingsView.axaml").Should().NotContain("Permission grants...").And.NotContain("InspectNetworkPermissionGrants")
            .And.NotContain("ItemsSource=\"{Binding PreapprovedUriPatterns}\"");
        Read("App.axaml.cs").Should().Contain("responseWindow.OpenPermissionGrants = () => exactGrants.Open()");
        Read("ExactGrantsWindowController.cs").Should().Contain("Dispatcher.UIThread.Invoke(WindowAdmitted)")
            .And.Contain("WindowAdmitted, logger");
    }

    private static string Read(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        {
            directory = directory.Parent;
        }
        if (directory is null) { throw new InvalidOperationException("The owned repository source root is unavailable."); }
        return File.ReadAllText(Path.Combine(directory.FullName, "src", "Kora", name));
    }
}