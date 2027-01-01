using System.Diagnostics;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Application.Infrastructure;
using Kora.Application.KnowledgeSources;
using Kora.Core.Auditing;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;
using Kora.KnowledgeSources;
using Kora.NativeUxFixture;
using Kora.Windows.Context;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.KnowledgeSources;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.KnowledgeSources;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class KnowledgeSourcesWindowTests
{
    [Theory]
    [InlineData("disable", "confirm")]
    [InlineData("remove", "confirm")]
    [InlineData("remove", "cancel")]
    [InlineData("disable", "expired")]
    [InlineData("remove", "selection")]
    [InlineData("remove", "revoked")]
    [InlineData("remove", "readback")]
    [InlineData("remove", "changed-source")]
    [InlineData("remove", "missing")]
    [InlineData("remove", "unfinished-readback")]
    [InlineData("remove", "native-confirm")]
    public Task ManagementVoiceReviewRequiresExactReadbackAndCurrentSeparateConfirmation(string operation, string boundary) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            };
            ActivitySource.AddActivityListener(listener);
            using var fixture = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
            await fixture.InitializeAsync();
            var root = Path.Combine(OwnedStorageFixture.ScratchParent(), ".knowledge-manage-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var file = Path.Combine(root, "notes.md");
                await File.WriteAllTextAsync(file, "inert private source text", fixture.Token);
                var preferences = new LocalKnowledgeSourceCaptureLimitsPreferences(fixture);
                var store = new WindowsKnowledgeSourceStore(fixture, preferences);
                var audit = new ManageAudit();
                var time = new ManageClock();
                var manager = new KnowledgeSourceManager(new WindowsLocalFileInspector(fixture), store, audit, time);
                KnowledgeSource? saved = null;
                await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
                {
                    var review = await manager.ReviewAsync("Team", root, null, () => true, fixture.Token);
                    var copy = await manager.CaptureAsync(review.ReviewId, () => true, fixture.Token);
                    saved = await manager.PublishAsync(copy, () => true, fixture.Token);
                });
                preferences.Save(saved!.Id, new(2, 100, 200));
                var owner = new Window { Content = null };
                using var view = new KnowledgeSourcesView(owner, fixture.Main, manager, spokenManagement: true, managementTime: time);
                owner.Content = view;
                view.Show();
                view.UpdateLayout();
                var current = true;
                string? spoken = null;
                var read = new TaskCompletionSource<bool?>(TaskCreationOptions.RunContinuationsAsynchronously);
                var authority = new KnowledgeSourceManageCommand.Authority(
                    boundary is "native-confirm" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice, () => current,
                    (text, eligible, _) =>
                    {
                        eligible().Should().BeTrue();
                        spoken = text;
                        if (boundary is "readback") { throw new InvalidOperationException("Synthetic forbidden speech."); }
                        return boundary is "unfinished-readback" ? read.Task : Task.FromResult<bool?>(null);
                    });
                await HostRequestRunner.RunAsync(authority.Origin, async () =>
                {
                    var reviewing = view.OpenManageAsync(new(operation, boundary is "missing" ? "Other" : "Team"), authority);
                    if (boundary is "unfinished-readback")
                    {
                        reviewing.IsCompleted.Should().BeFalse();
                        await FluentActions.Awaiting(() => view.OpenManageAsync(new("confirm"), authority))
                            .Should().ThrowAsync<InvalidOperationException>();
                        (await store.ListAsync(fixture.Token)).Single().State.Should().Be(KnowledgeSourceState.Enabled);
                        audit.Events.Should().NotContain(entry => entry.ActionId == "knowledge.remove");
                        read.SetResult(null);
                    }
                    await reviewing;
                });
                if (boundary is not ("missing" or "readback"))
                {
                    spoken.Should().Contain("Team").And.NotContain(root).And.NotContain("inert private source text");
                    if (operation is "remove")
                    { spoken.Should().Contain(saved.StoredBytes + " bytes").And.Contain("original files are unchanged").And.Contain("no undo"); }
                    else { spoken.Should().Contain("Answers stop using it now").And.Contain("copy is kept").And.Contain("Refresh turns it back on"); }
                }
                (await store.ListAsync(fixture.Token)).Single().State.Should().Be(KnowledgeSourceState.Enabled);
                if (boundary is "expired") { time.Now = time.Now.AddMinutes(2); }
                if (boundary is "selection") { KnowledgeSourceLists.Shown(view).SelectedItem = null; }
                if (boundary is "revoked") { current = false; }
                if (boundary is "changed-source") { await store.DisableAsync(saved, fixture.Token); }
                if (boundary is "native-confirm") { await Press(view, "Confirm source change"); }
                else
                {
                    view.GetVisualDescendants().OfType<Button>().Should().NotContain(button =>
                        string.Equals(button.Content as string, "Confirm source change", StringComparison.Ordinal));
                    await HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice,
                        () => view.OpenManageAsync(new(boundary is "cancel" ? "cancel" : "confirm"), authority));
                }
                var remaining = await store.ListAsync(fixture.Token);
                if (boundary is ("confirm" or "unfinished-readback" or "native-confirm") && operation is "remove")
                {
                    remaining.Should().BeEmpty();
                    preferences.Load(saved.Id).Should().BeNull();
                }
                else
                {
                    remaining.Should().ContainSingle().Which.State.Should().Be(
                        boundary is "changed-source" || boundary is "confirm" && operation is "disable"
                            ? KnowledgeSourceState.Disabled : KnowledgeSourceState.Enabled);
                    preferences.Load(saved.Id).Should().Be(new KnowledgeSourceCaptureLimits(2, 100, 200));
                }
                var effects = audit.Events.Where(entry => entry.ActionId is "knowledge.disable" or "knowledge.remove").ToArray();
                if (boundary is "confirm" or "unfinished-readback" or "native-confirm")
                {
                    var initiator = boundary is "native-confirm" ? SecurityAuditInitiator.LocalUser : SecurityAuditInitiator.VoiceCommand;
                    effects.Select(entry => entry.Initiator).Should().OnlyContain(item => item == initiator);
                    effects.Select(entry => entry.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
                }
                else { effects.Should().NotContain(entry => entry.Outcome == SecurityAuditOutcome.Succeeded); }
                (await File.ReadAllTextAsync(file, fixture.Token)).Should().Be("inert private source text");
                await view.StopAsync();
            }
            finally { Directory.Delete(root, recursive: true); }
        });

    private sealed class ManageClock : TimeProvider
    {
        internal DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ManageAudit : ISecurityAuditLog
    {
        internal List<SecurityAuditEvent> Events { get; } = [];
        public void Write(SecurityAuditEvent auditEvent) => Events.Add(auditEvent);
    }

    [Theory]
    [InlineData("selected")]
    [InlineData("cancel")]
    [InlineData("stale")]
    [InlineData("audit-failed")]
    public Task VoicePickerSelectionRequiresNativeNameMetadataReadAndSaveReviews(string boundary) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
            await fixture.InitializeAsync();
            var root = Path.Combine(OwnedStorageFixture.ScratchParent(), ".picker-knowledge-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
            await File.WriteAllTextAsync(Path.Combine(root, "notes.md"), "inert source", fixture.Token);
            var store = new WindowsKnowledgeSourceStore(fixture);
            var manager = new KnowledgeSourceManager(new WindowsLocalFileInspector(fixture), store, new Audit(), TimeProvider.System);
            var picker = new OpenerPicker();
            var window = new KnowledgeSourcesWindow(fixture.Main, manager, picker);
            window.Show();
            try
            {
            // Initial metadata loading is not part of the activated voice request.
            await WaitForEmptyList(window, fixture.Token);
            var native = new List<Activity>();
            using var listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
                ActivityStarted = activity => { if (activity.GetTagItem("kora.origin") is "LocalUi") { native.Add(activity); } },
            };
            ActivitySource.AddActivityListener(listener);
            using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Desktop, HostOperation.Request);
            var current = true;
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var presented = false;
            var opening = window.View.OpenRegistrationPickerAsync(() => current, () => presented = true,
                () => completion.Task, fixture.Token);
            presented.Should().BeTrue();
            picker.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            native.Should().BeEmpty();
            manager.Review.Should().BeNull();
            picker.Selection.SetResult(boundary is "cancel" ? null : root);
            if (boundary is "stale") { current = false; }
            completion.SetResult(boundary is not "audit-failed");
            if (boundary is "stale" or "audit-failed")
            { await ((Func<Task>)(async () => await opening)).Should().ThrowAsync<InvalidOperationException>(); }
            else { await opening; }
            native.Should().BeEmpty("selection and preparing native fields do not start a native request");
            manager.Review.Should().BeNull();
            if (boundary is "selected")
            {
                voice.Dispose();
                var name = window.View.GetVisualDescendants().OfType<TextBox>().Single(item =>
                    string.Equals(AutomationProperties.GetName(item), "Source name", StringComparison.Ordinal));
                name.Text = "Selected folder";
                await Press(window.View, "Check folder");
                native.Should().NotBeEmpty();
                manager.Review.Should().NotBeNull(string.Join("\n", window.View.GetVisualDescendants().OfType<TextBlock>().Select(item => item.Text)));
                Preview(window.View).Text.Should().BeNull();
                await Press(window.View, "Read these files");
                Preview(window.View).Text.Should().Be("inert source");
                (await store.ListAsync(fixture.Token)).Should().BeEmpty();
                await Press(window.View, "Save copy");
                (await store.ListAsync(fixture.Token)).Should().ContainSingle(KnowledgeStatus(window));
            }
            else { (await store.ListAsync(fixture.Token)).Should().BeEmpty(); }
            }
            finally { await window.StopAsync(); }
            }
            finally { Directory.Delete(root, recursive: true); }
        });

    private sealed class OpenerPicker : IUserFolderPicker
    {
        internal TaskCompletionSource<string?> Selection { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal RequestOrigin? Origin { get; private set; }
        public Task<string?> SelectFolderAsync(CancellationToken cancellationToken)
        {
            Origin = HostActivity.RequireCurrent().Request.Origin;
            return Selection.Task;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ExplicitNativeDescendantAddReadSaveRestartSearchAndCitationSelectExactRetainedItem(bool hosted) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            };
            ActivitySource.AddActivityListener(listener);
            using var fixture = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
            await fixture.InitializeAsync();
            using var responses = hosted ? new ResponseWindowController(fixture.Main, NullLogger<ResponseWindowController>.Instance) : null;
            var windows = new List<Window>();
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => windows.Add(window));
            var root = Path.Combine(OwnedStorageFixture.ScratchParent(), ".knowledge-recursive-ui-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "A"));
                Directory.CreateDirectory(Path.Combine(root, "B"));
                Directory.CreateDirectory(Path.Combine(root, "Empty"));
                await File.WriteAllTextAsync(Path.Combine(root, "A", "notes.md"), "alpha first saved text", fixture.Token);
                var second = Path.Combine(root, "B", "notes.md");
                await File.WriteAllTextAsync(second, "alpha second saved text", fixture.Token);
                var store = new WindowsKnowledgeSourceStore(fixture);
                var picker = new Picker(root);
                var manager = new KnowledgeSourceManager(new WindowsLocalFileInspector(fixture), store, new Audit(), TimeProvider.System);
                var window = responses is not null ? new KnowledgeSourcesView(responses.PrepareWorkbenchOwner(), fixture.Main, manager, picker)
                    : new KnowledgeSourcesWindow(fixture.Main, manager, picker).View;
                var physicalOwner = window.Owner;
                window.Show();
                window.UpdateLayout();
                try
                {
                    await Press(window, "Reload list");
                    window.GetVisualDescendants().OfType<TextBlock>().Should().Contain(item =>
                        item.Text != null && item.Text.Contains("You don't have any knowledge sources yet", StringComparison.Ordinal));
                    var name = window.GetVisualDescendants().OfType<TextBox>().Single(item =>
                        string.Equals(AutomationProperties.GetName(item), "Source name", StringComparison.Ordinal));
                    name.Text = "Nested";
                    var recursion = window.GetVisualDescendants().OfType<CheckBox>().Single();
                    recursion.IsChecked.Should().NotBeTrue();
                    await Press(window, "Choose folder");
                    manager.Review.Should().BeNull();
                    (await store.ListAsync(fixture.Token)).Should().BeEmpty();
                    recursion.IsChecked = true;
                    await Press(window, "Choose folder");
                    picker.Selections.Should().Be(2);
                    manager.Review!.Metadata.Scope.Should().Be(KnowledgeSourceScope.BoundedDescendants);
                    window.GetVisualDescendants().OfType<TextBlock>().Should().Contain(item =>
                        item.Text != null && item.Text.Contains("Folder: Empty", StringComparison.Ordinal)
                        && item.Text.Contains(@"A\notes.md", StringComparison.Ordinal)
                        && item.Text.Contains(@"B\notes.md", StringComparison.Ordinal));
                    var preview = Preview(window);
                    preview.Text.Should().BeNull();
                    await Press(window, "Read these files");
                    preview.Text.Should().Be("alpha first saved text");
                    (await store.ListAsync(fixture.Token)).Should().BeEmpty();
                    await Press(window, "Save copy");
                    var saved = (await store.ListAsync(fixture.Token)).Should().ContainSingle().Which;
                    (await store.ReadAsync(saved, fixture.Token)).Indexes.Should().HaveCount(2);
                }
                finally { await window.StopAsync(); }

                var restartedManager = new KnowledgeSourceManager(new WindowsLocalFileInspector(fixture),
                    new WindowsKnowledgeSourceStore(fixture), new Audit(), TimeProvider.System);
                var reopened = responses is not null
                    ? new KnowledgeSourcesView(physicalOwner, fixture.Main, restartedManager)
                    : new KnowledgeSourcesWindow(fixture.Main, restartedManager).View;
                reopened.Show();
                reopened.UpdateLayout();
                try
                {
                    var groups = reopened.GetVisualDescendants().OfType<KnowledgeSourceCategoryList>().Single();
                    var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    groups.PropertyChanged += (_, _) => { if (groups.IsVisible) { shown.TrySetResult(); } };
                    if (!groups.IsVisible) { await shown.Task.WaitAsync(TimeSpan.FromSeconds(10), fixture.Token); }
                    var list = KnowledgeSourceLists.Shown(reopened);
                    list.ItemCount.Should().Be(1);
                    list.SelectedIndex = 0;
                    Preview(reopened).Text.Should().BeNull();
                    await Press(reopened, "Open selected source");
                    var query = reopened.GetVisualDescendants().OfType<TextBox>().Single(item =>
                        string.Equals(AutomationProperties.GetName(item), "Words to search for in the open source", StringComparison.Ordinal));
                    query.Text = "alpha";
                    await Press(reopened, "Search");
                    await Press(reopened, @"Show match: B\notes.md, line 1");
                    var preview = Preview(reopened);
                    preview.Text.Should().Be("alpha second saved text");
                    preview.SelectionStart.Should().Be(0);
                    preview.SelectionEnd.Should().Be(preview.Text!.Length);
                    list.SelectedItem = null;
                    preview.Text.Should().BeNull();
                    list.SelectedIndex = 0;
                    await Press(reopened, "Refresh selected source");
                    (await store.ListAsync(fixture.Token)).Single().State.Should().Be(KnowledgeSourceState.Unavailable);
                    await Press(reopened, "Read these files");
                    await Press(reopened, "Save copy");
                    store = new WindowsKnowledgeSourceStore(fixture);
                    var refreshed = (await store.ListAsync(fixture.Token)).Single();
                    (await store.ReadAsync(refreshed, fixture.Token)).Indexes.Should().HaveCount(2);
                    list.SelectedIndex = 0;
                    await Press(reopened, "Remove selected source");
                    await Press(reopened, "Remove copy");
                    (await store.ListAsync(fixture.Token)).Should().BeEmpty();
                    (await File.ReadAllTextAsync(second, fixture.Token)).Should().Be("alpha second saved text");
                }
                finally { await reopened.StopAsync(); }
                if (hosted) { windows.Distinct().Should().Equal(physicalOwner); }
            }
            finally { Directory.Delete(root, recursive: true); }
        });

    private static TextBox Preview(Control window) => window.GetVisualDescendants().OfType<TextBox>().Single(item =>
        string.Equals(AutomationProperties.GetName(item), "File contents", StringComparison.Ordinal));

    private sealed class Picker(string root) : IUserFolderPicker
    {
        internal int Selections;
        public Task<string?> SelectFolderAsync(CancellationToken cancellationToken)
        {
            Selections++;
            return Task.FromResult<string?>(root);
        }
    }

    [Fact]
    public Task NativeSelectionInspectionSearchDisableRefreshAndInventoriedRemovalAreSeparateOperations() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            };
            ActivitySource.AddActivityListener(listener);
            using var fixture = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
            await fixture.InitializeAsync();
            var originalDirectory = Path.Combine(OwnedStorageFixture.ScratchParent(), ".knowledge-ui-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(originalDirectory);
            try
            {
                var original = Path.Combine(originalDirectory, "notes.md");
                await File.WriteAllTextAsync(original, "alpha synthetic notes", TestContext.Current.CancellationToken);
                var store = new WindowsKnowledgeSourceStore(fixture);
                var manager = new KnowledgeSourceManager(new WindowsLocalFileInspector(fixture), store, new Audit(), TimeProvider.System);
                await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
                {
                    var review = await manager.ReviewAsync("Team", originalDirectory, null, () => true, fixture.Token);
                    var candidate = await manager.CaptureAsync(review.ReviewId, () => true, fixture.Token);
                    await manager.PublishAsync(candidate, () => true, fixture.Token);
                });
                var window = new KnowledgeSourcesWindow(fixture.Main, manager);
                window.Show();
                window.UpdateLayout();
                try
                {
                    window.GetVisualDescendants().OfType<ListBox>().Should().OnlyContain(item => !item.IsEffectivelyVisible,
                        "sources aren't listed until the list is loaded");
                    IsShown(window, "Refresh selected source").Should().BeFalse();
                    await Press(window, "Reload list");
                    var list = KnowledgeSourceLists.Shown(window);
                    list.IsEffectivelyVisible.Should().BeTrue();
                    IsShown(window, "Open selected source").Should().BeFalse();
                    window.GetVisualDescendants().OfType<TextBlock>().Single(item =>
                        string.Equals(AutomationProperties.GetName(item), "Knowledge sources status", StringComparison.Ordinal))
                        .Text.Should().BeNull("a loaded list needs no confirmation banner");
                    list.SelectedIndex = 0;
                    IsShown(window, "Open selected source").Should().BeTrue();
                    IsShown(window, "Search").Should().BeFalse();
                    IsShown(window, "Find excerpts").Should().BeFalse("answers aren't available in this window");
                    var preview = window.GetVisualDescendants().OfType<TextBox>().Single(item =>
                        string.Equals(AutomationProperties.GetName(item), "File contents", StringComparison.Ordinal));
                    preview.Text.Should().BeNull();
                    await Press(window, "Open selected source");
                    preview.Text.Should().Be("alpha synthetic notes");
                    IsShown(window, "Search").Should().BeTrue();
                    var query = window.GetVisualDescendants().OfType<TextBox>().Single(item =>
                        string.Equals(AutomationProperties.GetName(item), "Words to search for in the open source", StringComparison.Ordinal));
                    query.Text = "alpha";
                    await Press(window, "Search");
                    window.GetVisualDescendants().OfType<TextBlock>().Should().Contain(item =>
                        item.Text != null && item.Text.Contains("Found 1 matching excerpt.", StringComparison.Ordinal)
                        && item.Text.Contains("alpha synthetic notes", StringComparison.Ordinal));
                    await Press(window, "Turn off selected source");
                    preview.Text.Should().BeNull();
                    var disabled = (await store.ListAsync(fixture.Token)).Single();
                    disabled.State.Should().Be(KnowledgeSourceState.Disabled);
                    list.SelectedIndex = 0;
                    await Press(window, "Refresh selected source");
                    (await store.ListAsync(fixture.Token)).Single().State.Should().Be(KnowledgeSourceState.Unavailable);
                    list.SelectedItem.Should().BeOfType<KnowledgeSource>().Which.State.Should().Be(KnowledgeSourceState.Unavailable);
                    preview.Text.Should().BeNull();
                    await Press(window, "Read these files");
                    preview.Text.Should().Be("alpha synthetic notes");
                    (await store.ListAsync(fixture.Token)).Single().State.Should().Be(KnowledgeSourceState.Unavailable);
                    await Press(window, "Save copy");
                    (await store.ListAsync(fixture.Token)).Single().State.Should().Be(KnowledgeSourceState.Enabled);
                    list.SelectedIndex = 0;
                    await Press(window, "Remove selected source");
                    (await store.ListAsync(fixture.Token)).Should().ContainSingle();
                    await Press(window, "Remove copy");
                    (await store.ListAsync(fixture.Token)).Should().BeEmpty();
                    (await File.ReadAllTextAsync(original, fixture.Token)).Should().Be("alpha synthetic notes");
                    fixture.Main.IsVoiceEnabled.Should().BeFalse();
                }
                finally { await window.StopAsync(); }
            }
            finally { Directory.Delete(originalDirectory, recursive: true); }
        });

    private static bool IsShown(Control window, string caption)
    {
        window.UpdateLayout();
        return window.GetVisualDescendants().OfType<Button>()
            .Single(button => string.Equals(button.Content?.ToString(), caption, StringComparison.Ordinal)).IsEffectivelyVisible;
    }

    [Fact]
    public Task EmptyListExplainsHowToAddASourceAndShowsNoSourceActions() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
            await fixture.InitializeAsync();
            var store = new WindowsKnowledgeSourceStore(fixture);
            var manager = new KnowledgeSourceManager(new WindowsLocalFileInspector(fixture), store, new Audit(), TimeProvider.System);
            var window = new KnowledgeSourcesWindow(fixture.Main, manager);
            window.Show();
            try
            {
                await WaitForEmptyList(window, fixture.Token);
                KnowledgeStatus(window).Should().Contain("You don't have any knowledge sources yet").And.Contain("select the Choose folder button")
                    .And.NotContain("choose Choose");
                window.UpdateLayout();
                window.GetVisualDescendants().OfType<ListBox>().Should().OnlyContain(item => !item.IsEffectivelyVisible);
                window.GetVisualDescendants().OfType<Expander>().Where(group => group.Classes.Contains("content-group"))
                    .Select(AutomationProperties.GetName)
                    .Should().Equal(["User (0)"], "knowledge sources are always user-provided");
                window.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("content-group-add"))
                    .Select(AutomationProperties.GetName).Should().Equal(["Add to User"],
                        "people add folders they choose; Kora and Built-in sources aren't added here");
                window.GetVisualDescendants().OfType<Button>().Should().NotContain(button => button.Classes.Contains("content-group-manage"));
                IsShown(window, "Open selected source").Should().BeFalse();
                IsShown(window, "Search").Should().BeFalse();
                IsShown(window, "Choose folder").Should().BeTrue();
            }
            finally { await window.StopAsync(); }
        });

    [Fact]
    public Task AllLocationsShareUserGroupAndKeepTheirSelectionWhenFiltered() =>
        HeadlessSession.RunAsync(() =>
        {
            static KnowledgeSource Source(string name, string path) => new(Guid.NewGuid(), 1, name,
                new(path, "dir", KnowledgeSourceScope.ImmediateFiles, [new(path, "dir")],
                    [new(path + @"\notes.md", "file", 10, DateTimeOffset.UnixEpoch)]),
                KnowledgeSourceState.Enabled, DateTimeOffset.UnixEpoch, 10);
            var external = Source("Shared", @"D:\Shared\Notes");
            var local = Source("Local", @"C:\Users\pat\AppData\Local\Kora\Notes");
            var list = new KnowledgeSourceCategoryList(
                new FuncDataTemplate<KnowledgeSource>((source, _) => new TextBlock { Text = source?.Name }), [])
            {
                ItemsSource = [],
            };
            var window = new Window { Content = list };
            try
            {
                window.Show();
                string?[] Groups()
                {
                    window.UpdateLayout();
                    return list.GetVisualDescendants().OfType<Expander>().Select(AutomationProperties.GetName).ToArray();
                }
                Groups().Should().Equal("User (0)");
                list.ItemsSource = [Source("Personal", @"C:\Users\pat\Notes"), external, local];
                Groups().Should().Equal("User (3)");
                list.SelectedItem = external;
                KnowledgeSourceLists.Shown(window).SelectedItems!.Add(local);
                list.Filter = "user";
                Groups().Should().Equal("User (3)");
                list.SelectedItems.Should().Equal(external, local);
                list.Filter = @"D:\Shared";
                Groups().Should().Equal("User (1)");
                list.SelectedItem.Should().BeSameAs(external);
                list.Filter = "Kora";
                Groups().Should().Equal("User (1)");
                KnowledgeSourceLists.Shown(window).Items.Single().Should().BeSameAs(local);
                list.Filter = "no match";
                Groups().Should().Equal("User (0)");
                list.SelectedItems.Should().BeEmpty();
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task OpenKnowledgeListFollowsNativeFileAddsEditsAndRemovalsWithoutReload() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
            await fixture.InitializeAsync();
            var folder = Directory.CreateDirectory(Path.Combine(OwnedStorageFixture.ScratchParent(),
                ".live-knowledge-" + Guid.NewGuid().ToString("N")));
            try
            {
            var original = Path.Combine(folder.FullName, "original.md");
            var added = Path.Combine(folder.FullName, "added.md");
            await File.WriteAllTextAsync(original, "original", fixture.Token);
            var store = new WindowsKnowledgeSourceStore(fixture);
            var inspector = new WindowsLocalFileInspector(fixture);
            var operations = new KnowledgeSourceOperations();
            var manager = new KnowledgeSourceManager(inspector, store, new Audit(), TimeProvider.System) { Ownership = operations };
            using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request))
            {
                var review = await manager.ReviewAsync("Live knowledge", folder.FullName, null, () => true, fixture.Token);
                var candidate = await manager.CaptureAsync(review.ReviewId, () => true, fixture.Token);
                await manager.PublishAsync(candidate, () => true, fixture.Token);
            }
            var watched = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            operations.InventoryChanged += (_, _) => watched.TrySetResult();
            await using var updates = new KnowledgeSourceAutoRefresh(inspector,
                new KnowledgeSourceManager(inspector, store, new Audit(), TimeProvider.System) { Ownership = operations },
                store, TimeProvider.System, NullLogger<KnowledgeSourceAutoRefresh>.Instance, () => () => true);
            using var window = new KnowledgeSourcesWindow(fixture.Main, manager);
            window.Show();
            try
            {
                await watched.Task.WaitAsync(TimeSpan.FromSeconds(10), fixture.Token);
                await WaitForKnowledgeList(() => RowShows("1 file, 8 bytes"), fixture.Token);
                await File.WriteAllTextAsync(added, "new", fixture.Token);
                await WaitForKnowledgeList(() => RowShows("2 files, 11 bytes"), fixture.Token);
                await File.WriteAllTextAsync(original, "edited", fixture.Token);
                await WaitForKnowledgeList(() => RowShows("2 files, 9 bytes"), fixture.Token);
                File.Delete(added);
                await WaitForKnowledgeList(() => RowShows("1 file, 6 bytes"), fixture.Token);
                var source = (await store.ListAsync(fixture.Token)).Should().ContainSingle().Which;
                (await store.ReadAsync(source, fixture.Token)).Files.Single().Text.Should().Be("edited");
            }
            finally { await window.StopAsync(); }

            bool RowShows(string text)
            {
                window.UpdateLayout();
                return window.GetVisualDescendants().OfType<TextBlock>().Any(block =>
                    block.Text is { } row && row.StartsWith("Live knowledge - ready", StringComparison.Ordinal)
                    && row.Contains(text, StringComparison.Ordinal));
            }
            }
            finally { Directory.Delete(folder.FullName, recursive: true); }
        });

    private static string KnowledgeStatus(Control window)
    {
        window.UpdateLayout();
        return window.GetVisualDescendants().OfType<TextBlock>()
            .SingleOrDefault(item => string.Equals(AutomationProperties.GetName(item), "Knowledge sources status", StringComparison.Ordinal))
            ?.Text ?? string.Empty;
    }

    private static Task WaitForEmptyList(Control window, CancellationToken token) =>
        WaitForKnowledgeList(() => KnowledgeStatus(window).Contains("You don't have any knowledge sources yet", StringComparison.Ordinal)
            && (window is not KnowledgeSourcesWindow source || source.View.IsQuiescent), token);

    private static async Task WaitForKnowledgeList(Func<bool> observable, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!observable()) { await Task.Delay(20, timeout.Token); }
    }

    private static Task Press(Control window, string caption) =>
        ((AsyncCommand)window.GetVisualDescendants().OfType<Button>()
            .Single(button => string.Equals(button.Content?.ToString(), caption, StringComparison.Ordinal)).Command!).ExecuteAsync();

    private sealed class Audit : ISecurityAuditLog
    {
        public void Write(SecurityAuditEvent auditEvent) { }
    }
}
