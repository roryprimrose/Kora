using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Core.Configuration;
using Kora.Core.Dependencies;
using Kora.Core.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionLifecycleSidebarTests
{
    [Fact]
    public Task Group_choices_survive_navigation_modes_recreation_and_fresh_persisted_storage() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var paths = new SidebarPreferenceDirectory();
            var preferences = new LocalWorkbenchPlacementPreferences(paths);
            await using (var f = new Fixture(placementPreferences: preferences))
            {
                await f.Initialize();
                await f.PlacementOperation;
                f.View.ActiveSessionsExpanded.Should().BeTrue();
                f.View.DoneSessionsExpanded.Should().BeTrue();
                f.View.FindControl<ComboBox>("SessionLifecycleFilter").Should().BeNull();
                f.Window.UpdateLayout();
                var sidebar = f.View.FindControl<Grid>("SessionSidebar")!;
                var heading = sidebar.GetVisualDescendants().OfType<TextBlock>().Single(block =>
                    string.Equals(block.Text, "Sessions", StringComparison.Ordinal));
                var header = heading.GetVisualAncestors().OfType<Grid>().First();
                var viewport = f.View.FindControl<ScrollViewer>("SessionGroupViewport")!;
                var attention = sidebar.GetVisualDescendants().OfType<CheckBox>().Single(box =>
                    box.IsEffectivelyVisible && string.Equals(box.Content as string, "Needs attention", StringComparison.Ordinal));
                (attention.TranslatePoint(default, sidebar)!.Value.Y
                    - header.TranslatePoint(new(0, header.Bounds.Height), sidebar)!.Value.Y).Should()
                    .Be(8, "the Needs attention filter follows the action header without an empty filter row");
                (viewport.TranslatePoint(default, sidebar)!.Value.Y
                    - attention.TranslatePoint(new(0, attention.Bounds.Height), sidebar)!.Value.Y).Should()
                    .Be(8, "the list follows the Needs attention filter without an empty filter row");
                var box = attention.GetVisualDescendants().OfType<Border>().Single(border => border.Name is "NormalRectangle");
                box.Bounds.Size.Should().Be(new Size(14, 14), "the filter uses a compact check box in proportion to its label");
                attention.Bounds.Height.Should().BeGreaterThanOrEqualTo(28, "the whole row stays the click target");
                attention.Should().BeSameAs(f.View.FindControl<CheckBox>("AttentionOnlyFilter"));
                f.Model.SessionFilter = SessionListFilter.Active;
                await f.Settle();
                f.Model.Sessions.Should().Contain(row => row.Authority.IsActive).And.Contain(row => !row.Authority.IsActive);
                await f.Select(f.Target);
                f.Model.ComposerBody = "private unsent content";
                Group(f, true).IsExpanded = false;
                Group(f, false).IsExpanded = false;
                var selected = f.Model.SelectedSessionRecord;
                await f.Model.RefreshAsync();
                await f.Settle();
                f.Model.SelectedSessionRecord!.Authority.SessionId.Should().Be(selected!.Authority.SessionId);
                f.Model.ComposerBody.Should().Be("private unsent content");
                AssertGroups(f, false, false);
                var index = f.Model.Sessions.ToList().FindIndex(row => row.Authority.SessionId == f.Done.Authority.SessionId);
                await f.Controller.CaptureSessionSelection(index + 1, static () => true)();
                await f.Settle();
                f.Model.SelectedSessionRecord!.Authority.SessionId.Should().Be(f.Done.Authority.SessionId);
                AssertGroups(f, false, false);
                await f.Collapse();
                AssertGroups(f, false, false);
                await f.Controller.ShowInteractionAsync(true, static () => true);
                await f.Settle();
                AssertGroups(f, false, false);
                f.Controller.Open();
                await f.Settle();
                f.Model.SessionFilter.Should().Be(SessionListFilter.Active);
                f.Model.Sessions.Should().Contain(row => row.Authority.IsActive).And.Contain(row => !row.Authority.IsActive);
                f.Model.SessionFilter = SessionListFilter.Done;
                await f.Settle();
                f.Model.Sessions.Should().Contain(row => row.Authority.IsActive).And.Contain(row => !row.Authority.IsActive);
                await f.Controller.ShowInteractionAsync(true, static () => true);
                await f.Settle();
                AssertGroups(f, false, false);
                f.Model.SessionFilter.Should().Be(SessionListFilter.Done);
                f.Model.Sessions.Should().Contain(row => row.Authority.IsActive).And.Contain(row => !row.Authority.IsActive);
                await f.PlacementOperation;
                preferences.Load()!.ActiveSessionsExpanded.Should().BeFalse();
                preferences.Load()!.DoneSessionsExpanded.Should().BeFalse();
                var first = f.Window;
                var firstModel = f.Model;
                var firstOwner = f.PresentationOwner;
                var closed = false;
                first.Closed += (_, _) => closed = true;
                first.Close();
                await firstOwner.CloseOperation;
                await f.PlacementOperation;
                closed.Should().BeTrue("the owned workbench must close before a replacement is requested");
                await f.Controller.ShowInteractionAsync(true, static () => true);
                f.Model.Should().NotBeSameAs(firstModel);
                await f.Settle();
                await f.PlacementOperation;
                f.Window.Should().NotBeSameAs(first);
                AssertGroups(f, false, false);
                Group(f, true).IsExpanded = true;
                Group(f, false).IsExpanded = true;
                Group(f, true).IsExpanded = false;
                await f.PlacementOperation;
                f.Admission.Calls.Should().Be(0);
            }
            await using (var restarted = new Fixture(placementPreferences: new LocalWorkbenchPlacementPreferences(paths)))
            {
                await restarted.Initialize();
                await restarted.PlacementOperation;
                AssertGroups(restarted, false, true);
                var stored = await File.ReadAllTextAsync(paths.FileName);
                stored.Should().NotContain("private unsent content").And.NotContain("Target conversation")
                    .And.NotContain(restarted.Target.Authority.SessionId.Value.ToString("D"));
                Group(restarted, true).IsExpanded = true;
                Group(restarted, false).IsExpanded = false;
                await restarted.PlacementOperation;
                preferences.Load()!.ActiveSessionsExpanded.Should().BeTrue();
                preferences.Load()!.DoneSessionsExpanded.Should().BeFalse();
                restarted.Admission.Calls.Should().Be(0);
                restarted.Native.Access.SetOpen(false);
                await restarted.Native.Main.PrivacyClosureTask;
                Group(restarted, false).IsExpanded = true;
                Dispatcher.UIThread.RunJobs();
                await restarted.PlacementOperation;
                preferences.Load()!.ActiveSessionsExpanded.Should().BeTrue();
                preferences.Load()!.DoneSessionsExpanded.Should().BeFalse();
            }
        });

    [Fact]
    public Task Recreated_window_writes_wait_for_older_pending_writes_and_shutdown_joins_them() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var paths = new SidebarPreferenceDirectory();
            using var preferences = new GatedSidebarPreferences(new LocalWorkbenchPlacementPreferences(paths));
            await using var f = new Fixture(placementPreferences: preferences);
            try
            {
                await f.Initialize();
                await f.PlacementOperation;
                preferences.BlockNextSave();
                Group(f, true).IsExpanded = false;
                await preferences.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Group(f, false).IsExpanded = false;
                f.Window.Close();
                var retired = f.PlacementOperation;
                retired.IsCompleted.Should().BeFalse();
                await f.Controller.ShowInteractionAsync(true, static () => true);
                await f.Settle();
                AssertGroups(f, false, false);
                Group(f, true).IsExpanded = true;
                var joined = f.PlacementOperation;
                joined.IsCompleted.Should().BeFalse();
                preferences.Release();
                await joined.WaitAsync(TimeSpan.FromSeconds(10));
                var stored = new LocalWorkbenchPlacementPreferences(paths).Load()!;
                stored.ActiveSessionsExpanded.Should().BeTrue();
                stored.DoneSessionsExpanded.Should().BeFalse();
            }
            finally { preferences.Release(); }
        });

    [Fact]
    public Task Closing_during_delayed_restore_joins_the_user_choice_without_resetting_the_other_group() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var paths = new SidebarPreferenceDirectory();
            var store = new LocalWorkbenchPlacementPreferences(paths);
            store.Save(new(null, null, false, ActiveSessionsExpanded: false, DoneSessionsExpanded: false));
            using var preferences = new GatedSidebarPreferences(store, holdRead: true);
            await using var f = new Fixture(placementPreferences: preferences);
            try
            {
                await f.Initialize();
                await preferences.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Group(f, true).IsExpanded = false;
                f.Window.Close();
                var joined = f.PlacementOperation;
                joined.IsCompleted.Should().BeFalse();
                preferences.Release();
                await joined.WaitAsync(TimeSpan.FromSeconds(10));
                store.Load()!.ActiveSessionsExpanded.Should().BeFalse();
                store.Load()!.DoneSessionsExpanded.Should().BeFalse("the untouched group comes from the saved value, not the startup default");
                await f.Controller.ShowInteractionAsync(true, static () => true);
                await f.Settle();
                await f.PlacementOperation;
                AssertGroups(f, false, false);
            }
            finally { preferences.Release(); }
        });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Malformed_or_failed_layout_preferences_are_reported_without_claiming_a_save(bool malformed) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var paths = new SidebarPreferenceDirectory();
            Directory.CreateDirectory(Path.GetDirectoryName(paths.FileName)!);
            if (malformed) { await File.WriteAllTextAsync(paths.FileName, "2\n-\n-\nNormal\nunknown\nExpanded"); }
            var store = new LocalWorkbenchPlacementPreferences(paths);
            await using var f = new Fixture(placementPreferences: malformed ? store : new FailedSidebarPreferences(store));
            await f.Initialize();
            await f.PlacementOperation;
            if (!malformed)
            {
                Group(f, true).IsExpanded = false;
                await f.PlacementOperation;
            }
            Dispatcher.UIThread.RunJobs();
            f.Native.Main.ResponseBody.Should().Contain(malformed ? "couldn't restore" : "couldn't save")
                .And.Contain("session group choices");
            if (malformed)
            {
                Group(f, true).IsExpanded = false;
                f.Window.Close();
                await f.PlacementOperation;
                (await File.ReadAllTextAsync(paths.FileName)).Should().Be("2\n-\n-\nNormal\nunknown\nExpanded");
            }
            else { File.Exists(paths.FileName).Should().BeFalse(); }
        });

    private static Expander Group(Fixture fixture, bool active) =>
        fixture.View.FindControl<Expander>(active ? "ActiveSessionGroup" : "DoneSessionGroup")!;

    private static void AssertGroups(Fixture fixture, bool active, bool done)
    {
        Group(fixture, true).IsExpanded.Should().Be(active);
        Group(fixture, false).IsExpanded.Should().Be(done);
        fixture.View.ActiveSessionsExpanded.Should().Be(active);
        fixture.View.DoneSessionsExpanded.Should().Be(done);
    }

    private sealed class SidebarPreferenceDirectory : IApplicationDataPaths, IDisposable
    {
        public string LocalRoot { get; } = Path.Combine(Environment.CurrentDirectory, ".net-test-artifacts",
            "session-groups-" + Guid.NewGuid().ToString("N"));
        public string RoamingRoot => LocalRoot;
        internal string FileName => Path.Combine(LocalRoot, "Preferences", "workbench-placement.txt");
        public void Dispose()
        {
            if (Directory.Exists(LocalRoot)) { Directory.Delete(LocalRoot, recursive: true); }
        }
    }

    private sealed class FailedSidebarPreferences(IWorkbenchPlacementPreferences inner) : IWorkbenchPlacementPreferences
    {
        public WorkbenchPlacement? Load() => inner.Load();
        public void Save(WorkbenchPlacement placement) => throw new IOException("Synthetic preference write failure.");
    }

    private sealed class GatedSidebarPreferences(IWorkbenchPlacementPreferences inner, bool holdRead = false)
        : IWorkbenchPlacementPreferences, IDisposable
    {
        private readonly ManualResetEventSlim release = new(false);
        private int blockSave;
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public WorkbenchPlacement? Load()
        {
            if (holdRead) { Wait(); }
            return inner.Load();
        }
        public void Save(WorkbenchPlacement placement)
        {
            if (Interlocked.Exchange(ref blockSave, 0) != 0) { Wait(); }
            inner.Save(placement);
        }
        internal void BlockNextSave() => Interlocked.Exchange(ref blockSave, 1);
        internal void Release() => release.Set();
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD002",
            Justification = "The deterministic synchronous preference seam runs only on its owned Task.Run worker.")]
        private void Wait()
        {
            Started.TrySetResult();
            if (!release.Wait(TimeSpan.FromSeconds(30))) { throw new TimeoutException("The isolated preference barrier was not released."); }
        }
        public void Dispose() => release.Dispose();
    }
}
