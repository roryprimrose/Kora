using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.NativeUxFixture;
using Kora.Windows.Storage;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionLifecycleSidebarTests
{
    [Fact]
    public async Task Row_menu_opens_without_selecting_and_renames_only_the_invoked_session()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Other);
            f.Model.ComposerBody = "kept with the other session";
            var menu = f.RightClick(f.Target);
            f.Model.SelectedSessionRecord.Should().Be(f.Other);
            f.Model.ComposerBody.Should().Be("kept with the other session");
            menu.Items.OfType<MenuItem>().Select(item => item.Header).Should().Equal(
                "Rename", "Mark done", "Delete session...", "Permissions...", "Session management...");
            await f.Choose(menu, "Rename");
            var input = f.View.FindControl<TextBox>("SessionRenameInput")!;
            input.IsEffectivelyVisible.Should().BeTrue(f.Model.Status);
            input.IsFocused.Should().BeTrue();
            input.Text.Should().Be(f.Target.Metadata!.Name.Value);
            input.Text = " invalid ";
            Dispatcher.UIThread.RunJobs();
            f.View.FindControl<Button>("ConfirmSessionRename")!.IsEnabled.Should().BeFalse();
            input.Text = "New name";
            Dispatcher.UIThread.RunJobs();
            await f.Click("ConfirmSessionRename");
            await f.Settle();
            var renamed = await f.Native.Interactions.ReadMetadataAsync(f.Target.Authority.SessionId, f.Native.Token);
            renamed.Metadata!.Name.Value.Should().Be("New name");
            renamed.Authority.Should().Be(f.Target.Authority);
            await f.Select(f.Other);
            f.Model.SelectedSessionRecord.Should().Be(f.Other);
            f.Model.ComposerBody.Should().Be("kept with the other session");
        });
    }

    [Fact]
    public async Task Tick_preserves_layout_and_starts_only_a_review_for_the_hovered_active_session()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Target);
            f.Model.ComposerBody = "target unsent";
            await f.Select(f.Other);
            f.Model.ComposerBody = "other unsent";
            var row = f.Row(f.Target);
            var tick = row.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("row-done"));
            var title = row.GetVisualDescendants().OfType<TextBlock>().Single(b => b.Text is "Target conversation");
            var bounds = title.Bounds;
            tick.IsVisible.Should().BeFalse();
            f.Window.MouseMove(title.TranslatePoint(new Point(4, 4), f.Window)!.Value);
            Dispatcher.UIThread.RunJobs();
            f.Window.UpdateLayout();
            using (f.Window.CaptureRenderedFrame()) { }
            tick.IsEffectivelyVisible.Should().BeTrue();
            AutomationProperties.GetName(tick).Should().Be("Mark done");
            ToolTip.GetTip(tick).Should().Be("Mark done");
            title.Bounds.Should().Be(bounds);
            tick.TranslatePoint(default, row)!.Value.X.Should().BeGreaterThan(title.TranslatePoint(new Point(bounds.Width, 0), row)!.Value.X);
            var point = tick.TranslatePoint(new Point(10, 10), f.Window)!.Value;
            f.Window.MouseMove(point);
            var hit = f.Window.InputHitTest(point) as Visual;
            (hit?.GetSelfAndVisualAncestors().Contains(tick) == true).Should().BeTrue(
                $"the tick at {point} with bounds {tick.Bounds} must be reachable, not {hit?.GetType().Name}");
            f.Window.MouseDown(point, MouseButton.Left);
            tick.IsPressed.Should().BeTrue();
            f.Window.MouseUp(point, MouseButton.Left);
            await f.Settle();
            f.Model.CanConfirmSessionLifecycle.Should().BeTrue(f.Model.Status);
            f.Model.SelectedSessionRecord.Should().Be(f.Target);
            f.Model.SessionLifecycleReviewText.Should().Contain("Target conversation").And.Contain("haven't sent");
            await f.Click("CancelSessionLifecycle");
            f.Model.ComposerBody.Should().Be("target unsent");
            await f.Select(f.Other);
            f.Model.ComposerBody.Should().Be("other unsent");
        });
    }

    [Fact]
    public async Task Keyboard_menu_offers_resume_for_done_and_tick_only_for_active_rows()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Other);
            var active = f.Row(f.Other);
            active.Focus().Should().BeTrue();
            var tick = active.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("row-done"));
            tick.IsEffectivelyVisible.Should().BeTrue();
            var done = f.Row(f.Done);
            done.Focus().Should().BeTrue();
            done.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("row-done"))
                .IsVisible.Should().BeFalse();
            f.Window.KeyPress(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
            f.Window.KeyRelease(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
            Dispatcher.UIThread.RunJobs();
            var menu = done.ContextMenu!;
            menu.IsOpen.Should().BeTrue();
            menu.Items.OfType<MenuItem>().Select(item => item.Header).Should().Contain("Resume session").And.NotContain("Mark done");
            await f.Choose(menu, "Resume session");
            f.Model.SelectedSessionRecord.Should().Be(f.Done);
            f.Model.IsDoneConversation.Should().BeTrue();
            f.Model.CanConfirmSessionLifecycle.Should().BeTrue(f.Model.Status);
            f.Model.SessionLifecycleConfirmLabel.Should().Be("Resume session");
        });
    }

    [Fact]
    public async Task Menu_key_on_another_row_reviews_only_its_deletion_and_cancel_keeps_both_sessions()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Other);
            var row = f.Row(f.Target);
            row.Focus().Should().BeTrue();
            f.Window.KeyPress(Key.Apps, RawInputModifiers.None, PhysicalKey.ContextMenu, null);
            f.Window.KeyRelease(Key.Apps, RawInputModifiers.None, PhysicalKey.ContextMenu, null);
            Dispatcher.UIThread.RunJobs();
            f.Model.SelectedSessionRecord.Should().Be(f.Other);
            await f.Choose(row.ContextMenu!, "Delete session...");
            f.Model.SelectedSessionRecord.Should().Be(f.Target);
            f.Model.HasSessionDeleteReview.Should().BeTrue(f.Model.Status);
            await f.Click("CancelSessionDelete");
            f.Model.HasSessionDeleteReview.Should().BeFalse();
            var sessions = await f.ReadMetadata();
            sessions.Records.Should().Contain(f.Target).And.Contain(f.Other);
        });
    }

    [Fact]
    public async Task Changing_selection_after_opening_row_menu_cannot_retarget_delete_review()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Other);
            var menu = f.RightClick(f.Target);
            var delete = menu.Items.OfType<MenuItem>().Single(item => item.Header is "Delete session...");
            await f.Select(f.Done);
            delete.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await f.Settle();
            f.Model.HasSessionDeleteReview.Should().BeFalse();
            f.Model.SelectedSessionRecord.Should().Be(f.Done);
        });
    }

    [Theory]
    [InlineData(SessionListFilter.All)]
    [InlineData(SessionListFilter.Done)]
    public async Task Compact_switcher_lists_only_active_without_changing_expanded_browsing_or_input(SessionListFilter filter)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(isolated: true);
            await f.Initialize();
            await f.Select(f.Target);
            f.Model.ComposerBody = "active unsent input";
            f.Model.SessionFilter = filter;
            await f.Settle();
            await f.Select(f.Done);
            f.Model.ComposerBody = "kept done-session input";
            await f.Collapse();
            var selected = f.Model.SelectedSessionRecord;
            var rows = f.Model.Sessions.ToArray();
            var title = f.View.FindControl<TextBlock>("SessionSwitcherTitle")!.Text;
            var response = (f.Native.Main.ResponseTitle, f.Native.Main.ResponseBody);
            var preparation = f.View.ModelPreparationOperation;
            var catalogue = f.Model.ProviderCatalogueGeneration;
            var preferences = Directory.GetFiles(f.Native.LocalRoot, "*.json", SearchOption.AllDirectories)
                .ToDictionary(path => path, File.ReadAllText, StringComparer.Ordinal);
            var sessions = await f.ReadMetadata();
            var retention = await f.Native.Interactions.ReadRetentionObservationAsync(f.Done.Authority.SessionId, f.Native.Token);
            var changes = new List<string?>();
            f.Model.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
            await f.OpenSwitcher();
            f.Options().Select(button => ((SessionWorkspaceEntry)button.Tag!).Authority.SessionId)
                .Should().BeEquivalentTo([f.Target.Authority.SessionId, f.Other.Authority.SessionId]);
            f.Options().Should().OnlyContain(button => ((SessionWorkspaceEntry)button.Tag!).Authority.IsActive);
            f.Options().Select(AutomationProperties.GetName).Should().NotContain(f.Done.Metadata!.Name.Value);
            f.Menu.Child!.GetLogicalDescendants().OfType<TextBlock>().Should()
                .NotContain(block => block.Text == "Done" || block.Classes.Contains("session-group"));
            f.View.FindControl<Button>("SwitcherNewChat")!.IsEnabled.Should().BeTrue();
            changes.Should().BeEmpty("opening reads compact metadata without broadcasting expanded/model changes");
            f.Model.SelectedSessionRecord.Should().BeSameAs(selected);
            f.Model.ComposerBody.Should().Be("kept done-session input");
            f.View.FindControl<TextBlock>("SessionSwitcherTitle")!.Text.Should().Be(title);
            (f.Native.Main.ResponseTitle, f.Native.Main.ResponseBody).Should().Be(response);
            f.View.ModelPreparationOperation.Should().BeSameAs(preparation);
            f.Model.ProviderCatalogueGeneration.Should().Be(catalogue);
            Directory.GetFiles(f.Native.LocalRoot, "*.json", SearchOption.AllDirectories)
                .ToDictionary(path => path, File.ReadAllText, StringComparer.Ordinal).Should().BeEquivalentTo(preferences);
            (await f.ReadMetadata()).Records.Should().Equal(sessions.Records);
            (await f.Native.Interactions.ReadRetentionObservationAsync(f.Done.Authority.SessionId, f.Native.Token))
                .MatchesRecordedState(retention).Should().BeTrue();
            await f.Controller.CaptureSessionSelection(1, static () => true)();
            f.Model.SelectedSessionRecord.Should().BeSameAs(selected, "compact has no spoken ordinal list");
            f.Menu.IsOpen = false;
            f.Window.FindControl<Button>("ExpandSessions")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Settle();
            f.Model.SessionFilter.Should().Be(filter);
            f.Model.Sessions.Should().Equal(rows);
            f.Model.SelectedSessionRecord.Should().BeSameAs(selected);
            await f.Collapse();
            await f.OpenSwitcher();
            var target = f.Options().Single(button => ((SessionWorkspaceEntry)button.Tag!).Authority.SessionId == f.Target.Authority.SessionId);
            target.Focus().Should().BeTrue();
            f.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            f.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            await f.View.Operation.WaitAsync(f.Native.Token);
            f.Model.SelectedSessionRecord!.Authority.Should().Be(f.Target.Authority);
            f.Model.ComposerBody.Should().Be("active unsent input");
            f.Menu.IsOpen.Should().BeFalse("keyboard activation chooses the actual Active menu button");
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Compact_switcher_continues_after_an_empty_done_filled_scan_without_replacing_expanded_page()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(isolated: true);
            await f.Initialize();
            f.Model.SessionFilter = SessionListFilter.Done;
            await f.Settle();
            var created = new List<SessionWorkspaceEntry> { f.Target, f.Other };
            for (var index = 0; index < 53; index++)
            { created.Add(await f.Native.Sessions.CreateAsync(new($"Paged conversation {index}"), RequestOrigin.LocalUi, f.Native.Token)); }
            var ordered = created.OrderBy(entry => entry.Authority.SessionId.Value.ToString("D"), StringComparer.Ordinal).ToArray();
            foreach (var entry in ordered[..^1])
            {
                await f.Native.Sessions.ChangeLifecycleAsync(entry.Authority.SessionId, entry.Authority.Generation,
                    false, RequestOrigin.LocalUi, f.Native.Token);
            }
            await f.Settle();
            using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request))
            {
                var first = await f.Native.Sessions.SearchListAsync(SessionListSearchKind.Browse, SessionListFilter.Active,
                    string.Empty, null, 25, f.Native.Token);
                first.Records.Should().BeEmpty();
                first.Next.Should().NotBeNull();
            }
            await f.Collapse();
            var rows = f.Model.Sessions.ToArray();
            var selected = f.Model.SelectedSessionRecord;
            await f.OpenSwitcher();
            f.Options().Should().ContainSingle().Which.Tag.Should().Be(ordered[^1]);
            f.Model.Sessions.Should().Equal(rows);
            f.Model.SelectedSessionRecord.Should().BeSameAs(selected);
            f.Model.SessionFilter.Should().Be(SessionListFilter.Done);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Compact_switcher_with_only_done_sessions_keeps_selection_and_offers_new_without_creating()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(isolated: true);
            await f.Initialize();
            f.Model.SessionFilter = SessionListFilter.Done;
            await f.Settle();
            foreach (var entry in new[] { f.Target, f.Other })
            {
                await f.Native.Sessions.ChangeLifecycleAsync(entry.Authority.SessionId, entry.Authority.Generation,
                    false, RequestOrigin.LocalUi, f.Native.Token);
            }
            await f.Settle();
            await f.Collapse();
            var selected = f.Model.SelectedSessionRecord;
            var before = await f.ReadMetadata();
            await f.OpenSwitcher();
            f.Options().Should().BeEmpty();
            f.View.FindControl<Button>("SwitcherNewChat")!.IsEnabled.Should().BeTrue();
            f.View.FindControl<TextBlock>("SessionSwitcherStatus")!.Text.Should().Contain("No active sessions");
            f.Model.SelectedSessionRecord.Should().BeSameAs(selected);
            (await f.ReadMetadata()).Records.Should().Equal(before.Records);
        });
    }

    [Fact]
    public async Task Empty_compact_switcher_does_not_load_or_create_an_ordinary_list()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var native = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
            await native.InitializeAsync();
            using var storage = new InteractionStorageFixture();
            await storage.Tasks.InitializeAsync(storage.Token);
            await storage.Store.InitializeAsync(storage.Token);
            var service = new SessionWorkspaceService(storage.Store, new(storage.Tasks), native.Access,
                NullLogger<SessionWorkspaceService>.Instance);
            var model = new SessionsViewModel(service, native.Evidence, native.Access, NullLogger<SessionsViewModel>.Instance);
            var view = new SessionInteractionView { DataContext = model };
            view.SetCompactPresentation(true);
            var window = new Window { Content = view, Width = 600, Height = 600 };
            try
            {
                window.Show();
                view.FindControl<ToggleButton>("SessionSwitcherButton")!.IsChecked = true;
                await view.Operation.WaitAsync(native.Token);
                view.FindControl<ItemsControl>("SessionSwitcherChoices")!.ItemCount.Should().Be(0);
                view.FindControl<Button>("SwitcherNewChat")!.IsEnabled.Should().BeTrue();
                model.HasSessionListPage.Should().BeFalse();
                model.SelectedSessionRecord.Should().BeNull();
                using var read = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
                (await service.ReadListAsync(null, 25, native.Token)).Records.Should().BeEmpty();
            }
            finally { window.Close(); model.Close(); }
        });
    }

    [Theory]
    [InlineData("popup")]
    [InlineData("source")]
    [InlineData("private")]
    [InlineData("hidden")]
    [InlineData("closed")]
    public async Task Retired_inflight_compact_read_cannot_repopulate_the_menu(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(isolated: true);
            await f.Initialize();
            f.Model.SessionFilter = SessionListFilter.Done;
            await f.Settle();
            await f.Collapse();
            f.Gate.Arm();
            var rename = f.Native.Sessions.RenameAsync(f.Other.Authority.SessionId, f.Other.Authority.Generation,
                f.Other.Metadata!.Revision.Value, new("Changed while reading"), RequestOrigin.LocalUi, f.Native.Token);
            try
            {
                await f.Gate.Entered.Task.WaitAsync(f.Native.Token);
                f.View.FindControl<ToggleButton>("SessionSwitcherButton")!.IsChecked = true;
                Dispatcher.UIThread.RunJobs();
                var read = f.View.Operation;
                read.IsCompleted.Should().BeFalse("the fixture write holds the store read lease");
                switch (boundary)
                {
                    case "popup": f.Menu.IsOpen = false; break;
                    case "source": f.Model.SessionFilter = SessionListFilter.All; break;
                    case "private": f.Native.Access.SetOpen(false); f.Native.Access.SetOpen(true); break;
                    case "hidden": f.Window.Hide(); break;
                    case "closed": f.Model.Close(); break;
                }
                f.Gate.Release();
                await read.WaitAsync(f.Native.Token);
                Dispatcher.UIThread.RunJobs();
                f.View.FindControl<ItemsControl>("SessionSwitcherChoices")!.ItemCount.Should().Be(0);
                f.View.FindControl<Separator>("SessionSwitcherSeparator")!.IsVisible.Should().BeFalse();
                f.Admission.Calls.Should().Be(0);
            }
            finally
            {
                f.Gate.Release();
                if (string.Equals(boundary, "private", StringComparison.Ordinal))
                {
                    await FluentActions.Awaiting(() => rename.WaitAsync(f.Native.Token)).Should()
                        .ThrowAsync<InvalidOperationException>().WithMessage("*admission*");
                }
                else { await rename.WaitAsync(f.Native.Token); }
            }
        });
    }

    [Theory]
    [InlineData("done")]
    [InlineData("generation")]
    [InlineData("source")]
    [InlineData("private")]
    [InlineData("popup")]
    [InlineData("hidden")]
    [InlineData("closed")]
    public async Task Retired_compact_choice_never_opens_done_or_a_replacement(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(isolated: true);
            await f.Initialize();
            await f.Select(f.Other);
            f.Model.ComposerBody = "keep current input";
            await f.Collapse();
            await f.OpenSwitcher();
            var button = f.Options().Single(option => ((SessionWorkspaceEntry)option.Tag!).Authority.SessionId == f.Target.Authority.SessionId);
            switch (boundary)
            {
                case "done":
                case "generation":
                    var done = await f.Native.Sessions.ChangeLifecycleAsync(f.Target.Authority.SessionId,
                        f.Target.Authority.Generation, false, RequestOrigin.LocalUi, f.Native.Token);
                    if (string.Equals(boundary, "generation", StringComparison.Ordinal))
                    { await f.Native.Sessions.ChangeLifecycleAsync(done.SessionId, done.Generation, true, RequestOrigin.LocalUi, f.Native.Token); }
                    break;
                case "source": await f.Model.RefreshAsync(); break;
                case "private": f.Native.Access.SetOpen(false); f.Native.Access.SetOpen(true); break;
                case "popup": f.Menu.IsOpen = false; break;
                case "hidden": f.Window.Hide(); break;
                case "closed": f.Model.Close(); break;
            }
            var selected = f.Model.SelectedSessionRecord;
            var input = f.Model.ComposerBody;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.View.Operation.WaitAsync(f.Native.Token);
            f.Model.SelectedSessionRecord.Should().BeSameAs(selected);
            f.Model.ComposerBody.Should().Be(input);
            var fresh = await f.Native.Interactions.ReadMetadataAsync(f.Target.Authority.SessionId, f.Native.Token);
            fresh.Authority.IsActive.Should().Be(!string.Equals(boundary, "done", StringComparison.Ordinal));
            fresh.Authority.Generation.Value.Should().Be(string.Equals(boundary, "done", StringComparison.Ordinal) ? 2
                : string.Equals(boundary, "generation", StringComparison.Ordinal) ? 3 : 1);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Native_done_and_resume_review_preserve_other_input_and_exact_named_history()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Other);
            f.Model.ComposerBody = "other unsent \u03a9";
            await f.Select(f.Target);
            f.Model.ComposerBody = "target unsent";
            await f.Click("ChatMarkSessionDone");
            f.Model.SessionLifecycleReviewText.Should().Contain(f.Target.Metadata!.Name.Value);
            f.Model.SessionLifecycleReviewText.Should().Contain("discards the message").And.Contain("Cancel keeps it");
            await f.Click("CancelSessionLifecycle");
            f.Model.ComposerBody.Should().Be("target unsent");
            (await f.Native.Interactions.ReadMetadataAsync(f.Target.Authority.SessionId, f.Native.Token)).Authority.IsActive.Should().BeTrue();
            await f.Click("ChatMarkSessionDone");
            f.Model.CanConfirmSessionLifecycle.Should().BeTrue();
            await f.Click("ConfirmSessionLifecycle");
            f.Model.Status.Should().BeEmpty("confirmation should not be refused: " + f.Model.Status);
            await f.Settle();
            f.Model.Status.Should().BeEmpty();
            var done = await f.Native.Interactions.ReadMetadataAsync(f.Target.Authority.SessionId, f.Native.Token);
            done.Authority.IsActive.Should().BeFalse();
            done.Authority.Generation.Value.Should().Be(f.Target.Authority.Generation.Value + 1);
            done.Metadata.Should().Be(f.Target.Metadata);
            f.Model.ComposerBody.Should().BeEmpty();
            f.Model.SessionFilter = SessionListFilter.Done;
            await f.Settle();
            await f.Select(done);
            f.Model.IsDoneConversation.Should().BeTrue();
            f.Model.CanCompose.Should().BeFalse();
            f.View.FindControl<Button>("ResumeDoneConversation")!.IsEffectivelyVisible.Should().BeTrue();
            await f.Click("ResumeDoneConversation");
            await f.Click("ConfirmSessionLifecycle");
            await f.Settle();
            (await f.Native.Interactions.ReadMetadataAsync(f.Target.Authority.SessionId, f.Native.Token)).Authority.IsActive.Should().BeTrue();
            f.Model.SessionFilter = SessionListFilter.All;
            await f.Settle();
            await f.Select(f.Other);
            f.Model.ComposerBody.Should().Be("other unsent \u03a9");
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Group_headers_ignore_real_pointer_and_keyboard_selection_and_ordinals_use_same_rows()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            var filter = f.View.FindControl<ComboBox>("SessionLifecycleFilter")!;
            filter.IsEffectivelyVisible.Should().BeTrue();
            filter.SelectedItem = SessionListFilter.All;
            await f.Settle();
            f.Window.UpdateLayout();
            var rows = f.Model.Sessions.ToArray();
            rows.Should().HaveCountLessThanOrEqualTo(25);
            rows.Select(row => row.Authority.IsActive).Should().BeInDescendingOrder();
            var list = f.View.FindControl<ListBox>("SessionList")!;
            list.Items.Cast<SessionWorkspaceEntry>().Should().Equal(rows);
            var headers = list.GetVisualDescendants().OfType<TextBlock>()
                .Where(block => block.Classes.Contains("session-group") && block.IsEffectivelyVisible).ToArray();
            headers.Select(header => header.Text).Should().Equal("Active", "Done");
            await f.Select(rows[0]);
            f.Window.UpdateLayout();
            var doneHeader = list.GetVisualDescendants().OfType<TextBlock>()
                .Single(block => block.Classes.Contains("session-group") && string.Equals(block.Text, "Done", StringComparison.Ordinal));
            var point = doneHeader.TranslatePoint(new Point(5, 5), f.Window)!.Value;
            f.Window.MouseDown(point, MouseButton.Left);
            f.Window.MouseUp(point, MouseButton.Left);
            await f.View.Operation;
            f.Model.SelectedSessionRecord.Should().Be(rows[0], "the Done heading must not select its containing session row");
            var beforeDone = rows.Length - 2;
            await f.Select(rows[beforeDone]);
            var first = (ListBoxItem)list.ContainerFromIndex(beforeDone)!;
            first.Focus().Should().BeTrue();
            f.Window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            f.Window.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            await f.View.Operation;
            f.Model.SelectedSessionRecord.Should().Be(rows[^1], "the heading is not a keyboard-selection step");
            await f.Controller.CaptureSessionSelection(2, static () => true)();
            f.Model.SelectedSessionRecord.Should().Be(rows[1]);
            filter.SelectedItem = SessionListFilter.Active;
            await f.Settle();
            f.Model.Sessions.Should().OnlyContain(row => row.Authority.IsActive);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Done_only_browsing_is_passive_and_empty_done_page_creates_nothing()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            var before = await f.Native.Interactions.ReadRetentionObservationAsync(f.Done.Authority.SessionId, f.Native.Token);
            var ids = f.Model.Sessions.Select(row => row.Authority.SessionId).ToArray();
            f.Model.SessionFilter = SessionListFilter.Done;
            await f.Settle();
            f.Model.SelectedSessionRecord!.Authority.Should().Be(f.Done.Authority);
            f.Model.CanPrepareChatModel.Should().BeFalse();
            await f.View.ModelPreparationOperation;
            var after = await f.Native.Interactions.ReadRetentionObservationAsync(f.Done.Authority.SessionId, f.Native.Token);
            after.MatchesRecordedState(before).Should().BeTrue();
            f.Admission.Calls.Should().Be(0);
            await f.Click("ChatDeleteSession");
            await f.Click("ConfirmSessionDelete");
            await f.Settle();
            f.Model.Status.Should().BeEmpty();
            f.Model.Sessions.Should().BeEmpty();
            f.Model.SelectedSessionRecord.Should().BeNull();
            f.Model.SessionFilter = SessionListFilter.All;
            await f.Settle();
            f.Model.Sessions.Select(row => row.Authority.SessionId).Should().BeEquivalentTo(ids.Where(id => id != f.Done.Authority.SessionId));
        });
    }

    [Fact]
    public async Task Delete_requires_separate_confirmation_and_cancel_keeps_target_and_unrelated_buffers()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Target);
            f.Model.ComposerBody = "kept until confirmed";
            await f.Click("ChatDeleteSession");
            f.Model.HasSessionDeleteReview.Should().BeTrue();
            f.Model.SessionDeleteReviewText.Should().Contain(f.Target.Metadata!.Name.Value)
                .And.Contain("Perpetual grants").And.Contain("provider copies").And.Contain("cannot be undone");
            (await f.Native.Interactions.ReadHistoryAsync(f.Target.Authority.SessionId, null, 25, f.Native.Token)).Disposed.Should().BeFalse();
            await f.Click("CancelSessionDelete");
            f.Model.ComposerBody.Should().Be("kept until confirmed");
            f.Model.HasSessionDeleteReview.Should().BeFalse();
            await f.Click("ChatDeleteSession");
            await f.Click("ConfirmSessionDelete");
            await f.Settle();
            f.Model.Status.Should().BeEmpty();
            (await f.Native.Interactions.ReadHistoryAsync(f.Target.Authority.SessionId, null, 25, f.Native.Token)).Disposed.Should().BeTrue();
            (await f.Native.Interactions.ReadMetadataAsync(f.Other.Authority.SessionId, f.Native.Token)).Authority.Should().Be(f.Other.Authority);
            f.Model.Sessions.Should().NotContain(row => row.Authority.SessionId == f.Target.Authority.SessionId);
        });
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("name")]
    [InlineData("hidden")]
    [InlineData("input")]
    [InlineData("generation")]
    [InlineData("closed")]
    public async Task Changed_native_review_cannot_delete_or_complete_another_target(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Target);
            await f.Click("ChatDeleteSession");
            switch (boundary)
            {
                case "selection": await f.Select(f.Other); break;
                case "name":
                    await f.Native.Sessions.RenameAsync(f.Target.Authority.SessionId, f.Target.Authority.Generation,
                        f.Target.Metadata!.Revision.Value, new("changed name"), RequestOrigin.LocalUi, f.Native.Token);
                    break;
                case "hidden": f.Window.Hide(); break;
                case "input": f.Model.ComposerBody = "new input"; break;
                case "generation":
                    await f.Native.Sessions.ChangeLifecycleAsync(f.Target.Authority.SessionId,
                        f.Target.Authority.Generation, false, RequestOrigin.LocalUi, f.Native.Token);
                    break;
                case "closed": f.Model.Close(); break;
            }
            await f.Click("ConfirmSessionDelete");
            if (!string.Equals(boundary, "closed", StringComparison.Ordinal)) { await f.Settle(); }
            (await f.Native.Interactions.ReadHistoryAsync(f.Target.Authority.SessionId, null, 25, f.Native.Token)).Disposed.Should().BeFalse();
            (await f.Native.Interactions.ReadMetadataAsync(f.Other.Authority.SessionId, f.Native.Token)).Authority.Should().Be(f.Other.Authority);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Earlier_confirmation_key_gesture_cannot_accept_a_replacement_review()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Target);
            await f.Click("ChatDeleteSession");
            var confirm = f.View.FindControl<Button>("ConfirmSessionDelete")!;
            confirm.Focus().Should().BeTrue();
            f.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
            await f.Click("CancelSessionDelete");
            await f.Click("ChatDeleteSession");
            f.Model.HasSessionDeleteReview.Should().BeTrue();
            confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.View.Operation;
            (await f.Native.Interactions.ReadHistoryAsync(f.Target.Authority.SessionId, null, 25, f.Native.Token)).Disposed.Should().BeFalse();
            f.Model.HasSessionDeleteReview.Should().BeTrue("the stale gesture must not consume the replacement review");
            await f.Click("CancelSessionDelete");
        });
    }

    [Fact]
    public async Task Rename_retires_done_review_before_it_can_apply_to_the_new_name()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Target);
            await f.Click("ChatMarkSessionDone");
            f.Model.CanConfirmSessionLifecycle.Should().BeTrue();
            await f.Native.Sessions.RenameAsync(f.Target.Authority.SessionId, f.Target.Authority.Generation,
                f.Target.Metadata!.Revision.Value, new("New explicit name"), RequestOrigin.LocalUi, f.Native.Token);
            Dispatcher.UIThread.RunJobs();
            await f.Click("ConfirmSessionLifecycle");
            var actual = await f.Native.Interactions.ReadMetadataAsync(f.Target.Authority.SessionId, f.Native.Token);
            actual.Authority.Should().Be(f.Target.Authority);
            actual.Metadata!.Name.Value.Should().Be("New explicit name");
            f.Model.HasSessionLifecycleReview.Should().BeFalse();
        });
    }

    [Fact]
    public async Task Busy_work_is_not_stopped_or_abandoned_by_done_or_delete()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            var target = f.Model.Sessions.Single(row => string.Equals(row.Metadata?.Name.Value,
                "Busy fixture session", StringComparison.Ordinal));
            await f.Select(target);
            var tasks = await f.Native.Interactions.ReadTaskPageAsync(target.Authority.SessionId, null, 25, f.Native.Token);
            await f.Click("ChatMarkSessionDone");
            await f.Click("ConfirmSessionLifecycle");
            await f.Settle();
            (await f.Native.Interactions.ReadMetadataAsync(target.Authority.SessionId, f.Native.Token)).Authority.Should().Be(target.Authority);
            await f.Select(target);
            await f.Click("ChatDeleteSession");
            f.Model.HasSessionDeleteReview.Should().BeFalse();
            (await f.Native.Interactions.ReadTaskPageAsync(target.Authority.SessionId, null, 25, f.Native.Token)).Records
                .Should().Contain(tasks.Records);
            (await f.Native.Interactions.ReadHistoryAsync(target.Authority.SessionId, null, 25, f.Native.Token)).Disposed.Should().BeFalse();
            f.Admission.Calls.Should().Be(0);
        });
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly bool isolated;
        internal Fixture(bool isolated = false)
        {
            this.isolated = isolated;
            Native = new(Path.GetFullPath("."), silentCaption: true, interactionCheckpoint: Gate);
        }

        internal CommitGate Gate { get; } = new();
        internal NativeUxFixtureSession Native { get; }
        internal Admission Admission { get; } = new();
        internal SessionsWindowController Controller { get; private set; } = null!;
        private ResponseWindowController? responses;
        internal ResponseWindow Window { get; private set; } = null!;
        internal SessionInteractionView View => Window.SessionView;
        internal SessionsViewModel Model => (SessionsViewModel)View.DataContext!;
        internal Popup Menu => View.FindControl<Popup>("SessionSwitcherMenu")!;
        internal SessionWorkspaceEntry Target { get; private set; } = null!;
        internal SessionWorkspaceEntry Other { get; private set; } = null!;
        internal SessionWorkspaceEntry Done { get; private set; } = null!;

        internal async Task Initialize()
        {
            await Native.InitializeAsync();
            if (isolated)
            {
                foreach (var seed in (await ReadMetadata()).Records)
                {
                    await Native.Sessions.RenameAsync(seed.Authority.SessionId, seed.Authority.Generation,
                        seed.Metadata!.Revision.Value, new("Kora version"), RequestOrigin.LocalUi, Native.Token);
                }
            }
            Target = await Native.Sessions.CreateAsync(new("Target conversation"), RequestOrigin.LocalUi, Native.Token);
            Other = await Native.Sessions.CreateAsync(new("Other conversation"), RequestOrigin.LocalUi, Native.Token);
            var done = await Native.Sessions.CreateAsync(new("Done conversation"), RequestOrigin.LocalUi, Native.Token);
            Done = done with { Authority = await Native.Sessions.ChangeLifecycleAsync(done.Authority.SessionId,
                done.Authority.Generation, false, RequestOrigin.LocalUi, Native.Token) };
            var conversation = new SessionConversationService(Native.Interactions, Native.Interactions, Native.Sessions,
                Native.Access, Admission, Native.Time, NullLogger<SessionConversationService>.Instance);
            responses = new(Native.Main, NullLogger<ResponseWindowController>.Instance);
            Controller = new(Native.Main, Native.Sessions, Native.Evidence, Native.Access,
                NullLogger<SessionsViewModel>.Instance, conversation: conversation);
            Controller.CreateInteraction = (model, owner) => Window = responses.PrepareSessions(model, owner, Controller.Open);
            Controller.Bind();
            await Controller.ShowInteractionAsync(true, static () => true);
            await Settle();
            Model.SessionFilter = SessionListFilter.All;
            await Settle();
        }

        internal async Task Select(SessionWorkspaceEntry entry)
        {
            View.FindControl<ListBox>("SessionList")!.SelectedItem = Model.Sessions.Single(row => row.Authority.SessionId == entry.Authority.SessionId);
            await View.Operation;
            await Settle();
        }

        internal ListBoxItem Row(SessionWorkspaceEntry entry)
        {
            var list = View.FindControl<ListBox>("SessionList")!;
            var item = Model.Sessions.Single(row => row.Authority.SessionId == entry.Authority.SessionId);
            list.ScrollIntoView(item);
            Window.UpdateLayout();
            return (ListBoxItem)list.ContainerFromItem(item)!;
        }

        internal ContextMenu RightClick(SessionWorkspaceEntry entry)
        {
            var row = Row(entry);
            var name = row.GetVisualDescendants().OfType<TextBlock>()
                .Single(b => string.Equals(b.Text, entry.Metadata!.Name.Value, StringComparison.Ordinal));
            var point = name.TranslatePoint(new Point(4, 4), Window)!.Value;
            Window.MouseMove(point);
            Window.MouseDown(point, MouseButton.Right);
            Window.MouseUp(point, MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            row.ContextMenu.Should().NotBeNull();
            row.ContextMenu!.IsOpen.Should().BeTrue();
            return row.ContextMenu;
        }

        internal async Task Choose(ContextMenu menu, string label)
        {
            menu.IsOpen.Should().BeTrue();
            var item = menu.Items.OfType<MenuItem>()
                .Single(option => string.Equals(option.Header as string, label, StringComparison.Ordinal));
            item.IsEnabled.Should().BeTrue();
            var host = TopLevel.GetTopLevel(item)!;
            host.UpdateLayout();
            var point = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), host)!.Value;
            host.MouseMove(point);
            host.MouseDown(point, MouseButton.Left);
            host.MouseUp(point, MouseButton.Left);
            await Settle();
        }

        internal async Task Collapse()
        {
            if (Window.IsExpanded)
            { Window.FindControl<Button>("CollapseWorkbench")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            await Settle();
            Window.UpdateLayout();
        }

        internal async Task OpenSwitcher()
        {
            View.FindControl<ToggleButton>("SessionSwitcherButton")!.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            await View.Operation.WaitAsync(Native.Token);
            Window.UpdateLayout();
            Menu.IsOpen.Should().BeTrue();
        }

        internal Button[] Options() => Menu.Child!.GetLogicalDescendants().OfType<Button>()
            .Where(button => button.Tag is SessionWorkspaceEntry).ToArray();

        internal async Task<SessionPage<SessionWorkspaceEntry>> ReadMetadata()
        {
            using var read = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
            return await Native.Sessions.ReadMetadataAsync(null, 50, Native.Token);
        }

        internal async Task Click(string name)
        {
            var button = View.FindControl<Button>(name)!;
            if (!name.StartsWith("Confirm", StringComparison.Ordinal))
            { button.IsEnabled.Should().BeTrue("the requested native action " + name + " must be available; " + Model.Status); }
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await View.Operation;
            Dispatcher.UIThread.RunJobs();
        }

        internal async Task Settle()
        {
            for (var attempt = 0; attempt < 8; attempt++)
            {
                Dispatcher.UIThread.RunJobs();
                await Model.ListReloadOperation.WaitAsync(Native.Token);
                await View.Operation.WaitAsync(Native.Token);
                await View.AutomaticSelection.WaitAsync(Native.Token);
                Dispatcher.UIThread.RunJobs();
                if (Model.CanRead) { return; }
            }
            Model.CanRead.Should().BeTrue("owned native reads must settle");
        }

        public async ValueTask DisposeAsync()
        {
            Gate.Release();
            Controller?.Dispose();
            responses?.Dispose();
            await Native.DisposeAsync();
            Gate.Dispose();
        }
    }

    private sealed class CommitGate : IHostInteractionTransactionCheckpoint, IDisposable
    {
        private readonly ManualResetEventSlim release = new();
        private int armed;
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal void Arm() => Interlocked.Exchange(ref armed, 1);
        internal void Release() => release.Set();
        public void BeforeAudit(SqliteConnection connection, SqliteTransaction transaction) { }
        public void BeforeCommit(SqliteConnection connection, SqliteTransaction transaction)
        {
            if (Interlocked.Exchange(ref armed, 0) != 1) { return; }
            Entered.TrySetResult();
            if (!release.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken))
            { throw new TimeoutException("The synthetic compact-menu read gate was not released."); }
        }
        public void Dispose() => release.Dispose();
    }

    private sealed class Admission : IModelTurnAdmission
    {
        internal int Calls { get; private set; }
        public bool IsQuiescent => true;
        public Task<ModelTurnAdmission> AdmitAsync(ModelTurnChoice choice, ModelContextEnvelope context,
            ModelHandoffReview? review, CancellationToken token)
        {
            Calls++;
            return Task.FromResult(new ModelTurnAdmission(new(ModelTurnOutcome.Unavailable, ModelTurnReason.GenerationNotEnabled)));
        }
    }
}
