using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Authorization;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed partial class EvidencePresentationTests
{
    private static readonly string[] RetiredControls =
        ["RawData", "EvidenceBody", "LiteralQuery", "FindFirst", "FindNext", "FindPrevious",
            "FindOutcome", "LiteralMatch", "AskEvidence", "EvidenceAnswerPanel"];
    private static readonly string[] Levels = ["Trace", "Debug", "Information", "Warning", "Error", "Critical"];
    private static readonly bool[] LinkedPages = [false, true];
    private static readonly string[] StatementActions = ["session.retention.archive", "session.title.placeholder", "session.title.placeholder",
        "session.create.logon-startup-control", "session.create.audio-control", "session.provider-profile", "session.provider-profile"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AChangedScopeInventoryOrRevokedAdmissionRejectsTheInFlightChoicePage(bool revoked) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var page = await f.Store.ReadMetadataPageAsync(null, 50, f.Token);
            var store = new ScopeStore();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var service = new SessionWorkspaceService(store, new(f.Tasks), access, NullLogger<SessionWorkspaceService>.Instance);
            var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(new Reader(EvidenceSource.Log)),
                () => access.CanInspect, NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log,
                accessRevision: () => access.ControlRevision);
            viewer.BindScopes(service);
            viewer.SessionFilter = f.Request.SessionId.Value.ToString("D");
            viewer.ScopeSearch = "Test conversation";
            try
            {
                var loading = viewer.LoadInitialScopesAsync();
                store.Reads.Should().Be(1);
                if (revoked) { access.CanInspect = false; access.ControlRevision++; }
                else { store.NotifyChanged(); }
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                store.Completion.SetResult(page);
                await loading;
                viewer.ScopeChoices.Should().NotContain(choice => string.Equals(choice.Label, "Test conversation", StringComparison.Ordinal));
                viewer.CanLoadMoreScopes.Should().BeTrue();
                if (revoked)
                {
                    viewer.SelectedScope.Session.Should().BeNull();
                    viewer.ScopeSearch.Should().BeEmpty();
                }
                else
                {
                    viewer.SelectedScope.Session.Should().Be(f.Request.SessionId);
                    viewer.SelectedScope.Contextual.Should().BeTrue();
                    viewer.ScopeSearch.Should().Be("Test conversation");
                }
            }
            finally { viewer.Close(); }
        });

    [WindowsFact]
    public Task AnEmptyVisibleScopePageKeepsCanonicalContinuationAndExplicitPagingAvailable() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var store = new ScopeStore();
            var entries = Enumerable.Range(1, 50).Select(index => ScopeEntry(index, "Audio control")).ToArray();
            store.Completion.SetResult(new([.. entries], entries[^1].Authority.SessionId.Value));
            var service = new SessionWorkspaceService(store, new(f.Tasks),
                new WindowsSqliteSessionWorkspaceTests.Access(), NullLogger<SessionWorkspaceService>.Instance);
            var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(new Reader(EvidenceSource.Log)),
                () => true, NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
            viewer.BindScopes(service);
            try
            {
                await viewer.LoadInitialScopesAsync();
                viewer.ScopeChoices.Should().NotContain(choice => choice.Session != null);
                viewer.CanLoadMoreScopes.Should().BeTrue();
                viewer.ScopeLoadLabel.Should().Be("Load more sessions");
                store.Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
                var next = ScopeEntry(51, "Project planning");
                store.Completion.SetResult(new([next], null));
                await viewer.LoadScopesAsync();
                store.After.Should().Be(entries[^1].Authority.SessionId.Value);
                viewer.ScopeChoices.Single(choice => choice.Session is not null).Session.Should().Be(next.Authority.SessionId);
                viewer.CanLoadMoreScopes.Should().BeFalse();
            }
            finally { viewer.Close(); }
        });

    [WindowsFact]
    public Task ALeaseFailureInScopeLoadingKeepsReloadAvailableAndNamesTheActualRecoveryControl() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var store = new ScopeStore();
            store.Completion.SetException(new StorageLeaseTimeoutException(new IOException("test lease")));
            var service = new SessionWorkspaceService(store, new(f.Tasks),
                new WindowsSqliteSessionWorkspaceTests.Access(), NullLogger<SessionWorkspaceService>.Instance);
            var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(new Reader(EvidenceSource.Log)),
                () => true, NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
            viewer.BindScopes(service);
            try
            {
                await viewer.LoadInitialScopesAsync();
                viewer.Status.Should().Contain("saved records are still in use").And.Contain("Choose Load sessions");
                viewer.CanLoadMoreScopes.Should().BeTrue();
                viewer.ScopeChoices.Should().NotContain(choice => choice.Session != null);
                viewer.Records.Should().BeEmpty();
            }
            finally { viewer.Close(); }
        });

    private static SessionWorkspaceEntry ScopeEntry(int index, string name)
    {
        var session = new HostId<SessionIdentity>(Guid.Parse($"00000000-0000-0000-0000-{index:D12}"));
        return new(new(session, new(1), true), new(session, new(1), new(name)));
    }

    [WindowsFact]
    public Task ScopeChoicesUseCanonicalConversationVisibilityWithoutReclassifyingOrRemovingEvidence() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync(named: false);
            var emptyUnnamed = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true, named: false);
            var unnamedWithContent = f.Request.SessionId;
            await WindowsSqliteConversationTests.Save(f,
                await f.Store.ReadConversationDraftAsync(unnamedWithContent, f.Token), "test draft");
            var service = new SessionWorkspaceService(f.Store, new(f.Tasks),
                new WindowsSqliteSessionWorkspaceTests.Access(), NullLogger<SessionWorkspaceService>.Instance);
            var hiddenAudio = await service.CreateAsync(new("Audio control"), RequestOrigin.LocalUi, f.Token);
            var audioWithContent = await service.CreateAsync(new("Audio control"), RequestOrigin.LocalUi, f.Token);
            await WindowsSqliteConversationTests.Save(f,
                await f.Store.ReadConversationDraftAsync(audioWithContent.Authority.SessionId, f.Token), "test draft");
            var hiddenStartup = await service.CreateAsync(new("Startup at sign-in"), RequestOrigin.LocalUi, f.Token);
            await service.ChangeLifecycleAsync(hiddenStartup.Authority.SessionId, hiddenStartup.Authority.Generation,
                false, RequestOrigin.LocalUi, f.Token);
            var ordinary = await service.CreateAsync(new("Project planning"), RequestOrigin.LocalUi, f.Token);
            var done = await service.CreateAsync(new("Finished conversation"), RequestOrigin.LocalUi, f.Token);
            await service.ChangeLifecycleAsync(done.Authority.SessionId, done.Authority.Generation, false, RequestOrigin.LocalUi, f.Token);
            var eventHost = new HostRequest(new(Guid.NewGuid()), hiddenAudio.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
            var record = new EvidenceRecord(new(EvidenceSource.Log, new(Guid.NewGuid())), DateTimeOffset.UtcNow, null,
                EvidenceSegmentStatus.Present, eventHost, null, null, null, "Information", "Test", 1,
                "A system control event was recorded.", new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), null, null, []);
            var reader = new Reader(EvidenceSource.Log, [record]);
            var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
            viewer.BindScopes(service);
            var window = new EvidenceWindow(viewer) { Width = 768, Height = 900 };
            window.Show();
            try
            {
                var audits = f.Count("security_audit_events");
                await viewer.LoadInitialScopesAsync();
                SessionListSearchPage canonical;
                using (HostActivity.BeginRoot(f.Request, HostActivityLayer.Desktop, HostOperation.Evidence))
                {
                    canonical = await service.SearchListAsync(SessionListSearchKind.Browse,
                        SessionListFilter.All, string.Empty, null, 50, f.Token);
                }
                var choices = viewer.ScopeChoices.Where(choice => choice.Session is not null).ToArray();
                choices.Select(choice => choice.Session!.Value).Should()
                    .BeEquivalentTo(canonical.Records.Select(entry => entry.Authority.SessionId));
                choices.Select(choice => choice.Session).Should().NotContain(emptyUnnamed)
                    .And.NotContain(hiddenAudio.Authority.SessionId).And.NotContain(hiddenStartup.Authority.SessionId);
                choices.Single(choice => choice.Session == unnamedWithContent).Label.Should().Be(Kora.Core.Hosting.SessionName.Default);
                choices.Single(choice => choice.Session == audioWithContent.Authority.SessionId).Label.Should().Be("Audio control",
                    "a name alone does not exclude a conversation that the canonical service lists");
                choices.Single(choice => choice.Session == ordinary.Authority.SessionId).Archived.Should().BeFalse();
                choices.Single(choice => choice.Session == done.Authority.SessionId).Archived.Should().BeTrue();
                viewer.ScopeChoices.Single(choice => choice.Application).Label.Should().Be("Application only");
                viewer.ScopeChoices.Count(choice => choice.Application).Should().Be(1);
                await viewer.SearchAsync();
                viewer.Records.Should().ContainSingle().Which.Should().Be(record,
                    "scope choices do not remove system-session evidence from All activity");
                viewer.SelectedScope = viewer.ScopeChoices.Single(choice => choice.Application);
                await viewer.SearchAsync();
                reader.LastQuery!.ApplicationOnly.Should().BeTrue();
                reader.LastQuery.SessionId.Should().BeNull();
                viewer.Records.Should().BeEmpty("session-linked system records are not application-only records");
                f.Count("security_audit_events").Should().Be(audits);
            }
            finally { window.Close(); }
        });

    [WindowsFact]
    public Task ScopePagingUsesCanonicalContinuationAndInvalidationPreservesExactFilterWithoutStaleChoices() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var service = new SessionWorkspaceService(f.Store, new(f.Tasks),
                new WindowsSqliteSessionWorkspaceTests.Access(), NullLogger<SessionWorkspaceService>.Instance);
            for (var index = 0; index < 51; index++)
            { await service.CreateAsync(new("Page entry"), RequestOrigin.LocalUi, f.Token); }
            var reader = new Reader(EvidenceSource.Log);
            var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
            viewer.BindScopes(service);
            try
            {
                await viewer.LoadInitialScopesAsync();
                viewer.CanLoadMoreScopes.Should().BeTrue();
                viewer.ScopeLoadLabel.Should().Be("Load more sessions");
                viewer.ScopeChoices.Count(choice => choice.Session is not null).Should().Be(50);
                var selected = viewer.ScopeChoices.First(choice => string.Equals(choice.Label, "Page entry", StringComparison.Ordinal));
                viewer.SelectedScope = selected;
                viewer.ScopeSearch = "Page entry";
                await viewer.LoadScopesAsync();
                viewer.ScopeChoices.Count(choice => choice.Session is not null).Should().Be(51);
                viewer.ScopeChoices.Where(choice => choice.Session is not null).Select(choice => choice.Session).Should().OnlyHaveUniqueItems();
                viewer.CanLoadMoreScopes.Should().BeFalse();
                viewer.SelectedScope.Session.Should().Be(selected.Session);
                await service.RenameAsync(selected.Session!.Value, new(1), 1, new("Renamed page entry"), RequestOrigin.LocalUi, f.Token);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                viewer.SessionFilter.Should().Be(selected.Session.Value.Value.ToString("D"));
                viewer.SelectedScope.Session.Should().Be(selected.Session);
                viewer.SelectedScope.Contextual.Should().BeTrue();
                viewer.ScopeChoices.Should().NotContain(choice => string.Equals(choice.Label, "Page entry", StringComparison.Ordinal));
                viewer.CanLoadMoreScopes.Should().BeTrue();
                viewer.ScopeLoadLabel.Should().Be("Load sessions");
                viewer.ScopeSearch.Should().Be("Page entry");
                await viewer.LoadInitialScopesAsync();
                viewer.SelectedScope.Label.Should().Be("Renamed page entry");
                viewer.SelectedScope.Contextual.Should().BeFalse();
                reader.Calls.Should().Be(0, "session choices, searches and invalidations do not read evidence");
            }
            finally { viewer.Close(); }
        });

    [Theory]
    [InlineData(390, 1)]
    [InlineData(1000, 7)]
    public Task AuditStatementsIdentifyTheEventOnTheFirstPageWithoutASelectionOrRequestDetour(int width, int count) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var records = StatementActions.Take(count).Select((action, index) => new EvidenceRecord(
                new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())), DateTimeOffset.UtcNow.AddMinutes(-index), null,
                EvidenceSegmentStatus.Present, HostRequest.Create(RequestOrigin.LocalUi), null, null, null, null, null, null, null,
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal),
                new(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval, action,
                    index == 6 ? SecurityAuditOutcome.Requested : SecurityAuditOutcome.Succeeded,
                    index == 0 ? SecurityAuditInitiator.System : SecurityAuditInitiator.TypedCommand, Guid.NewGuid().ToString("D")),
                null, [])).ToArray();
            var reader = new Reader(EvidenceSource.AuthorityAudit, records);
            var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.AuthorityAudit);
            var window = new EvidenceWindow(viewer) { Width = width, Height = 1100 };
            window.Show();
            try
            {
                await viewer.SearchAsync();
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                viewer.SelectedRecord.Should().BeNull();
                viewer.Records.Should().HaveCount(count);
                var list = window.FindControl<ListBox>("Records")!;
                foreach (var record in records)
                {
                    var row = list.ContainerFromItem(record)!;
                    var text = row.GetVisualDescendants().OfType<TextBlock>().Single(block => string.Equals(block.Name, "RecordStatement", StringComparison.Ordinal));
                    text.Text.Should().Be(viewer.RecordStatement(record));
                    text.IsEffectivelyVisible.Should().BeTrue();
                    text.TextLayout.Width.Should().BeLessThanOrEqualTo(text.Bounds.Width + 0.5);
                    text.TextLayout.Height.Should().BeLessThanOrEqualTo(text.Bounds.Height + 0.5);
                    text.Text.Should().NotContain("session.").And.NotContain("recorded as successful")
                        .And.NotContain(record.Audit!.TargetId);
                    row.GetVisualDescendants().OfType<HyperlinkButton>().Should().NotContain(link =>
                        link.IsEffectivelyVisible && (string.Equals(link.Content as string, "This request", StringComparison.Ordinal)
                            || string.Equals(link.Content as string, "Matching request records", StringComparison.Ordinal)));
                    row.GetVisualDescendants().OfType<Expander>().Should().BeEmpty();
                }
                viewer.RecordStatement(records[0]).Should().StartWith("Kora automatically archived a conversation.");
                if (count == 7)
                {
                    viewer.RecordStatement(records[1]).Should().Be("Kora created a new conversation with a temporary name.");
                    viewer.RecordStatement(records[3]).Should().Contain("startup settings");
                    viewer.RecordStatement(records[4]).Should().Contain("audio controls");
                    viewer.RecordStatement(records[5]).Should().Contain("Kora changed a conversation's AI settings")
                        .And.Contain("changed values aren't included");
                    viewer.RecordStatement(records[6]).Should().Contain("requested").And.NotContain("Kora changed");
                }
                viewer.ActivityStatus.Should().BeEmpty("the visible/loaded indicator owns the count");
                list.SelectedItem = records[0];
                window.UpdateLayout();
                window.FindControl<ScrollViewer>("SelectedDetailsViewport").Should().BeNull();
                reader.Calls.Should().Be(1);
            }
            finally { window.Close(); }
        });

    [WindowsFact]
    public Task ArchiveNameMatchesOnlyTheAffectedSessionAndRetiresOnRenameOrPrivateRevocation() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            var session = new HostId<SessionIdentity>(Guid.Parse("5934a3f1-5c41-4cf3-9509-4cd9e44d33fc"));
            f.Request = new(new(Guid.NewGuid()), session, new(Guid.NewGuid()), RequestOrigin.LocalUi, new(Guid.NewGuid()));
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var workspace = new SessionWorkspaceService(f.Store, new(f.Tasks), access, NullLogger<SessionWorkspaceService>.Instance);
            await workspace.RenameAsync(session, new(1), 1, new("Project planning"), RequestOrigin.LocalUi, f.Token);
            var duplicate = await workspace.CreateAsync(new("Project planning"), RequestOrigin.LocalUi, f.Token);
            var archived = await workspace.CreateAsync(new("Project planning"), RequestOrigin.LocalUi, f.Token);
            await workspace.ChangeLifecycleAsync(archived.Authority.SessionId, archived.Authority.Generation, false, RequestOrigin.LocalUi, f.Token);
            var host = HostRequest.Create(RequestOrigin.LocalUi);
            var record = new EvidenceRecord(new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())), DateTimeOffset.UtcNow, null,
                EvidenceSegmentStatus.Present, host, null, null, null, null, null, null, null,
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal),
                new(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval, "session.retention.archive",
                    SecurityAuditOutcome.Succeeded, SecurityAuditInitiator.System, host.TaskId.Value.ToString("D")),
                null, [], AuthorityProvenance: new(1, "authority_audit", 1, new string('a', 64),
                    new string('b', 32), new string('c', 16), new(1), new(1), null, null, null, null, null,
                    [new("session", session.Value.ToString("D"), 2, new string('d', 64))]));
            var reader = new Reader(EvidenceSource.AuthorityAudit, [record]);
            var admitted = true;
            long revision = 1;
            var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => admitted,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.AuthorityAudit,
                accessRevision: () => revision);
            viewer.BindScopes(workspace);
            await viewer.LoadInitialScopesAsync();
            var window = new EvidenceWindow(viewer) { Width = 768, Height = 900 };
            window.Show();
            try
            {
                await viewer.SearchAsync();
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                var choices = viewer.ScopeChoices.ToArray();
                choices.Where(choice => choice.Session is not null).Select(choice => choice.Session).Should().OnlyHaveUniqueItems();
                choices.Count(choice => string.Equals(choice.Label, "Project planning", StringComparison.Ordinal)).Should().Be(3, "names never merge distinct sessions");
                choices.Where(choice => choice.IsHeading).Select(choice => choice.Label).Should()
                    .Equal("Active sessions", "Done sessions");
                var scope = window.FindControl<Avalonia.Controls.Primitives.ToggleButton>("ScopeChoice")!;
                scope.IsChecked = true;
                await window.View.ScopePickerOperation;
                var options = window.FindControl<ListBox>("ScopeOptions")!;
                window.UpdateLayout();
                foreach (var heading in choices.Where(choice => choice.IsHeading))
                {
                    var container = options.ContainerFromItem(heading)!;
                    container.IsEnabled.Should().BeFalse();
                    container.Focusable.Should().BeFalse();
                    var before = viewer.SelectedScope;
                    viewer.SelectedScope = heading;
                    viewer.SelectedScope.Should().BeSameAs(before);
                }
                scope.IsChecked = false;
                choices.Single(choice => choice.Session == duplicate.Authority.SessionId).Archived.Should().BeFalse();
                choices.Single(choice => choice.Session == archived.Authority.SessionId).Archived.Should().BeTrue();
                string Statement() => window.FindControl<ListBox>("Records")!.ContainerFromItem(record)!
                    .GetVisualDescendants().OfType<TextBlock>().Single(text => string.Equals(text.Name, "RecordStatement", StringComparison.Ordinal)).Text!;
                Statement().Should().Be("Kora automatically archived a conversation. Current name: Project planning.");
                host.SessionId.Should().NotBe(session);
                AuditRecordDetails.Create(record).References.Should().Contain("Affected conversation: " + session.Value.ToString("D"));
                foreach (var id in new[] { host.SessionId.Value.ToString("D"), "not-an-id" })
                {
                    var wrong = record with { AuthorityProvenance = record.AuthorityProvenance! with
                        { Changes = [new("session", id, 2, new string('d', 64))] } };
                    viewer.RecordStatement(wrong).Should().Be("Kora automatically archived a conversation.");
                }
                var ambiguous = record with { AuthorityProvenance = record.AuthorityProvenance! with
                    { Changes = [.. record.AuthorityProvenance.Changes, new("session", host.SessionId.Value.ToString("D"), 1, new string('d', 64))] } };
                viewer.RecordStatement(ambiguous).Should().NotContain("Project planning");
                revision++;
                viewer.RecordStatement(record).Should().NotContain("Project planning");
                revision--;
                await workspace.RenameAsync(session, new(1), 2, new("Renamed project"), RequestOrigin.LocalUi, f.Token);
                window.UpdateLayout();
                Statement().Should().Be("Kora automatically archived a conversation.");
                reader.Calls.Should().Be(1, "renaming does not trigger another evidence or metadata query");
                viewer.RetirePresentation();
                await viewer.LoadInitialScopesAsync();
                await viewer.SearchAsync();
                viewer.RecordStatement(record).Should().Contain("Current name: Renamed project").And.NotContain("Project planning");
                scope.IsChecked = true;
                await window.View.ScopePickerOperation;
                window.FindControl<TextBox>("ScopeSearch")!.Focus(NavigationMethod.Tab).Should().BeTrue();
                window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                viewer.SelectedScope.IsHeading.Should().BeFalse();
                scope.IsChecked = false;
                admitted = false;
                viewer.RecordStatement(record).Should().NotContain("Renamed project");
                viewer.RefreshPresentationAdmission();
                viewer.Records.Should().BeEmpty();
            }
            finally { window.Close(); }
        });

    [Theory]
    [InlineData("single", false)]
    [InlineData("matching", true)]
    [InlineData("same-id", false)]
    [InlineData("different-session", false)]
    [InlineData("different-source", false)]
    [InlineData("different-trace", false)]
    public Task RelatedEventActionRequiresADistinctLoadedRecordInTheExactSourceSessionAndTrace(string scenario, bool offered) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var host = HostRequest.Create(RequestOrigin.LocalUi);
            var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                ActivityTraceFlags.Recorded, "Kora.Application", "1", "session.request", ActivityKind.Internal);
            var record = new EvidenceRecord(new(EvidenceSource.Log, new(Guid.NewGuid())), DateTimeOffset.UtcNow, null,
                EvidenceSegmentStatus.Present, host, trace, null, null, "Error", "Kora.App", 102, "{Operation} failed.",
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
                { ["Operation"] = new(EvidenceValueKind.Text, "Applying confirmed manual startup presentation") }, null, null, []);
            var other = record with { Reference = new(EvidenceSource.Log, new(Guid.NewGuid())) };
            other = scenario switch
            {
                "same-id" => record,
                "different-session" => other with { Host = HostRequest.Create(RequestOrigin.LocalUi) },
                "different-source" => other with { Reference = new(EvidenceSource.Span, new(Guid.NewGuid())) },
                "different-trace" => other with { Trace = trace with { TraceId = new string('c', 32) } },
                _ => other,
            };
            var reader = new Reader(EvidenceSource.Log, string.Equals(scenario, "single", StringComparison.Ordinal) ? [record] : [record, other]);
            var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
            var window = new EvidenceWindow(viewer) { Width = 768, Height = 900 };
            window.Show();
            try
            {
                await viewer.SearchAsync();
                var list = window.FindControl<ListBox>("Records")!;
                list.SelectedItem = record;
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                viewer.OffersTrace(record).Should().Be(offered);
                var row = list.ContainerFromItem(record)!;
                row.GetVisualDescendants().OfType<HyperlinkButton>().Should().BeEmpty();
                var logs = row.GetVisualDescendants().OfType<Button>().Single(action => string.Equals(action.Name, "RecordLogs", StringComparison.Ordinal));
                logs.IsEffectivelyVisible.Should().BeTrue();
                logs.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single().Data.Should()
                    .BeSameAs(Kora.Controls.WorkbenchIcons.Logs);
                row.GetVisualDescendants().OfType<Button>().Single(action => string.Equals(action.Name, "RecordMenu", StringComparison.Ordinal))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                row.ContextMenu!.Items.OfType<MenuItem>().Count(action => string.Equals(action.Header as string,
                    "View events for this operation", StringComparison.Ordinal)).Should().Be(offered ? 1 : 0);
                row.ContextMenu.Close();
                reader.Calls.Should().Be(1, "link admission uses the loaded page, not eager reads");
            }
            finally { window.Close(); }
        });

    [Theory]
    [InlineData("complete-same-set", false)]
    [InlineData("other-operation", true)]
    [InlineData("more-pages", true)]
    [InlineData("last-page", true)]
    [InlineData("date-filter", true)]
    [InlineData("already-scoped", false)]
    public Task OperationActionExplainsItsScopeAndAvoidsKnownCompleteRepeats(string scenario, bool offered) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var host = HostRequest.Create(RequestOrigin.LocalUi);
            var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                ActivityTraceFlags.Recorded, "Kora.Application", "1", "session.request", ActivityKind.Internal);
            var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ConfigurationWrite,
                "session.provider-profile", SecurityAuditOutcome.Requested, SecurityAuditInitiator.LocalUser, host.TaskId.Value.ToString("D"));
            var record = new EvidenceRecord(new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())), DateTimeOffset.UtcNow, null,
                EvidenceSegmentStatus.Present, host, trace, audit.CorrelationId, null, null, null, null, null,
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), audit, null, []);
            var other = record with { Reference = new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())),
                Audit = audit.WithOutcome(SecurityAuditOutcome.Succeeded) };
            var unrelated = record with { Reference = new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())),
                Trace = trace with { TraceId = new string('c', 32) } };
            var records = string.Equals(scenario, "other-operation", StringComparison.Ordinal) ? new[] { record, other, unrelated } : [record, other];
            var lastPage = string.Equals(scenario, "last-page", StringComparison.Ordinal);
            var reader = new Reader(EvidenceSource.AuthorityAudit, lastPage ? [unrelated] : records,
                hasMore: lastPage || string.Equals(scenario, "more-pages", StringComparison.Ordinal),
                continuationRecords: lastPage ? records : null);
            var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.AuthorityAudit);
            if (!string.Equals(scenario, "date-filter", StringComparison.Ordinal)) { viewer.Period = "Any time"; }
            if (string.Equals(scenario, "already-scoped", StringComparison.Ordinal))
            {
                viewer.TraceFilter = trace.TraceId;
                viewer.SessionFilter = host.SessionId.Value.ToString("D");
            }
            var window = new EvidenceWindow(viewer) { Width = 768, Height = 900 };
            window.Show();
            try
            {
                await viewer.SearchAsync();
                if (lastPage) { await viewer.NextAsync(); }
                viewer.OffersTrace(record).Should().Be(offered);
                var list = window.FindControl<ListBox>("Records")!;
                list.SelectedItem = record;
                window.UpdateLayout();
                var row = list.ContainerFromItem(record)!;
                row.GetVisualDescendants().OfType<Button>().Single(action => string.Equals(action.Name, "RecordMenu", StringComparison.Ordinal))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                row.ContextMenu!.Items.OfType<MenuItem>().Count(item => string.Equals(item.Header as string,
                    "View events for this operation", StringComparison.Ordinal)).Should().Be(offered ? 1 : 0);
                row.ContextMenu.Close();
                var reads = lastPage ? 2 : 1;
                reader.Calls.Should().Be(reads);
                if (!offered) { return; }
                var original = viewer.Records;
                await viewer.ReadTraceAsync();
                reader.LastQuery!.Source.Should().Be(EvidenceSource.AuthorityAudit);
                reader.LastQuery.SessionId.Should().Be(host.SessionId);
                reader.LastQuery.TraceId.Should().Be(trace.TraceId);
                reader.LastQuery.FromUtc.Should().BeNull();
                reader.LastQuery.AuditOutcome.Should().BeNull();
                reader.LastQuery.Record.Should().BeNull();
                viewer.DestinationDescription.Should().Contain("across retained dates").And.Contain("without the previous search filters")
                    .And.Contain("not a parent-and-child view");
                viewer.OffersTrace(record).Should().BeFalse("the scoped destination already offers paging");
                window.FindControl<Button>("Back")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                viewer.SelectedRecord.Should().BeSameAs(record);
                list.SelectedItem.Should().BeSameAs(record);
                viewer.Records.Should().BeSameAs(original);
                viewer.OffersTrace(record).Should().BeTrue("Back restores whether the saved page was a continuation");
                reader.Calls.Should().Be(reads + 1, "Back restores the frozen search page without another read");
            }
            finally { window.Close(); }
        });

    [Theory]
    [InlineData(false, 1000)]
    [InlineData(true, 1000)]
    [InlineData(false, 390)]
    [InlineData(true, 390)]
    public Task FortyTwoLogsUseAvailableHeightKeepPagingVisibleAndScrollToTheLastRecord(bool dark, int width) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            foreach (var linked in LinkedPages)
            {
                var host = HostRequest.Create(RequestOrigin.LocalUi);
                var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                    ActivityTraceFlags.Recorded, "Kora.Desktop", "1", "presentation.update", ActivityKind.Internal);
                var records = Enumerable.Range(0, 42).Select(index =>
                {
                    var source = linked && index != 0
                        ? (index % 3) switch { 1 => EvidenceSource.Span, 2 => EvidenceSource.Link, _ => EvidenceSource.Log }
                        : EvidenceSource.Log;
                    return new EvidenceRecord(new(source, new(Guid.NewGuid())), DateTimeOffset.UtcNow, null,
                        EvidenceSegmentStatus.Present, host, trace, null, null,
                        source == EvidenceSource.Log ? "Error" : null, "Kora.App", 102,
                        source == EvidenceSource.Log ? "{Operation} failed." : null,
                        new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
                        { ["Operation"] = new(EvidenceValueKind.Text, "Applying confirmed manual startup presentation") },
                        null, source == EvidenceSource.Log ? null : HostOperationOutcome.Completed, []);
                }).ToArray();
                var reader = new Reader(EvidenceSource.Log, records, hasMore: true);
                var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                    NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
                var window = new EvidenceWindow(viewer) { Width = width, Height = 700,
                    RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light };
                window.Show();
                try
                {
                    await viewer.SearchAsync();
                    var list = window.FindControl<ListBox>("Records")!;
                    if (linked)
                    {
                        list.SelectedItem = records[0];
                        await viewer.ReadActivityAsync();
                        window.FindControl<Controls.NamedTextBlock>("LinkedContext")!.Text.Should()
                            .Be("Applying confirmed manual startup presentation failed.");
                    }
                    Render();
                    viewer.Records.Should().HaveCount(42);
                    var initialVisible = VisibleCount();
                    if (width == 1000) { initialVisible.Should().BeGreaterThan(4); }
                    list.SelectedItem = records[0];
                    window.Height = 1100;
                    Render();
                    var tallVisible = VisibleCount();
                    tallVisible.Should().BeGreaterThan(4);
                    if (width == 1000) { tallVisible.Should().BeGreaterThan(initialVisible); }
                    window.FindControl<TextBlock>("VisibleRecords")!.Text.Should().Contain("of 42 loaded records")
                        .And.Contain("Scroll to see the rest");
                    var scroller = list.GetVisualDescendants().OfType<ScrollViewer>().Single();
                    scroller.VerticalScrollBarVisibility.Should().Be(Avalonia.Controls.Primitives.ScrollBarVisibility.Visible);
                    scroller.AllowAutoHide.Should().BeFalse();
                    list.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>()
                        .Single(bar => bar.Orientation == Avalonia.Layout.Orientation.Vertical).IsEffectivelyVisible.Should().BeTrue();
                    viewer.SelectionDetails.Should().Be("Applying confirmed manual startup presentation failed.");
                    list.ContainerFromItem(records[0])!.GetVisualDescendants().OfType<Expander>().Should().BeEmpty();
                    window.FindControl<ScrollViewer>("SelectedDetailsViewport").Should().BeNull();
                    list.SelectedItem = records[^1];
                    list.ScrollIntoView(records[^1]);
                    Render();
                    var last = list.ContainerFromItem(records[^1])!;
                    var point = last.TranslatePoint(default, list)!.Value;
                    point.Y.Should().BeGreaterThanOrEqualTo(-1);
                    (point.Y + last.Bounds.Height).Should().BeLessThanOrEqualTo(list.Bounds.Height + 1,
                        $"last top {point.Y}, item height {last.Bounds.Height}, viewport {scroller.Viewport}, offset {scroller.Offset}");
                    foreach (var action in last.GetVisualDescendants().OfType<HyperlinkButton>().Where(action => action.IsEffectivelyVisible))
                    {
                        var position = action.TranslatePoint(default, list)!.Value;
                        (position.X + action.Bounds.Width).Should().BeLessThanOrEqualTo(list.Bounds.Width + 1);
                        (position.Y + action.Bounds.Height).Should().BeLessThanOrEqualTo(list.Bounds.Height + 1);
                    }
                    var next = window.FindControl<Button>("Next")!;
                    next.IsEffectivelyVisible.Should().BeTrue();
                    next.Focus(NavigationMethod.Tab).Should().BeTrue();
                    var nextPoint = next.TranslatePoint(default, window.View)!.Value;
                    (nextPoint.Y + next.Bounds.Height).Should().BeLessThanOrEqualTo(window.View.Bounds.Height);
                    reader.Calls.Should().Be(linked ? 2 : 1);
                    next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Render();
                    reader.Calls.Should().Be(linked ? 3 : 2);
                    reader.LastQuery!.Source.Should().Be(linked ? EvidenceSource.All : EvidenceSource.Log);
                    viewer.Records.Should().BeEmpty();
                    viewer.SelectedRecord.Should().BeNull();
                    viewer.SelectionReferences.Should().BeEmpty();
                    list.ItemCount.Should().Be(0);
                }
                finally { window.Close(); }

                void Render()
                {
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    using (window.CaptureRenderedFrame()) { }
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }
                int VisibleCount() => ParseVisibleCount(window.FindControl<TextBlock>("VisibleRecords")!.Text!);
            }
        });

    private static int ParseVisibleCount(string text) => int.Parse(text.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void StructuredDiagnosticMessagesRenderOnlySupportedAdmittedFactsWithoutChangingTheTemplate()
    {
        var record = new EvidenceRecord(new(EvidenceSource.Log, new(Guid.NewGuid())), null, null,
            EvidenceSegmentStatus.Present, null, null, null, null, "Error", "Kora.App", 102, "{Operation} failed.",
            new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
            {
                ["Operation"] = new(EvidenceValueKind.Text, "Applying confirmed manual startup presentation"),
                ["Recovery"] = new(EvidenceValueKind.Text, "delete private data"),
            }, null, null, []);
        ActivityDisplay.Title(record).Should().Be("Applying confirmed manual startup presentation failed.");
        ActivityDisplay.Explanation(record).Should().Be(ActivityDisplay.Title(record));
        ActivityDisplay.Relationship(EvidenceViewModel.LinkedView.Diagnostics, record).Should().Be(ActivityDisplay.Title(record));
        record.Text.Should().Be("{Operation} failed.");
        ActivityDisplay.References(record).Should().Contain("Message template: {Operation} failed.");
        var multi = record with { Text = "{Operation}: {Count} records, ready {Ready}.", Properties =
            new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
            {
                ["Operation"] = new(EvidenceValueKind.Text, "Checking startup"),
                ["Count"] = new(EvidenceValueKind.WholeNumber, "42"),
                ["Ready"] = new(EvidenceValueKind.Boolean, "true"),
            } };
        ActivityDisplay.Title(multi).Should().Be("Checking startup: 42 records, ready true.");
        ActivityDisplay.Title(multi with { Text = "Checking {{cached}} {Count}." }).Should().Be("Checking {cached} 42.");
        foreach (var value in new[] { new EvidenceValue(EvidenceValueKind.Text, "[redacted]"),
            new(EvidenceValueKind.Text, "{\"private\":\"payload\"}"), new(EvidenceValueKind.Identifier, Guid.NewGuid().ToString("D")) })
        {
            var withheld = record with { Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal) { ["Operation"] = value } };
            ActivityDisplay.Title(withheld).Should().Contain("message details are unavailable").And.NotContain("{Operation}")
                .And.NotContain("private").And.NotContain("[redacted]");
        }
        ActivityDisplay.Title(record with { Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal) })
            .Should().Contain("message details are unavailable");
        ActivityDisplay.Title(record with { Text = "{Recovery}", Properties = record.Properties })
            .Should().NotContain("delete private data");
        ActivityDisplay.Title(record with { Text = "{Response}", Properties =
            new Dictionary<string, EvidenceValue>(StringComparer.Ordinal) { ["Response"] = new(EvidenceValueKind.Text, "private response") } })
            .Should().NotContain("private response");
        var operation = record with { Reference = new(EvidenceSource.Span, new(Guid.NewGuid())), Text = null,
            Trace = new(new string('a', 32), new string('b', 16), null, ActivityTraceFlags.Recorded, "Kora.Desktop", "1",
                "presentation.update", ActivityKind.Internal), Outcome = HostOperationOutcome.Completed };
        ActivityDisplay.Title(operation).Should().Be("Window update");
        ActivityDisplay.Explanation(operation).Should().Contain("completed window update").And.Contain("does not confirm");
        var link = operation with { Reference = new(EvidenceSource.Link, new(Guid.NewGuid())) };
        ActivityDisplay.Title(link).Should().Be("Related window update");
        ActivityDisplay.Outcome(link).Should().Be("Linked");
        ActivityDisplay.Explanation(link).Should().Contain("link does not confirm").And.NotContain("presentation.update");
    }

    [Theory]
    [InlineData(false, 310)]
    [InlineData(true, 310)]
    [InlineData(false, 768)]
    [InlineData(true, 768)]
    public Task LinkedLogsDistinguishProblemsOperationsAndAuditCopiesWithoutInventingImpactOrRecovery(bool dark, int width) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var host = HostRequest.Create(RequestOrigin.LocalUi);
            var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                ActivityTraceFlags.Recorded, "Kora.Application", "1", "window.publish", ActivityKind.Internal);
            var log = new EvidenceRecord(new(EvidenceSource.Log, new(Guid.NewGuid())), DateTimeOffset.UtcNow, null,
                EvidenceSegmentStatus.Present, host, trace, null, null, "Error", "Window", 1,
                "The window could not be shown.", new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
                { ["Recovery"] = new(EvidenceValueKind.Text, "delete the activity store") }, null, null, [],
                EventName: "Publish window", ExceptionType: "System.InvalidOperationException");
            var operation = log with { Reference = new(EvidenceSource.Span, new(Guid.NewGuid())),
                Level = null, Text = null, Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal),
                Outcome = HostOperationOutcome.Completed };
            var copy = log with { Reference = new(EvidenceSource.Audit, new(Guid.NewGuid())), Level = null, Text = null,
                Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal),
                Audit = new(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval, "session.provider-profile",
                    SecurityAuditOutcome.Requested, SecurityAuditInitiator.TypedCommand, "conversation") };
            var reader = new Reader(EvidenceSource.Log, [log, operation, copy]);
            var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
            var window = new EvidenceWindow(viewer) { Width = width, Height = 900,
                RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light };
            window.Show();
            try
            {
                await viewer.SearchAsync();
                viewer.Select(log);
                await viewer.ReadActivityAsync();
                viewer.DestinationTitle.Should().Be("Application logs");
                viewer.Records.Should().HaveCount(3);
                var list = window.FindControl<ListBox>("Records")!;
                list.SelectedItem = log;
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                foreach (var record in viewer.Records)
                {
                    var container = list.ContainerFromItem(record)!;
                    var source = container.GetVisualDescendants().OfType<TextBlock>()
                        .Single(text => string.Equals(text.Name, "RecordSource", StringComparison.Ordinal));
                    source.Text.Should().Be(ActivityDisplay.SourceName(record.Reference.Source));
                    source.IsEffectivelyVisible.Should().BeTrue();
                    var statement = container.GetVisualDescendants().OfType<TextBlock>()
                        .Single(text => string.Equals(text.Name, "RecordStatement", StringComparison.Ordinal));
                    statement.Text.Should().Be(ActivityDisplay.Statement(record));
                    statement.TextLayout.Width.Should().BeLessThanOrEqualTo(statement.Bounds.Width + 0.5);
                    statement.TextLayout.Height.Should().BeLessThanOrEqualTo(statement.Bounds.Height + 0.5);
                }
                viewer.SelectionDetails.Should().Be("The window could not be shown.").And.NotContain("delete")
                    .And.NotContain("impact").And.NotContain("approved");
                viewer.SelectionReferences.Should().Contain("System.InvalidOperationException").And.Contain("Recovery (Text)");
                list.ContainerFromItem(log)!.GetVisualDescendants().OfType<Expander>().Should().BeEmpty();
                window.GetVisualDescendants().OfType<TextBlock>().Should().NotContain(text =>
                    text.IsEffectivelyVisible && text.Text != null && text.Text.Contains("delete the activity store", StringComparison.Ordinal));
                list.SelectedItem = operation;
                viewer.SelectionDetails.Should().Contain("completed a recorded operation").And.NotContain("settings")
                    .And.NotContain("approved");
                list.SelectedItem = copy;
                viewer.SelectedAudit!.Sections.Single(section => string.Equals(section.Heading, "Source", StringComparison.Ordinal))
                    .Text.Should().Contain("Diagnostic audit copy, not a committed interaction receipt");
                reader.Calls.Should().Be(2, "presentation and selection add no reads");
                window.FindControl<Button>("Back")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                viewer.SelectedRecord.Should().BeSameAs(log);
                viewer.Records.Should().ContainSingle().Which.Should().BeSameAs(log);
            }
            finally { window.Close(); }
        });
    [Theory]
    [InlineData(EvidenceSource.Log)]
    [InlineData(EvidenceSource.AuthorityAudit)]
    public Task ActivityShowsSelectedRecordsWithoutRawPageFindOrModelControls(EvidenceSource source) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var reader = new Reader(source);
            var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: source);
            var window = new EvidenceWindow(viewer);
            window.Show();
            try
            {
                await viewer.SearchAsync();
                var list = window.FindControl<ListBox>("Records")!;
                list.SelectedItem = viewer.Records.Single();
                window.UpdateLayout();
                foreach (var name in RetiredControls)
                { window.FindControl<Control>(name).Should().BeNull(); }
                window.GetVisualDescendants().OfType<TextBlock>().Should()
                    .NotContain(block => block.Text != null && block.Text.Contains("\"Records\":[", StringComparison.Ordinal));
                if (source == EvidenceSource.AuthorityAudit)
                { list.ContainerFromItem(viewer.Records.Single())!.GetVisualDescendants().OfType<Expander>().Should().BeEmpty(); }
                else { viewer.SelectionDetails.Should().Contain("Synthetic record"); }
                var count = reader.Calls;
                var search = window.FindControl<TextBox>("SearchText")!;
                search.Focus(NavigationMethod.Tab).Should().BeTrue();
                foreach (var key in new[] { Key.F, Key.F3 })
                {
                    var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key,
                        KeyModifiers = key == Key.F ? KeyModifiers.Control : KeyModifiers.None };
                    window.View.RaiseEvent(args);
                    args.Handled.Should().BeFalse("retired Find shortcuts are not intercepted");
                }
                reader.Calls.Should().Be(count);
                search.IsFocused.Should().BeTrue();
                var transfer = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.C,
                    KeyModifiers = KeyModifiers.Control };
                window.View.RaiseEvent(transfer);
                transfer.Handled.Should().BeTrue("removing Find must not remove private clipboard protection");
                viewer.EnsurePresentationAdmission().Should().BeTrue();
            }
            finally { window.Close(); }
            viewer.Records.Should().BeEmpty();
            viewer.SelectedRecord.Should().BeNull();
        });

    [WindowsFact]
    public Task BlankLogsSearchPreservesSeverityAndClearDoesNotReadOrResetIt() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var paths = new OwnedStorageFixture();
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            using var store = new WindowsSegmentedEvidenceSink(paths);
            store.Initialize();
            using (var producer = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Request))
            {
                foreach (var level in Levels)
                {
                    store.WriteDiagnostic(new(1, new(Guid.NewGuid()), DateTimeOffset.UtcNow, 123, "Connection",
                        level, "synthetic", "Connection status", new Dictionary<string, EvidenceValue>(StringComparer.Ordinal),
                        [], TraceSnapshot.Capture(producer.Activity), producer.Request, null, producer.CorrelationId));
                }
            }
            var service = WindowsDailyEvidenceReaderTests.Service(new WindowsEvidenceReader(
                new WindowsSegmentedEvidenceReader(store), new WindowsDailyEvidenceReader(paths)));
            var viewer = new EvidenceViewModel(service, () => true, NullLogger<EvidenceViewModel>.Instance,
                initialSource: EvidenceSource.Log);
            var window = new EvidenceWindow(viewer);
            window.Show();
            try
            {
                var level = window.FindControl<ComboBox>("Level")!;
                level.SelectedItem = EvidenceSeverity.Warning;
                await viewer.SearchAsync();
                viewer.Records.Select(item => item.Level).Should().BeEquivalentTo(["Warning", "Error", "Critical"]);
                viewer.Select(viewer.Records[0]);
                viewer.SelectionDetails.Should().Contain("Connection status");
                viewer.SafeText = "not present";
                await viewer.SearchAsync();
                viewer.Records.Should().BeEmpty();
                viewer.ActivityStatus.Should().Contain("No matches");
                window.FindControl<Button>("ResetFilters")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                viewer.SafeText.Should().BeEmpty();
                level.SelectedItem.Should().Be(EvidenceSeverity.Warning);
                viewer.HasPage.Should().BeFalse("clearing only retires the page; it does not read");
                window.FindControl<TextBox>("SearchText")!.IsFocused.Should().BeTrue();
                await viewer.SearchAsync();
                viewer.Records.Select(item => item.Level).Should().BeEquivalentTo(["Warning", "Error", "Critical"]);
                viewer.ResetSearch(EvidenceSource.AuthorityAudit);
                viewer.Severity.Should().BeNull();
                viewer.ResetSearch(EvidenceSource.Log);
                level.SelectedItem.Should().Be(EvidenceSeverity.Information);
                await viewer.SearchAsync();
                viewer.Records.Should().HaveCount(4);
            }
            finally { window.Close(); }
        });

    private sealed class ScopeStore : ISessionWorkspaceStore, ISessionListChangeSource, ISessionConversationPresence
    {
        public event EventHandler? SessionListChanged;
        internal TaskCompletionSource<SessionPage<SessionWorkspaceEntry>> Completion { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Reads { get; private set; }
        internal Guid? After { get; private set; }
        internal void NotifyChanged() => SessionListChanged?.Invoke(this, EventArgs.Empty);
        public ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit, CancellationToken cancellationToken)
        {
            Reads++;
            After = after;
            return new(Completion.Task);
        }
        public ValueTask<IReadOnlySet<Guid>> ReadSessionsWithConversationAsync(
            IReadOnlyCollection<HostId<SessionIdentity>> sessions, CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());
        public ValueTask<SessionDispositionPreview> PreviewDispositionAsync(HostId<SessionIdentity> session,
            HostRevision expectedGeneration, long expectedMetadataRevision, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview,
            Func<bool> canControl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<HostTaskRecord> RecordControlIntentAsync(HostRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<HostTaskObservation?> ReadTaskAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<HostTaskObservation> CancelWaitingTaskAsync(HostRequest control, HostTaskCancellationTarget target,
            Func<bool> canControl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> CreateNamedSessionAsync(HostRequest request, SessionName name,
            Func<bool> canControl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> RenameSessionAsync(HostRequest request, HostRevision expectedGeneration,
            long expectedMetadataRevision, SessionName name, Func<bool> canControl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionPage<HostQuestionRecord>> ReadQuestionPageAsync(HostId<SessionIdentity> session, Guid? after, int limit,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionPage<HostTaskRecord>> ReadTaskPageAsync(HostId<SessionIdentity> session, Guid? after, int limit,
            CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<WorkSessionAuthorization> ChangeIdleLifecycleAsync(HostRequest request,
            HostRevision expectedGeneration, bool active, Func<bool> canControl, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class Reader(EvidenceSource source, IReadOnlyList<EvidenceRecord>? records = null, bool hasMore = false,
        IReadOnlyList<EvidenceRecord>? continuationRecords = null) : IEvidenceReader
    {
        internal int Calls { get; private set; }
        internal EvidenceQuery? LastQuery { get; private set; }
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls++;
            LastQuery = query;
            var audit = source == EvidenceSource.AuthorityAudit
                ? new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ApplicationExecution,
                    "host.query.version", SecurityAuditOutcome.Succeeded, SecurityAuditInitiator.TypedCommand, "application.current")
                : null;
            var record = new EvidenceRecord(new(source, new(Guid.NewGuid())), now, null,
                EvidenceSegmentStatus.Present, request, null, null, null, "Information", "Test", 1, "Synthetic record",
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), audit, null, []);
            var actual = checkpoint is not null && hasMore ? continuationRecords ?? [] : records ?? [record];
            var matches = actual.Where(item => query.Source == EvidenceSource.All || query.Source == item.Reference.Source);
            var candidates = matches.Select((item, index) => new EvidenceCandidate(
                new(index + 1 + (checkpoint is null ? 0 : records?.Count ?? 0),
                    item.Reference.Source, item.Reference.Id.Value.ToString("D"), -1), item)).ToArray();
            return ValueTask.FromResult(new EvidenceReadBatch(new(0, 0, 0, 0),
                candidates, candidates.LastOrDefault()?.Position, hasMore && checkpoint is null, false));
        }
    }
}
