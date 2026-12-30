using System.Xml.Linq;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection("Host tracing")]
public sealed partial class SessionsViewModelTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConversationFailureRecordsTheKnownOperationAndStageWithoutGuessingCauseOrDuplicatingTheError(bool admissionDenied)
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync();
        var access = new WindowsSqliteSessionWorkspaceTests.Access { CanInspect = !admissionDenied };
        var sink = new WindowsSqliteEvidenceSink(fixture.Paths);
        sink.Initialize();
        var evidence = new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, fixture.Time,
            NullLogger<DurableEvidenceQuery>.Instance);
        var logger = new FailureLogger();
        var viewer = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(fixture, access), evidence, access, logger);
        try
        {
            await viewer.NextAsync();
            logger.Events.Should().ContainSingle();
            var entry = logger.Events[0];
            entry.Id.Should().Be(316);
            (entry.Properties["SessionOperation"]?.ToString()).Should().Be("NextPage");
            (entry.Properties["Stage"]?.ToString()).Should().Be(admissionDenied ? "Admission" : "Operation");
            (entry.Properties["Reason"]?.ToString()).Should().Be(admissionDenied ? "PrivateAccessUnavailable" : "Unknown");
            entry.Properties["ExceptionType"].Should().Be("InvalidOperationException");
            entry.Properties.Keys.Should().BeEquivalentTo("SessionOperation", "Stage", "Reason", "ExceptionType", "{OriginalFormat}");
        }
        finally { viewer.Close(); }
    }

    private sealed class FailureLogger : Microsoft.Extensions.Logging.ILogger<SessionsViewModel>
    {
        internal List<(int Id, Dictionary<string, object?> Properties)> Events { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId,
            TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            exception.Should().BeNull("only the exception type is admitted");
            if (state is IEnumerable<KeyValuePair<string, object?>> values)
            { Events.Add((eventId.Id, values.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal))); }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Closing_pending_passive_read_clears_late_records_and_never_changes_lifecycle_or_admits_work(bool next)
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync();
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var held = new HeldStore();
        var service = new SessionWorkspaceService(held, new(fixture.Tasks), access, NullLogger<SessionWorkspaceService>.Instance);
        var sink = new WindowsSqliteEvidenceSink(fixture.Paths);
        sink.Initialize();
        var evidence = new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, fixture.Time,
            NullLogger<DurableEvidenceQuery>.Instance);
        var viewer = new SessionsViewModel(service, evidence, access, NullLogger<SessionsViewModel>.Instance);
        if (next)
        {
            held.Completion.SetResult(new([], Guid.NewGuid()));
            await viewer.RefreshAsync();
            held.Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        var read = next ? viewer.NextAsync() : viewer.RefreshAsync();
        await viewer.RefreshAsync();
        held.Reads.Should().Be(next ? 2 : 1);
        viewer.Close();
        var disclosedAfterClose = false;
        viewer.PropertyChanged += (_, _) => disclosedAfterClose |= viewer.Sessions.Count != 0;
        held.Completion.SetResult(new([new(new(fixture.Request.SessionId, new(1), true), null)], null));
        await read;
        disclosedAfterClose.Should().BeFalse();
        viewer.Sessions.Should().BeEmpty();
        viewer.Detail.Should().BeEmpty();
        viewer.CanRead.Should().BeFalse();
        viewer.CanDone.Should().BeFalse();
        viewer.CanResume.Should().BeFalse();
        viewer.Status.Should().ContainAny("Sessions closed", "stopped before it finished");
        (await fixture.Tasks.ReadIncompleteAsync(10, fixture.Token)).Should().ContainSingle()
            .Which.Request.Should().Be(fixture.Request);
        held.ControlCalls.Should().Be(0);
        viewer.Close();
    }

    [WindowsFact]
    public async Task Privacy_denial_clears_old_rows_and_unaddressed_lifecycle_has_explicit_recovery()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync();
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var sink = new WindowsSqliteEvidenceSink(fixture.Paths);
        sink.Initialize();
        var evidence = new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, fixture.Time,
            NullLogger<DurableEvidenceQuery>.Instance);
        var viewer = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(fixture, access),
            evidence, access, NullLogger<SessionsViewModel>.Instance);
        await viewer.RefreshAsync();
        viewer.Sessions.Should().ContainSingle();
        var audits = fixture.Count("security_audit_events");
        await viewer.ChangeLifecycleAsync(active: false);
        viewer.Status.Should().Be("Sessions could not be read. The cause is unknown. No current list is confirmed. Refresh the session list before choosing another operation.");
        viewer.Sessions.Should().BeEmpty();
        fixture.Count("security_audit_events").Should().Be(audits);
        await viewer.RefreshAsync();
        access.CanInspect = false;
        await viewer.RefreshAsync();
        viewer.Status.Should().Be("Sessions could not be read. The cause is unknown. No current list is confirmed. Refresh the session list before choosing another operation.");
        viewer.Sessions.Should().BeEmpty();
        viewer.Detail.Should().BeEmpty();
        viewer.Close();
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("answered")]
    [InlineData("closed")]
    public async Task Native_exact_task_selection_inspection_and_separate_cancel_are_fresh_and_privacy_bound(string scenario)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var question = await WindowsSqliteTaskControlTests.WaitAsync(f);
        var access = new WindowsSqliteSessionWorkspaceTests.Access { CanControl = false };
        var sink = new WindowsSqliteEvidenceSink(f.Paths);
        sink.Initialize();
        var viewer = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(f, access),
            new(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
            access, NullLogger<SessionsViewModel>.Instance);
        await viewer.RefreshAsync();
        await viewer.SelectAsync(viewer.Sessions.Single());
        var before = await f.Tasks.ReadTaskAsync(f.Request.TaskId, f.Token);
        var audits = f.Count("security_audit_events");
        viewer.SelectTask(viewer.TaskRecords.Single());
        viewer.CanInspectTask.Should().BeTrue();
        viewer.CanCancelTask.Should().BeFalse();
        f.Count("security_audit_events").Should().Be(audits);
        await viewer.InspectTaskAsync();
        viewer.Detail.Should().Contain(f.Request.TaskId.Value.ToString("D"))
            .And.Contain(LocalVersionWait.Source).And.Contain(question.Key.QuestionId.Value.ToString("D"));
        viewer.CanCancelTask.Should().BeTrue();
        (await f.Tasks.ReadTaskAsync(f.Request.TaskId, f.Token)).Should().Be(before);
        if (scenario is "answered")
        {
            await f.RunAsync(() => f.Questions.SubmitAsync(question.Key, new(["show"]), RequestOrigin.LocalUi, f.Token));
        }
        if (scenario is "closed") { viewer.Close(); }
        await viewer.CancelTaskAsync();
        var actual = (await f.Tasks.ReadTaskAsync(f.Request.TaskId, f.Token))!;
        if (scenario is "cancel")
        {
            actual.State.Should().Be(HostTaskState.Cancelled);
            viewer.Status.Should().BeEmpty("a confirmed cancellation is routine");
        }
        else
        {
            actual.Should().Be(before);
            viewer.Detail.Should().BeEmpty();
            viewer.CanCancelTask.Should().BeFalse();
        }
        viewer.Close();
    }

    [Fact]
    public void Chat_keeps_passive_selection_and_explicit_review_without_exposing_internal_queries()
    {
        var source = Read("SessionInteractionView.axaml");
        var document = XDocument.Parse(source);
        source.Should().Contain("DynamicResource").And.Contain("AutomationProperties.Name")
            .And.Contain("Mark done").And.Contain("Restore session");
        document.Descendants().Should().NotContain(element => element.Name.LocalName == "WebView");
        var selectable = document.Descendants().Where(element => element.Name.LocalName is "SelectableTextBlock").ToArray();
        selectable.Where(element => !string.Equals((string?)element.Attribute("Text"), "{Binding AttentionText}", StringComparison.Ordinal))
            .Select(element => (string?)element.Attribute("Name")).Should().BeEquivalentTo(["ContentTitleText", "ContentReplyText"],
                "only the command title, reply and selected notification text are selectable, never a private review");
        selectable.Should().ContainSingle(element => (string?)element.Attribute("Text") == "{Binding AttentionText}")
            .Which.Ancestors().Should().Contain(element => (string?)element.Attribute("IsVisible") == "{Binding HasSelectedAttention}");
        var memory = Read("ChatMemoryView.axaml");
        memory.Should().Contain("ChatMemoryRows").And.Contain("InspectedMemoryText").And.Contain("ConfirmForget")
            .And.Contain("ChatMemoryReview").And.Contain("ConfirmQuestion").And.NotContain("MemoryDetail");
        XDocument.Parse(memory).Descendants().Should().NotContain(element => element.Attribute("MaxLength") != null,
            "complete inspected content and the reviewed question must not be truncated");
        foreach (var binding in new[] { "HistoryRequestId", "HistoryTaskId", "HistorySourceId" })
        {
            document.Descendants().Should().NotContain(element => string.Equals((string?)element.Attribute("Text"),
                "{Binding " + binding + ", Mode=TwoWay}", StringComparison.Ordinal));
        }
        memory.Should().NotContain("MemoryScopeIdentityFilter").And.NotContain("MemoryIdFilter");
        foreach (var binding in new[] { "ConversationRequestId", "ConversationTaskId" })
        {
            document.Descendants().Should().NotContain(element => string.Equals((string?)element.Attribute("Text"),
                "{Binding " + binding + ", Mode=TwoWay}", StringComparison.Ordinal));
        }
        foreach (var binding in new[] { "ConversationMinimumSequence", "ConversationMaximumSequence" })
        {
            document.Descendants().Should().NotContain(element => string.Equals((string?)element.Attribute("Text"),
                "{Binding " + binding + ", Mode=TwoWay}", StringComparison.Ordinal));
        }
        foreach (var property in new[] { "LocalEventSessionIdFilter", "LocalEventTaskIdFilter", "LocalEventSubjectIdFilter" })
        {
            document.Descendants().Should().NotContain(element => string.Equals((string?)element.Attribute("Text"),
                "{Binding " + property + "}", StringComparison.Ordinal));
        }
        foreach (var binding in new[] { "MemoryMinimumRevisionFilter", "MemoryMaximumRevisionFilter",
            "MemoryCreatedFromFilter", "MemoryCreatedUntilFilter" })
        {
            memory.Should().NotContain(binding);
            source.Should().NotContain(binding);
        }
        foreach (var binding in new[] { "LocalEventMinimumRevisionFilter", "LocalEventMaximumRevisionFilter",
            "LocalEventMinimumGenerationFilter", "LocalEventMaximumGenerationFilter",
            "LocalEventObservedFromUtcFilter", "LocalEventObservedUntilUtcFilter",
            "LocalEventExpiresFromUtcFilter", "LocalEventExpiresUntilUtcFilter" })
        {
            document.Descendants().Should().NotContain(element => string.Equals((string?)element.Attribute("Text"),
                "{Binding " + binding + "}", StringComparison.Ordinal));
        }
        var conversationQuery = document.Descendants().Single(element => element.Name.LocalName is "TextBox"
            && element.Attribute("Text")?.Value.Contains("ContentQuery", StringComparison.Ordinal) == true);
        conversationQuery.Attribute("MaxLength").Should().BeNull("shared lexical validation rejects invalid queries instead of UI truncation");
        conversationQuery.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanEditContentQuery}");
        source.Should().Contain("selection is passive").And.Contain("CanReadMemories").And.Contain("ReviewModelMemoryProposal")
            .And.Contain("NewConversation").And.Contain("ConfirmSessionRename").And.Contain("CancelSessionRename");
        source.Should().Contain("HistoryQuery").And.Contain("CanHistory").And.Contain("CanNextHistory")
            .And.Contain("They're read-only; you can't answer or approve anything here");
        var code = Read("SessionInteractionView.Reviews.cs");
        code.Should().Contain("SelectWorkRecord").And.Contain("Key.Escape").And.NotContain("SubmitAsync")
            .And.NotContain("ApproveAsync").And.NotContain("Clipboard").And.NotContain("Reasoner");
        Read("SessionsWindowController.cs").Should().Contain("PrivacyClosureRequested +=")
            .And.Contain("presentation?.Revoke()").And.Contain("SessionsRequested -=");
        Read("ResponseWindow.axaml.cs").Should().Contain("KeyModifiers.Control | KeyModifiers.Shift")
            .And.Contain("viewModel.ShowSessions()");
        Read("Program.cs").Should().Contain("ISessionWorkspaceStore>(interactions)");
        Read("App.axaml.cs").Should().Contain("sessionsWindow?.Dispose()");
        Read("DesktopSessionWorkspaceAccess.cs").Should().Contain("IsCapabilityAdmissionOpen").And.Contain("IsHandoffRecoveryRequired")
            .And.Contain("CanRevealPrivatePresentation").And.Contain("ControlRevision");
        Read("DesktopSessionWorkspaceAccess.cs").Should().Contain("OnPrivacyClosure").And.Contain("AdmissionRevision");
        source.Should().NotContain("Enqueue local version").And.NotContain("ClearQueue");
        code.Should().Contain("model.RefreshWorkAsync").And.NotContain("model.DispatchQueueAsync")
            .And.Contain("ClearHistorySearch.Click += (_, _) => { observedModel?.ClearHistorySearchInputs(); HistoryQuery.Focus(); }");
        Read("SessionsPresentationOwner.cs").Should().Contain("model.Close()")
            .And.Contain("surface.Close()").And.Contain("refresh.Stop()").And.Contain("refresh.Tick -= Refresh");
        source.Should().Contain("WorkRecords").And.Contain("QuestionHost").And.Contain("CanRemoveQueueEntry")
            .And.Contain("PendingCancellationEntries").And.Contain("ConversationWorkCheck");
    }

    private static string Read(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        {
            directory = directory.Parent;
        }
        return File.ReadAllText(Path.Combine(directory!.FullName, "src", "Kora", name));
    }

    private sealed class HeldStore : ISessionWorkspaceStore, ISessionHistoryStore
    {
        internal TaskCompletionSource<SessionHistoryPage> HistoryCompletion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int HistoryReads { get; private set; }
        public ValueTask<SessionHistoryPage> ReadHistoryAsync(HostId<SessionIdentity> session,
            SessionHistoryCursor? cursor, int limit, CancellationToken cancellationToken)
        {
            HistoryReads++;
            return cursor?.After == cursor?.Snapshot && cursor is not null
                ? ValueTask.FromResult(new SessionHistoryPage(session, cursor.Generation, false, cursor.Snapshot, [], null))
                : new(HistoryCompletion.Task);
        }
        public ValueTask<SessionHistoryEvent?> ReadHistoryEventAsync(HostId<SessionIdentity> session,
            Guid eventId, CancellationToken cancellationToken) => throw new NotSupportedException();
        internal TaskCompletionSource<SessionDispositionPreview> DispositionCompletion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal HostRequest? DispositionRequest { get; private set; }
        public ValueTask<SessionDispositionPreview> PreviewDispositionAsync(HostId<SessionIdentity> session,
            HostRevision expectedGeneration, long expectedMetadataRevision, CancellationToken cancellationToken)
        {
            DispositionRequest = HostActivity.RequireCurrent().Request;
            return new(DispositionCompletion.Task);
        }
        public ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview,
            Func<bool> canControl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<HostTaskObservation?> ReadTaskAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public ValueTask<HostTaskObservation> CancelWaitingTaskAsync(HostRequest control, HostTaskCancellationTarget target,
            Func<bool> canControl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public ValueTask<HostTaskRecord> RecordControlIntentAsync(HostRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        internal TaskCompletionSource<SessionPage<SessionWorkspaceEntry>> Completion { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Reads { get; private set; }
        internal int ControlCalls { get; private set; }

        public ValueTask<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit, CancellationToken cancellationToken)
        {
            Reads++;
            return new(Completion.Task);
        }
        public ValueTask<SessionWorkspaceEntry> CreateNamedSessionAsync(HostRequest request, SessionName name,
            Func<bool> canControl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> RenameSessionAsync(HostRequest request, HostRevision expectedGeneration,
            long expectedMetadataRevision, SessionName name, Func<bool> canControl, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public ValueTask<SessionPage<HostQuestionRecord>> ReadQuestionPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public ValueTask<SessionPage<HostTaskRecord>> ReadTaskPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public ValueTask<WorkSessionAuthorization> ChangeIdleLifecycleAsync(HostRequest request, HostRevision expectedGeneration, bool active,
            Func<bool> canControl, CancellationToken cancellationToken)
        {
            ControlCalls++;
            throw new NotSupportedException();
        }
    }
}
