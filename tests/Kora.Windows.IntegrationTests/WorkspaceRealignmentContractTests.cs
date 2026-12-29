using System.Xml.Linq;

using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed class WorkspaceRealignmentContractTests
{
    [Theory]
    [InlineData("SessionInteractionView.axaml")]
    [InlineData("CompactSessionWindow.axaml")]
    public void NormalConversationRetainsContentSearchWithoutEngineeringQueries(string file)
    {
        var controls = Names(file);
        if (file is "SessionInteractionView.axaml")
        {
            controls.Should().Contain(["ContentQuery", "PreviousContentMatch", "NextContentMatch", "SubmitMessage",
                "HistoryQuery", "SearchHistory", "ToggleSessionSearch"]);
            controls.Should().NotContain(["ManageSessions", "ListQuery", "SearchSessionNames", "ListSearchKind",
                "SearchList", "ClearContentSearch", "CancelContentSearch", "ReadExactRetention"]);
        }
        else
        {
            controls.Should().Contain(["ConversationQuery", "ConversationRole", "SearchConversation",
                "ReadConversation", "ConversationSearchResults", "SubmitConversation",
                "ConversationSubmittedFrom", "ConversationSubmittedThrough", "ConversationTaskState"]);
        }
        controls.Where(name => name.StartsWith("ConversationMinimum", StringComparison.Ordinal)
            || name.StartsWith("ConversationMaximum", StringComparison.Ordinal)
            || name is "ConversationRequestId" or "ConversationTaskId" or "ConversationOutcome" or "ConversationReason").Should().BeEmpty();
    }

    [Fact]
    public void SessionsRetainsExistingWorkInspectionAndCancellationWithoutDiagnosticAdmission()
    {
        var controls = Names("SessionInteractionView.axaml");
        controls.Should().Contain(["HistoryKind", "HistoryTaskState", "HistoryDecision",
            "HistoryQuestionStatus", "HistoryAnswerChannel"]);
        controls.Should().Contain(["ReadQueue", "InspectWork", "CancelQueueEntry", "RemoveQueueEntry",
            "ReviewPendingCancellation", "ConfirmPendingCancellation", "DiscardPendingCancellation"]);
        controls.Where(name => name.StartsWith("Enqueue", StringComparison.Ordinal)
            || name.Contains("DiagnosticsPlan", StringComparison.Ordinal)
            || name.Contains("QueueMove", StringComparison.Ordinal)
            || name.Contains("ExpiredRequeue", StringComparison.Ordinal)
            || name.StartsWith("ListMinimum", StringComparison.Ordinal)
            || name.StartsWith("ListMaximum", StringComparison.Ordinal)
            || name is "ClearQueue" or "DispatchQueue" or "PauseQueue" or "ResumeQueue" or "QueuePrerequisites" or "QueueCapabilities"
                or "NoQueuePrerequisite" or "MoveQueueUp" or "MoveQueueDown" or "HistoryRequestId" or "HistoryTaskId"
                or "LocalEventTaskIdFilter" or "LocalEventQueueProfileFilter").Should().BeEmpty();
        var settings = XDocument.Load(Source("SettingsView.axaml"));
        settings.Descendants().Attributes().Should().NotContain(attribute =>
            attribute.Value.Contains("QueueConfiguration", StringComparison.Ordinal)
            || attribute.Value.Contains("SelectedQueuePending", StringComparison.Ordinal)
            || attribute.Value.Contains("SelectedQueueSlots", StringComparison.Ordinal)
            || attribute.Value.Contains("SelectedQueueLifetime", StringComparison.Ordinal)
            || attribute.Value.Contains("SelectedQueueActiveBudget", StringComparison.Ordinal));
        File.ReadAllText(Source("Program.cs")).Should()
            .Contain("ActivatorUtilities.CreateInstance<SessionQueueConfigurationService>(provider)")
            .And.Contain("configuration.Observe()").And.Contain("configuration.HoldUnavailable()")
            .And.Contain("configuration: provider.GetRequiredService<SessionQueueConfigurationService>()");
    }

    [Fact]
    public void AttachmentCatalogueRetainsMeaningfulSizeTypeAndFindWithoutEngineeringPredicates()
    {
        var controls = Names("AttachmentCatalogueView.axaml");
        controls.Should().Contain(["AttachmentMediaType", "AttachmentMinimumBytes", "AttachmentMaximumBytes",
            "AttachmentPageOrder", "MetadataDetails", "MetadataFindQuery", "OpenExact"]);
        controls.Where(name => name is "AttachmentDigest" or "AttachmentMetadataText"
            or "AttachmentFileSourceId" or "AttachmentFileRevisionId" or "AttachmentFileItemId"
            or "AttachmentObservationSource" or "AttachmentDeviceProfile" or "AttachmentCapturedFrom"
            or "AttachmentCapturedUntil" or "AttachmentGenerationRelationship"
            || name.StartsWith("AttachmentMinimumSession", StringComparison.Ordinal)
            || name.StartsWith("AttachmentMaximumSession", StringComparison.Ordinal)
            || name.StartsWith("AttachmentMinimumCaptured", StringComparison.Ordinal)
            || name.StartsWith("AttachmentMaximumCaptured", StringComparison.Ordinal)
            || name.StartsWith("AttachmentMinimumStorage", StringComparison.Ordinal)
            || name.StartsWith("AttachmentMaximumStorage", StringComparison.Ordinal)).Should().BeEmpty();
        Names("SharedSkillSourcesView.axaml").Should().NotContain("SharedRevisionDigest");
        Names("ResponseWindow.axaml").Should().NotContain("WorkActivity");
    }

    [Fact]
    public void ActivityHistoryOffersScopedSearchAndPageDetailsInsteadOfEngineeringQueryFields()
    {
        var view = XDocument.Load(Source("EvidenceView.axaml"));
        var controls = Names(view);
        controls.Should().Contain(["ScopeChoice", "ScopeSearch", "TimePeriod", "Level", "AuditResult",
            "SearchText", "ResetFilters", "Search", "SearchStatus", "VisibleRecords", "Records", "Next",
            "RecordCopyReview", "RecordCopyStatement", "ConfirmRecordCopy", "CancelRecordCopy"]);
        Control("SearchText").Attribute("Text")?.Value.Should().Be("{Binding SafeText}");
        Control("Records").Attribute("ItemsSource")?.Value.Should().Be("{Binding Records}");
        Control("Records").Attribute("SelectedItem")?.Value.Should().Be("{Binding SelectedRecord, Mode=OneWay}");
        Control("Next").Attribute("IsEnabled")?.Value.Should().Be("{Binding CanNext}");
        Control("RecordCopyReview").Attribute("IsVisible")?.Value.Should().Be("False");
        controls.Should().NotIntersectWith(["RawData", "EvidenceBody", "LiteralQuery", "FindFirst", "FindNext",
            "FindPrevious", "ClearLiteral", "FindOutcome", "LiteralMatch", "AskEvidence", "EvidenceAnswerPanel"]);
        controls.Should().NotIntersectWith(["SpanId", "TraceSource", "TraceSourceVersion",
            "ActivityName", "ActivityKind", "TraceFlags", "ParentSpanId", "OperationOutcome",
            "FromAuditSequence", "UntilAuditSequence", "FromDueUtc", "UntilDueUtc"]);

        XElement Control(string name) => view.Descendants().Single(element =>
            element.Attributes().Any(attribute => string.Equals(attribute.Name.LocalName, "Name", StringComparison.Ordinal)
                && string.Equals(attribute.Value, name, StringComparison.Ordinal)));
    }

    [Fact]
    public void EveryTaskbarWindowShowsTheKoraIcon()
    {
        var directory = Path.GetDirectoryName(Source("App.axaml"))!;
        var windows = Directory.EnumerateFiles(directory, "*.axaml", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(file => (File: Path.GetFileName(file), Root: XDocument.Load(file).Root!))
            .Where(window => string.Equals(window.Root.Name.LocalName, "Window", StringComparison.Ordinal)
                && !string.Equals(window.Root.Attribute("ShowInTaskbar")?.Value, "False", StringComparison.Ordinal))
            .ToArray();

        windows.Should().Contain(window => string.Equals(window.File, "ResponseWindow.axaml", StringComparison.Ordinal));
        windows.Where(window => !string.Equals(window.Root.Attribute("Icon")?.Value, "/Assets/Kora.ico", StringComparison.Ordinal))
            .Select(window => window.File).Should().BeEmpty();
    }

    private static string[] Names(string file) => Names(XDocument.Load(Source(file)));

    private static string[] Names(XDocument view) => view.Descendants()
        .Attributes().Where(attribute => string.Equals(attribute.Name.LocalName, "Name", StringComparison.Ordinal))
        .Select(attribute => attribute.Value).ToArray();

    private static string Source(string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Kora.slnx")))
        { directory = directory.Parent; }
        return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("The source root is unavailable."),
            "src", "Kora", file);
    }
}
