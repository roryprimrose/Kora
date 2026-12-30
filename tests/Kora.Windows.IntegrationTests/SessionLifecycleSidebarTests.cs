using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Core.Dependencies;
using Kora.Core.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.NativeUxFixture;
using Kora.Windows.Storage;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed partial class SessionLifecycleSidebarTests
{
    [Fact]
    public Task Conversation_permissions_expand_compact_Chat_once_and_close_without_revocation() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(exactGrants: true);
            await f.Initialize();
            using var grants = f.BindPermissions();
            var session = f.Model.Sessions.Single(row => row.Authority.SessionId == f.Native.ExactLifecycleSession);
            await f.Select(session);
            f.Model.ComposerBody = "Unsent in this conversation";
            await f.Collapse();
            var shield = f.View.FindControl<Button>("ConversationPermissions")!;
            var hide = f.Window.FindControl<Button>("HideSessionDetails")!;
            hide.IsEffectivelyVisible.Should().BeFalse();
            shield.IsEffectivelyVisible.Should().BeTrue();
            AutomationProperties.GetName(shield).Should().Be("Conversation permissions");
            await f.Click("ConversationPermissions");
            await grants.InventoryOperation;
            f.Window.IsExpanded.Should().BeTrue(f.Model.Status);
            f.Window.ActiveActivity.Should().Be(WorkbenchActivity.Sessions);
            f.Window.PresentedHostedView.Should().BeNull();
            f.View.DetailsVisible.Should().BeTrue();
            var content = f.View.FindControl<ContentControl>("DetailsContent")!;
            var view = content.Content.Should().BeOfType<ExactGrantsView>().Which;
            var state = view.DataContext.Should().BeOfType<ExactGrantsViewModel>().Which;
            if (state.Records.IsEmpty && state.HasNextPage) { await state.NextAsync(f.Native.Token); }
            state.Records.Should().ContainSingle().Which.Grant.Should().Be(f.Native.ExactLifecycleTarget);
            await f.Click("ConversationPermissions");
            await grants.InventoryOperation;
            content.Content.Should().BeSameAs(view);
            var tabs = f.View.FindControl<TabControl>("DocumentTabs")!;
            hide.IsEffectivelyVisible.Should().BeTrue();
            f.Window.UpdateLayout();
            tabs.TranslatePoint(default, f.View.FindControl<Grid>("DetailsPane")!)!.Value.Y.Should().Be(0,
                "no empty action strip should remain above the permissions tabs");
            var item = tabs.Items.OfType<TabItem>().Should().ContainSingle().Which;
            tabs.SelectedItem.Should().BeSameAs(item);
            var buttons = ((StackPanel)item.Header!).Children.OfType<Button>().ToArray();
            buttons.Single(button => button.Name is "OpenDocumentTab").IsFocused.Should().BeTrue();
            buttons.Single(button => button.Name is "CloseDocumentTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            tabs.ItemCount.Should().Be(0);
            f.View.DetailsVisible.Should().BeFalse();
            hide.IsEffectivelyVisible.Should().BeFalse();
            f.Window.IsExpanded.Should().BeTrue();
            shield.IsFocused.Should().BeTrue();
            f.Model.SelectedSessionRecord.Should().Be(session);
            f.Model.ComposerBody.Should().Be("Unsent in this conversation");
            view.DataContext.Should().BeNull();
            (await f.Native.Interactions.InspectExactGrantAsync(f.Native.ExactLifecycleTarget.Id, f.Native.Token))!
                .Grant.Should().Be(f.Native.ExactLifecycleTarget);
        });

    [Fact]
    public Task Conversation_permission_tabs_recheck_the_original_session_and_retire_when_done() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(exactGrants: true);
            await f.Initialize();
            using var grants = f.BindPermissions();
            var session = f.Model.Sessions.Single(row => row.Authority.SessionId == f.Native.ExactLifecycleSession);
            await f.Select(f.Other);
            await f.Choose(f.RightClick(session), "Permissions...");
            await grants.InventoryOperation;
            f.Model.SelectedSessionRecord.Should().Be(session);
            var tabs = f.View.FindControl<TabControl>("DocumentTabs")!;
            var content = f.View.FindControl<ContentControl>("DetailsContent")!;
            var original = content.Content.Should().BeOfType<ExactGrantsView>().Which;
            var stale = ((StackPanel)((TabItem)tabs.Items[0]!).Header!).Children.OfType<Button>()
                .Single(button => button.Name is "CloseDocumentTab");
            await f.Select(f.Other);
            original.DataContext.Should().BeNull();
            content.Content.Should().BeNull();
            tabs.ItemCount.Should().Be(0);
            await f.Select(session);
            f.View.DetailsVisible.Should().BeFalse();
            tabs.ItemCount.Should().Be(1);
            await f.View.ShowAvailableDetailsAsync(f.Model, choose: true);
            f.Window.UpdateLayout();
            ((StackPanel)((TabItem)tabs.Items[0]!).Header!).Children.OfType<Button>()
                .Single(button => button.Name is "OpenDocumentTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.View.Operation;
            await grants.InventoryOperation;
            stale.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var reopened = content.Content.Should().BeOfType<ExactGrantsView>().Which;
            reopened.Should().NotBeSameAs(original);
            await f.Native.AdvanceExactLifecycleAsync();
            await f.Settle();
            reopened.DataContext.Should().BeNull();
            tabs.ItemCount.Should().Be(0);
            f.View.DetailsVisible.Should().BeFalse();
            await f.Model.SelectExactAsync(session.Authority.SessionId, static () => true, f.Native.Token);
            await f.Settle();
            var done = await f.Native.Interactions.ReadMetadataAsync(session.Authority.SessionId, f.Native.Token);
            done.Authority.SessionId.Should().Be(session.Authority.SessionId);
            done.Authority.IsActive.Should().BeFalse();
            done.Authority.Generation.Value.Should().Be(session.Authority.Generation.Value + 1);
            f.Model.SelectedSessionRecord.Should().Be(done, f.Model.Status);
            f.View.FindControl<Button>("ConversationPermissions")!.IsEnabled.Should().BeFalse();
            tabs.ItemCount.Should().Be(0);
            await f.Click("ResumeDoneConversation");
            await f.Settle();
            var restored = await f.Native.Interactions.ReadMetadataAsync(session.Authority.SessionId, f.Native.Token);
            restored.Authority.IsActive.Should().BeTrue(f.Model.Status);
            restored.Authority.Generation.Value.Should().Be(done.Authority.Generation.Value + 1);
            f.Model.SelectedSessionRecord.Should().Be(restored);
            f.View.FindControl<Button>("ConversationPermissions")!.IsEnabled.Should().BeTrue();
            tabs.ItemCount.Should().Be(0);
            content.Content.Should().BeNull();
        });

    [Fact]
    public Task Conversation_reader_tabs_share_the_inventory_lifetime_and_ignore_late_publication() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(exactGrants: true);
            await f.Initialize();
            using var grants = f.BindPermissions();
            await f.Select(f.Model.Sessions.Single(row => row.Authority.SessionId == f.Native.ExactLifecycleSession));
            await f.Click("ConversationPermissions");
            await grants.InventoryOperation;
            var content = f.View.FindControl<ContentControl>("DetailsContent")!;
            var view = content.Content.Should().BeOfType<ExactGrantsView>().Which;
            var model = view.DataContext.Should().BeOfType<ExactGrantsViewModel>().Which;
            if (model.Records.IsEmpty && model.HasNextPage) { await model.NextAsync(f.Native.Token); }
            var row = model.PermissionRows.Single();
            var publish = view.PresentConversationDocument!;
            publish(row, null, "Component").Should().BeTrue();
            publish(row, null, "Component").Should().BeTrue();
            var tabs = f.View.FindControl<TabControl>("DocumentTabs")!;
            tabs.ItemCount.Should().Be(2);
            tabs.SelectedIndex.Should().Be(1);
            tabs.SelectedItem = tabs.Items[0];
            await f.View.Operation;
            tabs.SelectedIndex.Should().Be(0);
            content.Content.Should().BeSameAs(view);
            f.Native.Main.CloseForObservedPrivacyEvent("Synthetic permission retirement", hidePresentation: true);
            await f.Native.Main.PrivacyClosureTask;
            publish(row, null, "Component").Should().BeFalse();
            content.Content.Should().BeNull();
            tabs.ItemCount.Should().Be(0);
        });

    [Fact]
    public Task Manage_saved_permissions_leaves_Chat_for_the_persistent_inventory() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(exactGrants: true);
            await f.Initialize();
            using var grants = f.BindPermissions();
            await f.Select(f.Target);
            await f.Click("ConversationPermissions");
            await grants.InventoryOperation;
            var scoped = (ExactGrantsView)f.View.FindControl<ContentControl>("DetailsContent")!.Content!;
            scoped.FindControl<Button>("ManageSavedPermissions")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await grants.InventoryOperation;
            f.Window.ActiveActivity.Should().Be(WorkbenchActivity.Permissions);
            scoped.DataContext.Should().BeNull();
            f.View.DetailsVisible.Should().BeFalse();
            var saved = f.Window.PresentedHostedView.Should().BeOfType<ExactGrantsView>().Which;
            var model = saved.DataContext.Should().BeOfType<ExactGrantsViewModel>().Which;
            if (model.Records.IsEmpty && model.HasNextPage) { await model.NextAsync(f.Native.Token); }
            model.Records.Should().ContainSingle().Which.Grant.Should().Be(f.Native.ExactPerpetual);
        });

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
                "Rename", "Mark done", "Delete session...", "Permissions...");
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
    public async Task Tick_preserves_layout_and_protects_unsent_text_in_the_hovered_active_session()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(isolated: true, reopenedAccess: true);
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
            await SettleList(f);
            f.Model.Status.Should().BeEmpty();
            f.Model.SelectedSessionRecord.Should().Be(f.Other);
            f.Model.ComposerBody.Should().Be("other unsent");
            var done = await f.Native.Interactions.ReadMetadataAsync(f.Target.Authority.SessionId, f.Native.Token);
            done.Authority.IsActive.Should().BeFalse();
            await f.Choose(f.RightClick(done), "Restore session");
            await SettleList(f);
            f.Model.SelectedSessionRecord.Should().Be(f.Other);
            f.Model.ComposerBody.Should().Be("other unsent");
            var restored = await f.Native.Interactions.ReadMetadataAsync(done.Authority.SessionId, f.Native.Token);
            restored.Authority.IsActive.Should().BeTrue();
            await f.Select(restored);
            f.Model.ComposerBody.Should().Be("target unsent");
            f.Model.CanCompose.Should().BeTrue();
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
            menu.Items.OfType<MenuItem>().Select(item => item.Header).Should().Contain("Restore session").And.NotContain("Mark done");
            await f.Choose(menu, "Restore session");
            f.Model.SelectedSessionRecord.Should().Be(f.Other);
            (await f.Native.Interactions.ReadMetadataAsync(f.Done.Authority.SessionId, f.Native.Token)).Authority.IsActive.Should().BeTrue(f.Model.Status);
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
            f.Model.SelectedSessionRecord.Should().Be(f.Other);
            f.Model.HasRowDeleteReview.Should().BeTrue(f.Model.Status);
            f.Model.SessionDeletePrompt.Should().Be("Delete \"" + f.Target.Metadata!.Name.Value + "\"?");
            await f.Click("CancelSessionDelete");
            f.Model.HasSessionDeleteReview.Should().BeFalse();
            row.IsFocused.Should().BeTrue();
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
            await f.Initialize(doneInput: "kept done-session input");
            await f.Select(f.Target);
            f.Model.ComposerBody = "active unsent input";
            f.Model.SessionFilter = filter;
            await f.Settle();
            await f.Select(f.Done);
            f.Model.ComposerBody.Should().BeEmpty();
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
            f.Model.ComposerBody.Should().BeEmpty();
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
            f.Window.FindControl<Button>("ExpandSessions")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Settle();
            await f.Select(f.Done);
            await f.Click("ResumeDoneConversation");
            f.Model.ComposerBody.Should().Be("kept done-session input");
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
            await f.Select(f.Done);
            var created = new List<SessionWorkspaceEntry> { f.Target, f.Other };
            for (var index = 0; index < 53; index++)
            { created.Add(await f.Native.Sessions.CreateAsync(new($"Paged conversation {index}"), RequestOrigin.LocalUi, f.Native.Token)); }
            var ordered = created.OrderBy(entry => entry.Authority.SessionId.Value.ToString("D"), StringComparer.Ordinal).ToArray();
            foreach (var entry in ordered[..^1])
            {
                await f.Native.Sessions.ChangeLifecycleAsync(entry.Authority.SessionId, entry.Authority.Generation,
                    false, RequestOrigin.LocalUi, f.Native.Token);
            }
            await SettleList(f);
            using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request))
            {
                var first = await f.Native.Sessions.SearchListAsync(SessionListSearchKind.Browse, SessionListFilter.Active,
                    string.Empty, null, 25, f.Native.Token);
                first.Records.Should().BeEmpty();
                first.Next.Should().NotBeNull();
            }
            await f.Collapse();
            // A passive work refresh can replace the selected record independently of the switcher.
            await f.Model.HoldPassiveObservationAsync();
            try
            {
                var rows = f.Model.Sessions.ToArray();
                var selected = f.Model.SelectedSessionRecord;
                await f.OpenSwitcher();
                f.Options().Should().ContainSingle().Which.Tag.Should().Be(ordered[^1]);
                f.Model.Sessions.Should().Equal(rows);
                f.Model.SelectedSessionRecord.Should().BeSameAs(selected);
                f.Model.SessionFilter.Should().Be(SessionListFilter.Done);
                f.Admission.Calls.Should().Be(0);
            }
            finally { f.Model.ReleasePassiveObservation(); }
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
            await f.Select(f.Done);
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
    public async Task Native_done_and_restore_preserve_other_input_and_exact_named_history()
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
            AssertDoneComposer(f.View, done: true);
            await f.Click("ResumeDoneConversation");
            await f.Settle();
            f.Model.CanCompose.Should().BeTrue(f.Model.Status);
            f.Model.ComposerBody.Should().Be("target unsent");
            AssertDoneComposer(f.View, done: false);
            var composer = f.View.FindControl<TextBox>("SessionComposer")!;
            composer.IsEffectivelyEnabled.Should().BeTrue();
            composer.IsReadOnly.Should().BeFalse();
            composer.Text.Should().Be("target unsent");
            (await f.Native.Interactions.ReadMetadataAsync(f.Target.Authority.SessionId, f.Native.Token)).Authority.IsActive.Should().BeTrue();
            f.Model.SessionFilter = SessionListFilter.All;
            await f.Settle();
            await f.Select(f.Other);
            f.Model.ComposerBody.Should().Be("other unsent \u03a9");
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public Task GroupedRowsOnlyAddASecondLineWhenAttentionIsNeeded() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Other);
            var active = f.Row(f.Target);
            var done = f.Row(f.Done);
            static string?[] VisibleText(ListBoxItem row) => row.GetVisualDescendants().OfType<TextBlock>()
                .Where(block => block.IsEffectivelyVisible).Select(block => block.Text).ToArray();

            VisibleText(active).Should().Equal("Target conversation");
            VisibleText(done).Should().Equal("Done conversation");
            AutomationProperties.GetName(active).Should().Be("Target conversation");
            AutomationProperties.GetName(done).Should().Be("Done conversation");
            var singleLineHeight = active.Bounds.Height;

            f.Model.MarkAttention(f.Target.Authority.SessionId, SessionAttentionReason.Question);
            f.Window.UpdateLayout();
            VisibleText(active).Should().Equal("Target conversation", "Needs an answer");
            active.Bounds.Height.Should().BeGreaterThan(singleLineHeight);

            f.Model.ClearAttention(f.Target.Authority.SessionId, SessionAttentionReason.Question);
            f.Window.UpdateLayout();
            VisibleText(active).Should().Equal("Target conversation");
            active.Bounds.Height.Should().Be(singleLineHeight);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Separate_groups_preserve_chat_selection_and_support_pointer_and_keyboard_toggles(bool dark)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            f.Window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            f.Window.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Kora/"))
            { Source = new Uri("avares://Kora/Assets/ThemeResources.axaml") });
            f.View.FindControl<ComboBox>("SessionLifecycleFilter").Should().BeNull();
            await f.Settle();
            f.Window.UpdateLayout();
            var rows = f.Model.Sessions.ToArray();
            rows.Should().HaveCountLessThanOrEqualTo(25);
            rows.Select(row => row.Authority.IsActive).Should().BeInDescendingOrder();
            var active = f.View.FindControl<Expander>("ActiveSessionGroup")!;
            var done = f.View.FindControl<Expander>("DoneSessionGroup")!;
            var activeList = f.View.FindControl<ListBox>("ActiveSessionList")!;
            var doneList = f.View.FindControl<ListBox>("DoneSessionList")!;
            activeList.Items.Cast<SessionWorkspaceEntry>().Concat(doneList.Items.Cast<SessionWorkspaceEntry>()).Should().Equal(rows);
            active.IsExpanded.Should().BeTrue();
            done.IsExpanded.Should().BeTrue();
            await f.Select(f.Target);
            f.Model.ComposerBody = "unsent text stays with the open chat";
            f.Window.UpdateLayout();
            using (f.Window.CaptureRenderedFrame()) { }
            var target = f.Row(f.Target);
            var activeHeader = active.GetVisualDescendants().OfType<ToggleButton>().Single();
            var doneHeader = done.GetVisualDescendants().OfType<ToggleButton>().Single();
            foreach (var header in new[] { activeHeader, doneHeader })
            {
                header.GetVisualAncestors().OfType<ListBoxItem>().Should().BeEmpty();
                header.FontSize.Should().Be(11);
                var name = target.GetVisualDescendants().OfType<TextBlock>().Single(block =>
                    string.Equals(block.Text, f.Target.Metadata!.Name.Value, StringComparison.Ordinal));
                header.FontSize.Should().BeLessThan(name.FontSize);
                header.Foreground.Should().BeAssignableTo<ISolidColorBrush>();
                ((ISolidColorBrush)header.Foreground!).Color.Should().NotBe(((ISolidColorBrush)name.Foreground!).Color);
                var point = header.TranslatePoint(new Point(15, 12), f.Window)!.Value;
                f.Window.MouseMove(point);
                Dispatcher.UIThread.RunJobs();
                header.IsPointerOver.Should().BeTrue();
                ((ISolidColorBrush)header.Background!).Color.A.Should().Be(0);
                target.IsPointerOver.Should().BeFalse("the group header has its own pointer area");
                var hit = (Visual)f.Window.InputHitTest(point)!;
                hit.GetSelfAndVisualAncestors().Should().Contain(header).And.NotContain(target);
                target.TranslatePoint(default, f.Window)!.Value.Y.Should().NotBe(point.Y);
                f.Window.MouseDown(point, MouseButton.Right);
                f.Window.MouseUp(point, MouseButton.Right);
                target.ContextMenu.Should().BeNull("group headers never open session menus");
            }
            var selected = f.Model.SelectedSessionRecord;
            var conversation = f.Model.InteractionTarget;
            var retention = await f.Native.Interactions.ReadRetentionObservationAsync(f.Target.Authority.SessionId, f.Native.Token);
            var activePoint = activeHeader.TranslatePoint(new Point(15, 12), f.Window)!.Value;
            f.Window.MouseDown(activePoint, MouseButton.Left);
            f.Window.MouseUp(activePoint, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            active.IsExpanded.Should().BeFalse();
            activeHeader.IsPointerOver.Should().BeTrue();
            ((ISolidColorBrush)activeHeader.Background!).Color.A.Should().Be(0);
            done.IsExpanded.Should().BeTrue();
            target.IsEffectivelyVisible.Should().BeFalse();
            doneList.IsEffectivelyVisible.Should().BeTrue();
            f.Model.SelectedSessionRecord.Should().BeSameAs(selected);
            f.Model.ComposerBody.Should().Be("unsent text stays with the open chat");
            f.Model.InteractionTarget.Should().Be(conversation);
            activeHeader.Focus(NavigationMethod.Tab).Should().BeTrue();
            f.Window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            f.Window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            f.Window.UpdateLayout();
            active.IsExpanded.Should().BeTrue();
            target.IsSelected.Should().BeTrue("the current conversation highlight returns on expansion");
            var peer = ControlAutomationPeer.CreatePeerForElement(active);
            peer.GetName().Should().Be("Active sessions");
            var provider = peer.GetProvider<IExpandCollapseProvider>()!;
            provider.Should().NotBeNull();
            provider.ExpandCollapseState.Should().Be(ExpandCollapseState.Expanded);
            doneHeader.Focus(NavigationMethod.Tab).Should().BeTrue();
            f.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            f.Window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            done.IsExpanded.Should().BeFalse();
            active.IsExpanded.Should().BeTrue();
            f.Model.SelectedSessionRecord.Should().BeSameAs(selected);
            f.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            f.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            done.IsExpanded.Should().BeTrue();
            f.Model.ComposerBody.Should().Be("unsent text stays with the open chat");
            (await f.Native.Interactions.ReadRetentionObservationAsync(f.Target.Authority.SessionId, f.Native.Token))
                .MatchesRecordedState(retention).Should().BeTrue();
            var lastActive = rows.Last(row => row.Authority.IsActive);
            await f.Select(lastActive);
            f.Row(lastActive).Focus().Should().BeTrue();
            f.Window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            f.Window.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            await f.View.Operation;
            f.Model.SelectedSessionRecord.Should().Be(rows.First(row => !row.Authority.IsActive),
                "headers are not keyboard-selection steps between session rows");
            await f.Controller.CaptureSessionSelection(2, static () => true)();
            f.Model.SelectedSessionRecord.Should().Be(rows[1]);
            f.Model.SessionFilter = SessionListFilter.Active;
            await f.Settle();
            f.Model.SessionFilter.Should().Be(SessionListFilter.Active, "the management choice remains independent");
            f.Model.Sessions.Should().Contain(row => row.Authority.IsActive).And.Contain(row => !row.Authority.IsActive);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Reopening_a_group_after_private_access_retires_does_not_restore_hidden_names()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Target);
            var group = f.View.FindControl<Expander>("ActiveSessionGroup")!;
            var list = f.View.FindControl<ListBox>("ActiveSessionList")!;
            group.IsExpanded = false;
            f.Native.Access.SetOpen(false);
            await f.Native.Main.PrivacyClosureTask;
            group.IsExpanded = true;
            Dispatcher.UIThread.RunJobs();
            list.ItemCount.Should().Be(0);
            f.View.FindControl<ListBox>("DoneSessionList")!.ItemCount.Should().Be(0);
            f.View.FindControl<ScrollViewer>("SessionGroupViewport")!.IsEffectivelyVisible.Should().BeFalse();
            f.View.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible)
                .Should().NotContain(text => string.Equals(text.Text, f.Target.Metadata!.Name.Value, StringComparison.Ordinal)
                    || string.Equals(text.Text, f.Done.Metadata!.Name.Value, StringComparison.Ordinal));
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Sidebar_includes_both_groups_without_changing_management_filter_or_done_retention()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            var before = await f.Native.Interactions.ReadRetentionObservationAsync(f.Done.Authority.SessionId, f.Native.Token);
            var ids = f.Model.Sessions.Select(row => row.Authority.SessionId).ToArray();
            f.Model.SessionFilter = SessionListFilter.Done;
            await f.Settle();
            await f.Select(f.Done);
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
            f.Model.SessionFilter.Should().Be(SessionListFilter.Done);
            f.Model.Sessions.Select(row => row.Authority.SessionId).Should().BeEquivalentTo(ids.Where(id => id != f.Done.Authority.SessionId));
        });
    }

    [Fact]
    public async Task Narrow_list_has_no_dead_end_paging_and_row_delete_keeps_the_list_with_cancel_focused()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Done);
            f.Window.Width = 490;
            f.Window.UpdateLayout();
            await f.Click("ToggleSessionSidebar");
            f.View.IsConversationPresented.Should().BeFalse();
            f.View.FindControl<ToggleButton>("SessionListMenuButton").Should().BeNull("the list has no actions menu");
            f.Model.HasNextSessionsPage.Should().BeFalse();
            f.View.FindControl<Button>("NextSessions")!.IsEffectivelyVisible.Should().BeFalse(
                "Next page appears only when another page exists");
            var chatActions = f.View.FindControl<ToggleButton>("ChatMenuButton")!;
            AutomationProperties.GetName(chatActions).Should().Be("More session actions for this conversation");
            chatActions.IsEffectivelyVisible.Should().BeFalse();

            var row = f.Row(f.Done);
            row.Focus(NavigationMethod.Tab).Should().BeTrue();
            f.Window.KeyPress(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
            f.Window.KeyRelease(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
            Dispatcher.UIThread.RunJobs();
            await f.Choose(row.ContextMenu!, "Delete session...");
            await f.Settle();
            f.View.IsConversationPresented.Should().BeFalse();
            f.View.IsSessionSidebarPresented.Should().BeTrue();
            chatActions.IsEffectivelyVisible.Should().BeFalse();
            f.Model.SelectedSessionRecord.Should().Be(f.Done);
            f.Model.HasSessionDeleteReview.Should().BeTrue();
            f.DeleteQuestion.FindControl<Button>("CancelSessionDelete")!.IsFocused.Should().BeTrue();
            f.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            f.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            await f.Settle();
            f.Model.HasSessionDeleteReview.Should().BeFalse();
            (await f.Native.Interactions.ReadMetadataAsync(f.Done.Authority.SessionId, f.Native.Token)).Should().Be(f.Done);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Narrow_list_offers_next_page_by_keyboard_only_while_another_page_exists()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            for (var index = 0; index < 30; index++)
            { await f.Native.Sessions.CreateAsync(new($"Paged conversation {index}"), RequestOrigin.LocalUi, f.Native.Token); }
            await SettleList(f);
            f.Window.Width = 490;
            f.Window.UpdateLayout();
            await f.Click("ToggleSessionSidebar");
            await SettleList(f);
            var firstStored = await ReadPage(null);
            var open = f.Model.SelectedSessionRecord?.Authority.SessionId;
            // The open conversation keeps its row even when its place is on a later page.
            var keptOpen = open is { } id && firstStored.Records.All(row => row.Authority.SessionId != id) ? open : null;
            Ids(f.Model.Sessions).Should().BeEquivalentTo(Ids(firstStored.Records).Concat(keptOpen is { } kept ? new[] { kept } : Array.Empty<HostId<SessionIdentity>>()),
                "the list shows the current first page once creation reloads finish");
            f.Model.HasNextSessionsPage.Should().BeTrue("the fixture has more sessions than one page holds");
            var next = f.View.FindControl<Button>("NextSessions")!;
            next.IsEffectivelyVisible.Should().BeTrue();
            AutomationProperties.GetName(next).Should().Be("Next page of sessions");
            var firstPage = f.Model.Sessions.ToArray();
            var list = f.View.SessionListFor(firstPage[0]);
            list.ContainerFromIndex(0)!.Focus(NavigationMethod.Tab).Should().BeTrue();
            for (var press = 0; press < 12 && !next.IsFocused; press++) { Tab(f.Window); }
            next.IsFocused.Should().BeTrue("Tab from the list reaches Next page in the narrow sidebar");

            f.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            f.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            await f.Settle();
            Ids(f.Model.Sessions).Should().BeEquivalentTo(Ids((await ReadPage(firstStored.Next)).Records),
                "Next page reads the page that follows the first one");
            Ids(f.Model.Sessions).Should().NotIntersectWith(Ids(firstPage).Where(row => !row.Equals(keptOpen)),
                "Next page repeats no row from the first page except the open conversation kept there");
            f.Model.HasNextSessionsPage.Should().BeFalse("the second page is the last one");
            next.IsEffectivelyVisible.Should().BeFalse();
            f.Window.FocusManager!.GetFocusedElement().Should().BeOfType<ListBoxItem>(
                "keyboard focus moves to the new page instead of being lost with the hidden button");
            f.Admission.Calls.Should().Be(0);

            async Task<SessionPage<SessionWorkspaceEntry>> ReadPage(Guid? after)
            {
                using var read = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
                return await f.Native.Sessions.ReadListAsync(after, 25, f.Native.Token);
            }

            static IEnumerable<HostId<SessionIdentity>> Ids(IEnumerable<SessionWorkspaceEntry> rows) => rows.Select(row => row.Authority.SessionId).ToArray();
        });
    }

    // Settle can return after its last RunJobs starts another posted list reload, so wait until no new reload starts.
    private static async Task SettleList(Fixture f)
    {
        for (var pass = 0; pass < 16; pass++)
        {
            var reload = f.Model.ListReloadOperation;
            await f.Settle();
            if (ReferenceEquals(reload, f.Model.ListReloadOperation) && reload.IsCompleted) { return; }
        }
        f.Model.ListReloadOperation.IsCompleted.Should().BeTrue("session list reloads after creation must finish");
    }

    [Fact]
    public async Task Pointer_opened_conversation_menu_cycles_focus_and_escape_returns_to_the_opener()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Target);
            var permission = f.Model.CurrentSessionPermission;
            var opener = f.View.FindControl<ToggleButton>("ChatMenuButton")!;
            var menu = f.View.FindControl<Popup>("ChatMenu")!;
            f.Window.UpdateLayout();
            var point = opener.TranslatePoint(new Point(opener.Bounds.Width / 2, opener.Bounds.Height / 2), f.Window)!.Value;
            f.Window.MouseMove(point);
            f.Window.MouseDown(point, MouseButton.Left);
            f.Window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            menu.IsOpen.Should().BeTrue();
            var first = f.View.FindControl<Button>("ChatMarkSessionDone")!;
            first.IsFocused.Should().BeTrue();
            Tab(f.Window);
            f.View.FindControl<Button>("ChatDeleteSession")!.IsFocused.Should().BeTrue();
            Tab(f.Window, RawInputModifiers.Shift);
            first.IsFocused.Should().BeTrue();
            Tab(f.Window, RawInputModifiers.Shift);
            f.View.FindControl<Expander>("ChatRecordsGroup")!.IsKeyboardFocusWithin.Should().BeTrue();
            Tab(f.Window);
            first.IsFocused.Should().BeTrue();
            menu.IsOpen.Should().BeTrue();

            f.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            f.Window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            await f.Settle();
            menu.IsOpen.Should().BeFalse();
            opener.IsFocused.Should().BeTrue();
            f.Model.CurrentSessionPermission.Should().Be(permission);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Conversation_menu_skips_hidden_actions_and_leaves_focus_on_the_delete_review()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Done);
            f.View.FindControl<ToggleButton>("ChatMenuButton")!.Focus(NavigationMethod.Tab).Should().BeTrue();
            f.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            f.Window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Dispatcher.UIThread.RunJobs();
            f.View.FindControl<Button>("ChatDeleteSession")!.IsFocused.Should().BeTrue();
            f.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            f.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            await f.Settle();
            f.View.FindControl<Popup>("ChatMenu")!.IsOpen.Should().BeFalse();
            f.Model.HasSessionDeleteReview.Should().BeTrue();
            f.DeleteQuestion.FindControl<Button>("CancelSessionDelete")!.IsFocused.Should().BeTrue();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Conversation_menu_groups_secondary_actions_and_keyboard_expands_a_group_to_invoke_its_action()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Done);
            f.View.FindControl<Button>("ChatResumeSession").Should().BeNull("Restore is the button shown in the done conversation");
            f.View.FindControl<Button>("ChatMarkSessionDone")!.IsVisible.Should().BeFalse();
            f.View.FindControl<Button>("ResumeDoneConversation")!.IsEffectivelyVisible.Should().BeTrue();

            await f.Select(f.Target);
            var opener = f.View.FindControl<ToggleButton>("ChatMenuButton")!;
            opener.Focus(NavigationMethod.Tab).Should().BeTrue();
            f.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            f.Window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            var menu = f.View.FindControl<Popup>("ChatMenu")!;
            menu.IsOpen.Should().BeTrue();
            Dispatcher.UIThread.RunJobs();
            var items = f.View.FindControl<StackPanel>("ChatMenuItems")!;
            items.Children.Where(item => item.IsVisible && item is not Separator)
                .Select(item => item switch { Button button => button.Content, Expander group => group.Header, _ => item.Name })
                .Should().Equal("Mark session done", "Delete session...", "How long to keep this conversation...",
                    "What Kora uses to answer", "Activity", "Logs and audit");
            var logs = f.View.FindControl<Button>("ReadSessionLogs")!;
            var logReads = 0;
            logs.Click += (_, _) => logReads++;

            var first = f.View.FindControl<Button>("ChatMarkSessionDone")!;
            first.IsFocused.Should().BeTrue();
            var records = f.View.FindControl<Expander>("ChatRecordsGroup")!;
            ToggleButton? header = null;
            for (var press = 0; press < 12 && header is null; press++)
            {
                Tab(f.Window);
                header = f.Window.FocusManager!.GetFocusedElement() is ToggleButton { TemplatedParent: var parent } focused
                    && ReferenceEquals(parent, records) ? focused : null;
            }
            header.Should().NotBeNull("Tab reaches the Logs and audit group");
            AutomationProperties.GetName(header!).Should().Be("Logs and audit for this session");
            records.IsExpanded.Should().BeFalse("secondary records start collapsed");
            f.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            f.Window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Dispatcher.UIThread.RunJobs();
            records.IsExpanded.Should().BeTrue();
            menu.IsOpen.Should().BeTrue("opening a group keeps the menu open");
            Tab(f.Window);
            logs.IsFocused.Should().BeTrue();
            var audit = f.View.FindControl<Button>("ReadSessionAudit")!;
            Tab(f.Window);
            audit.IsFocused.Should().BeTrue();
            Tab(f.Window);
            first.IsFocused.Should().BeTrue();
            Tab(f.Window, RawInputModifiers.Shift);
            audit.IsFocused.Should().BeTrue();
            Tab(f.Window, RawInputModifiers.Shift);
            logs.IsFocused.Should().BeTrue();
            f.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            f.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            await f.Settle();
            logReads.Should().Be(1);
            menu.IsOpen.Should().BeFalse("choosing an action closes the menu");
            f.Admission.Calls.Should().Be(0);
        });
    }

    private static void Tab(Window window, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(Key.Tab, modifiers, PhysicalKey.Tab, null);
        window.KeyRelease(Key.Tab, modifiers, PhysicalKey.Tab, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static readonly string[] DoneHiddenComposerControls =
        ["ComposerInputArea", "SessionComposer", "PreviewMarkdown", "SubmitMessage", "SubmitOptions", "ToolsButton"];
    private static readonly string[] DoneFooterActions = ["PermissionChip", "ModelChip", "AttachmentButton"];

    private static void AssertDoneComposer(Control view, bool done)
    {
        foreach (var name in DoneHiddenComposerControls)
        {
            view.FindControl<Control>(name)!.IsEffectivelyVisible.Should().Be(!done, name);
        }
        // Independent footer actions stay reachable without duplicating them elsewhere.
        foreach (var name in DoneFooterActions)
        {
            view.FindControl<Control>(name)!.IsEffectivelyVisible.Should().BeTrue(name);
        }
        view.FindControl<Control>("SessionComposerBorder")!.IsEffectivelyVisible.Should().BeTrue();
        if (done)
        {
            view.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible)
                .Select(text => text.Text).Should().NotContain(text => text != null && text.Contains("target unsent", StringComparison.Ordinal));
        }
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
            var prompt = "Delete \"" + f.Target.Metadata!.Name.Value + "\"?";
            OrdinaryQuestion();
            f.Model.Detail.Should().Contain("Perpetual grants").And.Contain("knowledge-source bindings",
                "the spoken readback still uses the full inventory even though the question doesn't show it");
            f.Model.CanCompose.Should().BeFalse();
            f.DeleteQuestion.FindControl<Button>("CancelSessionDelete")!.IsFocused.Should().BeTrue();
            (await f.Native.Interactions.ReadHistoryAsync(f.Target.Authority.SessionId, null, 25, f.Native.Token)).Disposed.Should().BeFalse();
            f.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            f.Window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            await f.Settle();
            f.Model.ComposerBody.Should().Be("kept until confirmed");
            f.Model.HasSessionDeleteReview.Should().BeFalse();
            f.Model.CanCompose.Should().BeTrue();

            // A command-opened review keeps its full text and details, and the next ordinary review is short again.
            (await f.Model.ReviewDispositionAsync(new(f.Target.Authority.SessionId.Value, f.Target.Authority.Generation.Value,
                f.Target.Metadata.Revision.Value), RequestOrigin.LocalUi, () => true, () => true, f.Native.Token)).Should().BeTrue();
            await f.Settle();
            f.Model.HasSessionDeleteReview.Should().BeTrue();
            f.Model.HasSessionDeleteDetails.Should().BeTrue();
            f.Model.SessionDeleteReviewText.Should().Contain("haven't sent").And.Contain("provider copies").And.Contain("cannot be undone");
            f.DeleteQuestion.FindControl<Expander>("Inventory")!.IsEffectivelyVisible.Should().BeTrue();
            f.DeleteQuestion.FindControl<Button>("ConfirmSessionDelete")!.Content.Should().Be("Delete session");
            await f.Click("CancelSessionDelete");
            f.Model.HasSessionDeleteReview.Should().BeFalse();
            await f.Click("ChatDeleteSession");
            OrdinaryQuestion();

            await f.Click("CancelSessionDelete");
            f.Model.ComposerBody.Should().Be("kept until confirmed");
            await f.Click("ChatDeleteSession");
            await f.Click("ConfirmSessionDelete");
            await f.Settle();
            f.Model.Status.Should().BeEmpty();
            (await f.Native.Interactions.ReadHistoryAsync(f.Target.Authority.SessionId, null, 25, f.Native.Token)).Disposed.Should().BeTrue();
            (await f.Native.Interactions.ReadMetadataAsync(f.Other.Authority.SessionId, f.Native.Token)).Authority.Should().Be(f.Other.Authority);
            f.Model.Sessions.Should().NotContain(row => row.Authority.SessionId == f.Target.Authority.SessionId);

            void OrdinaryQuestion()
            {
                f.Model.HasSessionDeleteDetails.Should().BeFalse();
                f.Model.SessionDeletePrompt.Should().Be(prompt);
                f.Model.SessionDeleteReviewText.Should().Be("You can't undo this.", "the ordinary question has no unsent-message or inventory text");
                f.DeleteQuestion.FindControl<Expander>("Inventory")!.IsEffectivelyVisible.Should().BeFalse();
                f.DeleteQuestion.GetVisualDescendants().OfType<TextBlock>()
                    .Where(text => text.IsEffectivelyVisible && text.FindAncestorOfType<Button>() is null)
                    .Select(text => text.Text).Should().Equal(prompt, "You can't undo this.");
                f.DeleteQuestion.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible)
                    .Select(button => button.Content).Should().Equal("Cancel", "Delete");
                var automation = new List<string?>();
                void Collect(AutomationPeer peer)
                {
                    automation.Add(peer.GetName());
                    foreach (var child in peer.GetChildren()) { Collect(child); }
                }
                Collect(ControlAutomationPeer.CreatePeerForElement(f.DeleteQuestion));
                automation.Should().NotContain(name => name != null && (name.Contains("inventory", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("deleted and kept", StringComparison.Ordinal) || name.Contains("Perpetual", StringComparison.Ordinal)));
                f.DeleteQuestion.FindControl<Button>("CancelSessionDelete")!.IsFocused.Should().BeTrue();
            }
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
            var confirm = f.DeleteQuestion.FindControl<Button>("ConfirmSessionDelete")!;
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
    public async Task Rename_retires_done_gesture_before_it_can_apply_to_the_new_name()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Target);
            var button = f.Row(f.Target).GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("row-done"));
            f.Row(f.Target).Focus(NavigationMethod.Tab).Should().BeTrue();
            button.Focus(NavigationMethod.Tab).Should().BeTrue();
            f.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            await f.Native.Sessions.RenameAsync(f.Target.Authority.SessionId, f.Target.Authority.Generation,
                f.Target.Metadata!.Revision.Value, new("New explicit name"), RequestOrigin.LocalUi, f.Native.Token);
            Dispatcher.UIThread.RunJobs();
            f.Window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            await f.Settle();
            var actual = await f.Native.Interactions.ReadMetadataAsync(f.Target.Authority.SessionId, f.Native.Token);
            actual.Authority.Should().Be(f.Target.Authority);
            actual.Metadata!.Name.Value.Should().Be("New explicit name");
            f.Model.HasSessionDeleteReview.Should().BeFalse();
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
            await f.Settle();
            f.Model.Status.Should().ContainAny("unfinished work", "pending question");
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
        private readonly bool reopenedAccess;
        private readonly IWorkbenchPlacementPreferences? placementPreferences;
        internal Fixture(bool isolated = false, IWorkbenchPlacementPreferences? placementPreferences = null, bool exactGrants = false,
            bool reopenedAccess = false)
        {
            this.isolated = isolated;
            this.reopenedAccess = reopenedAccess;
            this.placementPreferences = placementPreferences;
            Native = new(Path.GetFullPath("."), silentCaption: !exactGrants, exactGrants: exactGrants, interactionCheckpoint: Gate);
        }

        internal CommitGate Gate { get; } = new();
        internal StaleCheckLogger Logger { get; } = new();
        internal NativeUxFixtureSession Native { get; }
        internal Admission Admission { get; } = new();
        internal SessionsWindowController Controller { get; private set; } = null!;
        internal SessionsPresentationOwner PresentationOwner { get; private set; } = null!;
        private ResponseWindowController? responses;
        internal Task PlacementOperation => responses!.PlacementOperation;
        internal ResponseWindow Window { get; private set; } = null!;
        internal SessionInteractionView View => Window.SessionView;
        internal SessionDeleteQuestion DeleteQuestion => View.FindControl<SessionDeleteQuestion>(
            Model.HasRowDeleteReview ? "RowDeleteQuestion" : "DeleteQuestion")!;
        internal SessionsViewModel Model => (SessionsViewModel)View.DataContext!;
        internal Popup Menu => View.FindControl<Popup>("SessionSwitcherMenu")!;
        internal SessionWorkspaceEntry Target { get; private set; } = null!;
        internal SessionWorkspaceEntry Other { get; private set; } = null!;
        internal SessionWorkspaceEntry Done { get; private set; } = null!;

        internal ExactGrantsWindowController BindPermissions()
        {
            var grants = new ExactGrantsWindowController(Native.Main, Native.Interactions, Native.ExactGrantControl!,
                Native.Access, () => Native.Access.Open, NullLogger<ExactGrantsViewModel>.Instance,
                new PermissionGrantManagementService(Native.Interactions));
            grants.BindWorkbench(() => Window, view => Window.ShowHostedView(WorkbenchActivity.Permissions, view));
            Controller.OpenPermissionGrants = (target, name, admitted) => grants.Open(target, admitted, name);
            Controller.SynchronizePermissionGrants = grants.SynchronizeSessionAdmission;
            responses!.OpenPermissionGrants = () => grants.Open();
            return grants;
        }

        internal async Task Initialize(string? doneInput = null,
            Func<NativeUxFixtureSession, Kora.Application.Configuration.SessionProviderProfileConfigurationService>? profiles = null)
        {
            if (reopenedAccess)
            {
                // Production access has a nonzero revision once bound; reach one before the desktop starts.
                Native.Access.SetOpen(false);
                Native.Access.SetOpen(true);
            }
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
            Done = doneInput is null ? done with { Authority = await Native.Sessions.ChangeLifecycleAsync(done.Authority.SessionId,
                done.Authority.Generation, false, RequestOrigin.LocalUi, Native.Token) } : done;
            var conversation = new SessionConversationService(Native.Interactions, Native.Interactions, Native.Sessions,
                Native.Access, Admission, Native.Time, NullLogger<SessionConversationService>.Instance);
            responses = new(Native.Main, NullLogger<ResponseWindowController>.Instance, placementPreferences: placementPreferences);
            Controller = new(Native.Main, Native.Sessions, Native.Evidence, Native.Access,
                Logger, providers: profiles?.Invoke(Native), conversation: conversation);
            Controller.CreateInteraction = (model, owner) =>
            {
                PresentationOwner = owner;
                return Window = responses.PrepareSessions(model, owner);
            };
            Controller.Bind();
            await Controller.ShowInteractionAsync(true, static () => true);
            await Settle();
            Model.SessionFilter = SessionListFilter.All;
            await Settle();
            if (doneInput is not null) { Done = await MarkDoneWithInput(done, doneInput); }
        }

        internal async Task<SessionWorkspaceEntry> MarkDoneWithInput(SessionWorkspaceEntry active, string body)
        {
            await SettleList(this);
            await Select(active);
            Model.ComposerBody = body;
            await Click("ChatMarkSessionDone");
            await SettleList(this);
            Model.IsDoneConversation.Should().BeTrue(Model.Status);
            return Model.SelectedSessionRecord!;
        }

        internal async Task Select(SessionWorkspaceEntry entry)
        {
            var item = Model.Sessions.Single(row => row.Authority.SessionId == entry.Authority.SessionId);
            if (Model.SessionFilter == SessionListFilter.All)
            { View.FindControl<Expander>(entry.Authority.IsActive ? "ActiveSessionGroup" : "DoneSessionGroup")!.IsExpanded = true; }
            View.SessionListFor(item).SelectedItem = item;
            await View.Operation;
            await Settle();
        }

        internal ListBoxItem Row(SessionWorkspaceEntry entry)
        {
            var item = Model.Sessions.Single(row => row.Authority.SessionId == entry.Authority.SessionId);
            var list = View.SessionListFor(item);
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
            var button = (name is "ConfirmSessionDelete" or "CancelSessionDelete"
                ? DeleteQuestion.FindControl<Button>(name) : View.FindControl<Button>(name))!;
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
            Model.CanRead.Should().BeTrue(
                "owned native reads must settle (presentation: {0}, inspection: {1}, status: {2})",
                Model.CanPresentDetails, Native.Access.CanInspect, Model.Status);
        }

        public async ValueTask DisposeAsync()
        {
            Gate.Release();
            if (Controller is not null) { await Controller.DisposeAsync(); }
            responses?.Dispose();
            if (responses is not null) { await responses.PlacementOperation; }
            await Native.DisposeAsync();
            Gate.Dispose();
        }
    }

    private sealed class StaleCheckLogger : ILogger<SessionsViewModel>
    {
        private readonly List<(EventId Event, LogLevel Level, IReadOnlyList<KeyValuePair<string, object?>> State, string Message)> entries = [];

        internal IReadOnlyList<(EventId Event, LogLevel Level, IReadOnlyList<KeyValuePair<string, object?>> State, string Message)> StaleChecks
        {
            get { lock (entries) { return [.. entries.Where(entry => entry.Event.Id == 317)]; } }
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var values = state as IReadOnlyList<KeyValuePair<string, object?>> ?? [];
            lock (entries) { entries.Add((eventId, logLevel, [.. values], formatter(state, exception))); }
        }
    }

    private sealed class CommitGate : IHostInteractionTransactionCheckpoint, IDisposable
    {
        private readonly ManualResetEventSlim release = new();
        private int armed;
        internal bool RejectCommandCommit { get; set; }
        internal int RejectedCommands { get; private set; }
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal void Arm() => Interlocked.Exchange(ref armed, 1);
        internal void Release() => release.Set();
        public void BeforeAudit(SqliteConnection connection, SqliteTransaction transaction) { }
        public void BeforeCommit(SqliteConnection connection, SqliteTransaction transaction)
        {
            if (RejectCommandCommit)
            {
                using var query = connection.CreateCommand();
                query.Transaction = transaction;
                query.CommandText = "SELECT 1 FROM conversation_kora_entries LIMIT 1";
                if (query.ExecuteScalar() is not null)
                {
                    RejectedCommands++;
                    throw new IOException("Synthetic command transaction failed.");
                }
            }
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
