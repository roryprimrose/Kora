using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Controls;
using Kora.Core.Auditing;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Network;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class HostedPermissionGrantsTests
{
    [Fact]
    public Task Website_controls_follow_host_admission_without_replaying_input_or_reading_on_passive_reveal() =>
        HeadlessSession.RunAsync(async () =>
        {
            var rules = new WebsiteConfiguration();
            using var fixture = new NativeUxFixtureSession(Path.GetFullPath("."), exactGrants: true) { WebsiteRules = rules };
            await fixture.InitializeAsync();
            using var response = new ResponseWindowController(fixture.Main, NullLogger<ResponseWindowController>.Instance);
            var window = response.PrepareWorkbenchOwner();
            using var permissions = new ExactGrantsWindowController(fixture.Main, fixture.Interactions,
                fixture.ExactGrantControl!, fixture.Access, () => true, NullLogger<ExactGrantsViewModel>.Instance,
                new(fixture.Interactions, rules));
            permissions.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Permissions, view));
            permissions.Open();
            await permissions.InventoryOperation;
            window.UpdateLayout();
            var view = window.PresentedHostedView.Should().BeOfType<ExactGrantsView>().Which;
            var state = (ExactGrantsViewModel)view.DataContext!;
            var add = view.FindControl<Button>("NewWebsiteRule")!;
            var blocker = view.FindControl<TextBlock>("WebsiteRuleBlocker")!;
            fixture.Main.CanChangePreapprovedUris.Should().BeTrue();
            add.IsEffectivelyEnabled.Should().BeTrue();
            blocker.IsEffectivelyVisible.Should().BeFalse();
            state.BeginWebsiteRule();
            state.UriPatternInput = "https://not-saved.example/*";
            var checkedDuringRead = false;
            rules.OnRead = () =>
            {
                checkedDuringRead = true;
                fixture.Main.CanChangePreapprovedUris.Should().BeFalse();
                add.IsEffectivelyEnabled.Should().BeFalse();
                state.EditingWebsiteRule.Should().BeFalse();
                blocker.IsEffectivelyVisible.Should().BeFalse();
            };
            await fixture.Main.RefreshPreapprovedUrisCommand.ExecuteAsync();
            rules.OnRead = null;
            checkedDuringRead.Should().BeTrue();
            add.IsEffectivelyEnabled.Should().BeTrue();
            state.UriPatternInput.Should().BeEmpty();
            state.AddUriRuleCommand.CanExecute(null).Should().BeFalse();

            var previous = state.PermissionRows.Single(row => row.Grant is UriPermissionGrant);
            state.SelectedPermission = previous;
            await state.ReviewRowRemovalAsync(previous, fixture.Token);
            state.CanConfirmUriRemoval.Should().BeTrue();
            var reads = rules.Reads;
            view.IsVisible = false;
            view.IsVisible = true;
            window.UpdateLayout();
            view.IsNativePresented.Should().BeTrue();
            rules.Reads.Should().Be(reads, "passive visibility changes must not read the retired list");
            state.PermissionRows.Should().BeEmpty();
            state.CanConfirmUriRemoval.Should().BeFalse();
            state.HasUriRemoval.Should().BeFalse();
            state.Message.Should().Contain("Refresh");
            add.IsEffectivelyEnabled.Should().BeFalse();
            await state.RefreshCommand.ExecuteAsync();
            add.IsEffectivelyEnabled.Should().BeTrue();
            state.SelectedPermission.Should().BeNull();
            state.PermissionRows.Should().NotContain(row => ReferenceEquals(previous, row));
            window.PresentedHostedView.Should().BeSameAs(view);
            rules.Writes.Should().Be(0);
        });

    private sealed class WebsiteConfiguration : IPreapprovedUriConfiguration
    {
        public int Reads { get; private set; }
        public int Writes { get; private set; }
        public Action? OnRead { get; set; }

        public PreapprovedUriSettings GetSettings()
        {
            Reads++;
            OnRead?.Invoke();
            return PreapprovedUriSettings.Create(["https://saved.example/*"]);
        }

        public bool IsPreapproved(Uri uri) => GetSettings().IsPreapproved(uri);
        public PreapprovedUriSettings Add(string pattern, SecurityAuditInitiator initiator) => UnexpectedWrite();
        public PreapprovedUriSettings Remove(string pattern, SecurityAuditInitiator initiator) => UnexpectedWrite();
        public PreapprovedUriSettings Clear(SecurityAuditInitiator initiator) => UnexpectedWrite();

        private PreapprovedUriSettings UnexpectedWrite()
        {
            Writes++;
            throw new InvalidOperationException("A website mutation was not requested.");
        }
    }

    [Fact]
    public async Task Conversation_notification_requires_a_committed_change_in_the_right_session()
    {
        using var f = new InteractionStorageFixture();
        var checkpoint = new InteractionTransactionCheckpoint();
        f.Reopen(checkpoint);
        await f.InitializeAsync();
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(f.Token);
        var other = f.Store.WaitForPermissionChangeAsync(new(Guid.NewGuid()), cancelled.Token);
        var committed = f.Store.WaitForPermissionChangeAsync(f.Request.SessionId, f.Token);
        var question = await f.PresentAsync();
        async Task ApproveAsync() => await f.RunAsync(() => f.Authorization.ApproveAsync(question.Key,
            new(["session"]), RequestOrigin.LocalUi, f.Token));
        checkpoint.Commit = (_, _) => throw new IOException("synthetic failure before commit");
        await ((Func<Task>)ApproveAsync).Should().ThrowAsync<IOException>();
        checkpoint.Commit = null;
        await f.PublishAsync();
        committed.IsCompleted.Should().BeFalse();
        await ApproveAsync();
        await committed.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
        other.IsCompleted.Should().BeFalse();
        cancelled.Cancel();
        await ((Func<Task>)(() => other)).Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public Task Conversation_updates_retire_a_stale_review_and_stop_after_the_tab_closes() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetFullPath("."), exactGrants: true);
            await fixture.InitializeAsync();
            using var response = new ResponseWindowController(fixture.Main, NullLogger<ResponseWindowController>.Instance);
            await using var conversation = new SessionConversationService(fixture.Interactions, fixture.Interactions,
                fixture.Sessions, fixture.Access, new UnavailableModelAdmission(), TimeProvider.System,
                NullLogger<SessionConversationService>.Instance);
            await using var sessions = new SessionsWindowController(fixture.Main, fixture.Sessions, fixture.Evidence,
                fixture.Access, NullLogger<SessionsViewModel>.Instance, conversation: conversation);
            sessions.CreateInteraction = (model, owner) => response.PrepareSessions(model, owner);
            sessions.Bind();
            using var permissions = new ExactGrantsWindowController(fixture.Main, fixture.Interactions,
                fixture.ExactGrantControl!, fixture.Access, () => true, NullLogger<ExactGrantsViewModel>.Instance,
                new PermissionGrantManagementService(fixture.Interactions));
            permissions.BindWorkbench(response.PrepareWorkbenchOwner, view => response.ShowHostedView(WorkbenchActivity.Permissions, view));
            await sessions.ShowInteractionAsync(expanded: true, static () => true);
            var window = response.PrepareWorkbenchOwner();
            window.Activate();
            await window.SessionView.AutomaticSelection;
            var chat = (SessionsViewModel)window.SessionView.DataContext!;
            await chat.SelectExactAsync(fixture.ExactSession, static () => true, fixture.Token);
            chat.SelectedSessionRecord!.Authority.SessionId.Should().Be(fixture.ExactSession);
            var current = true;
            permissions.Open(fixture.ExactSession, () => current, NativeUxFixtureSession.ExactSessionName);
            await permissions.InventoryOperation;
            var content = window.SessionView.FindControl<ContentControl>("DetailsContent")!;
            var view = content.Content.Should().BeOfType<ExactGrantsView>().Which;
            window.UpdateLayout();
            view.FindControl<TextBox>("PermissionSearch")!.IsEffectivelyVisible.Should().BeFalse();
            view.FindControl<ComboBox>("PermissionTypePicker")!.IsEffectivelyVisible.Should().BeFalse();
            view.FindControl<TextBlock>("InventoryScope")!.IsEffectivelyVisible.Should().BeTrue();
            view.FindControl<TextBlock>("ConversationExpiry")!.IsEffectivelyVisible.Should().BeTrue();
            view.FindControl<Button>("ManageSavedPermissions")!.IsEffectivelyVisible.Should().BeTrue();
            view.GetVisualDescendants().OfType<ScrollableListBox>()
                .Single(list => list.IsEffectivelyVisible).SelectionMode.Should().Be(SelectionMode.Single);
            view.FindControl<Button>("NewWebsiteRule")!.IsEffectivelyVisible.Should().BeFalse();
            var state = (ExactGrantsViewModel)view.DataContext!;
            var row = state.PermissionRows[0];
            state.SelectedPermission = row;
            await state.ReviewRowRemovalAsync(row, fixture.Token);
            state.HasRemovalReview.Should().BeTrue();
            var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            state.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(ExactGrantsViewModel.Message) && state.Message.Contains("Review the permission again", StringComparison.Ordinal))
                { refreshed.TrySetResult(); }
            };
            await fixture.ConsumeExactUseTargetAsync();
            await refreshed.Task.WaitAsync(TimeSpan.FromSeconds(10), fixture.Token);
            state.HasRemovalReview.Should().BeFalse();
            state.SelectedPermission.Should().BeNull();
            state.PermissionRows.Should().NotBeEmpty();
            current = false;
            permissions.SynchronizeSessionAdmission();
            await permissions.ObservationOperation.WaitAsync(TimeSpan.FromSeconds(10), fixture.Token);
            view.DataContext.Should().BeNull();
            state.PermissionRows.Should().BeEmpty();
        });

    [Fact]
    public Task Conversation_approval_level_refreshes_only_for_its_own_committed_level_change() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetFullPath("."), exactGrants: true);
            await fixture.InitializeAsync();
            fixture.Main.BindSessionCommands(fixture.Sessions);
            using var response = new ResponseWindowController(fixture.Main, NullLogger<ResponseWindowController>.Instance);
            await using var conversation = new SessionConversationService(fixture.Interactions, fixture.Interactions,
                fixture.Sessions, fixture.Access, new UnavailableModelAdmission(), TimeProvider.System,
                NullLogger<SessionConversationService>.Instance);
            await using var sessions = new SessionsWindowController(fixture.Main, fixture.Sessions, fixture.Evidence,
                fixture.Access, NullLogger<SessionsViewModel>.Instance, conversation: conversation);
            sessions.CreateInteraction = (model, owner) => response.PrepareSessions(model, owner);
            sessions.Bind();
            using var permissions = new ExactGrantsWindowController(fixture.Main, fixture.Interactions,
                fixture.ExactGrantControl!, fixture.Access, () => true, NullLogger<ExactGrantsViewModel>.Instance,
                new PermissionGrantManagementService(fixture.Interactions));
            permissions.BindWorkbench(response.PrepareWorkbenchOwner, view => response.ShowHostedView(WorkbenchActivity.Permissions, view));
            await sessions.ShowInteractionAsync(expanded: true, static () => true);
            var window = response.PrepareWorkbenchOwner();
            window.Activate();
            await window.SessionView.AutomaticSelection;
            var chat = (SessionsViewModel)window.SessionView.DataContext!;
            await chat.SelectExactAsync(fixture.ExactSession, static () => true, fixture.Token);
            var initial = await fixture.Interactions.ReadSessionPermissionAsync(fixture.ExactSession, fixture.Token);
            var other = await fixture.Interactions.ReadSessionPermissionAsync(fixture.ExactLifecycleSession, fixture.Token);
            permissions.Open(fixture.ExactSession, static () => true, NativeUxFixtureSession.ExactSessionName);
            await permissions.InventoryOperation;
            var view = window.SessionView.FindControl<ContentControl>("DetailsContent")!.Content.Should().BeOfType<ExactGrantsView>().Which;
            var state = (ExactGrantsViewModel)view.DataContext!;
            var approval = view.FindControl<TextBlock>("ConversationApproval")!;
            window.UpdateLayout();
            static string Label(SessionPermissionLevel level) => level switch
            {
                SessionPermissionLevel.ReviewAll => "Approval level: Review all.",
                SessionPermissionLevel.ModelReview => "Approval level: Model review.",
                _ => "Approval level: Approve all.",
            };
            approval.IsEffectivelyVisible.Should().BeTrue();
            approval.Text.Should().StartWith(Label(initial.Level));
            var rows = state.PermissionRows.Select(row => row.Name).ToArray();
            rows.Should().NotBeEmpty();
            var refreshes = 0;
            state.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(ExactGrantsViewModel.Busy) && state.Busy) { refreshes++; }
            };
            var desired = initial.Level == SessionPermissionLevel.ApproveAll ? SessionPermissionLevel.ReviewAll : SessionPermissionLevel.ApproveAll;
            async Task SetAsync(SessionPermissionPolicy policy)
            {
                using var source = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                    HostActivityLayer.Application, HostOperation.Request);
                await fixture.Sessions.SetSessionPermissionAsync(policy, desired, static () => true, fixture.Token);
            }

            await SetAsync(other);
            Dispatcher.UIThread.RunJobs();
            refreshes.Should().Be(0, "another conversation's level change must not refresh this list");
            approval.Text.Should().StartWith(Label(initial.Level));

            var updated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            state.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(ExactGrantsViewModel.ApprovalSummary)
                    && state.ApprovalSummary.StartsWith(Label(desired), StringComparison.Ordinal)) { updated.TrySetResult(); }
            };
            await SetAsync(initial);
            await updated.Task.WaitAsync(TimeSpan.FromSeconds(10), fixture.Token);
            await permissions.InventoryOperation;
            window.UpdateLayout();
            refreshes.Should().Be(1);
            approval.IsEffectivelyVisible.Should().BeTrue();
            approval.Text.Should().StartWith(Label(desired));
            state.PermissionRows.Select(row => row.Name).Should().BeEquivalentTo(rows, "a level change is not a grant change");
            (await fixture.Interactions.ReadSessionPermissionAsync(fixture.ExactLifecycleSession, fixture.Token)).Level.Should().Be(desired);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Permissions_rail_opens_in_an_already_active_workbench(bool fromLogsWithoutSelection) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetFullPath("."), exactGrants: true);
            await fixture.InitializeAsync();
            using var response = new ResponseWindowController(fixture.Main, NullLogger<ResponseWindowController>.Instance);
            await using var conversation = new SessionConversationService(fixture.Interactions, fixture.Interactions,
                fixture.Sessions, fixture.Access, new UnavailableModelAdmission(), TimeProvider.System,
                NullLogger<SessionConversationService>.Instance);
            await using var sessions = new SessionsWindowController(fixture.Main, fixture.Sessions, fixture.Evidence,
                fixture.Access, NullLogger<SessionsViewModel>.Instance,
                conversation: fromLogsWithoutSelection ? null : conversation);
            sessions.CreateInteraction = (model, owner) => response.PrepareSessions(model, owner);
            sessions.Bind();
            using var settings = new SettingsWindowController(fixture.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(response.PrepareWorkbenchOwner, view => response.ShowHostedView(WorkbenchActivity.Settings, view));
            using var evidence = new EvidenceWindowController(fixture.Main, fixture.Evidence, fixture.Access,
                NullLogger<EvidenceViewModel>.Instance, fixture.Access);
            evidence.BindWorkbench(response.PrepareWorkbenchOwner, view => response.ShowHostedView(WorkbenchActivity.Logs, view));
            response.OpenLogs = evidence.OpenLogs;
            var ownsDesktop = true;
            using var permissions = new ExactGrantsWindowController(fixture.Main, fixture.Interactions,
                fixture.ExactGrantControl!, fixture.Access, () => ownsDesktop, NullLogger<ExactGrantsViewModel>.Instance,
                new PermissionGrantManagementService(fixture.Interactions));
            permissions.BindWorkbench(response.PrepareWorkbenchOwner, view => response.ShowHostedView(WorkbenchActivity.Permissions, view));
            response.OpenPermissionGrants = () => permissions.Open();

            sessions.ShowStartupWorkspace(expanded: true, static () => true);
            var window = response.PrepareWorkbenchOwner();
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            var chat = (SessionsViewModel)window.SessionView.DataContext!;
            // Exercise an already materialized content presenter. Settings has its own retained host.
            Click(window, "LogsActivity");
            await evidence.OpeningOperation;
            await window.SessionView.AutomaticSelection;
            window.ActiveActivity.Should().Be(WorkbenchActivity.Logs);
            if (fromLogsWithoutSelection)
            {
                chat.SelectedSessionRecord.Should().BeNull();
            }
            else
            {
                Click(window, "SettingsActivity");
                window.ActiveActivity.Should().Be(WorkbenchActivity.Settings);
                Click(window, "SessionsActivity");
                await sessions.InteractionOperation;
                window.ActiveActivity.Should().Be(WorkbenchActivity.Sessions);
                chat.SelectedSessionRecord.Should().NotBeNull();
                chat.ComposerBody = "Keep this unsent";
            }
            var selected = chat.SelectedSessionRecord;
            window.IsActive.Should().BeTrue();
            var header = window.FindControl<WorkbenchPaneHeader>("PaneHeader")!;
            var subtitle = header.FindControl<TextBlock>("PaneSubtitle")!;
            var regularSize = subtitle.FontSize;
            var regularBrush = subtitle.Foreground;
            var permissionsBrush = new SolidColorBrush(Colors.Gold);
            header.Resources["KoraForegroundBrush"] = permissionsBrush;
            Click(window, "PermissionsActivity");
            await permissions.InventoryOperation;
            await window.SessionView.AutomaticSelection;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            window.ActiveActivity.Should().Be(WorkbenchActivity.Permissions);
            subtitle.Foreground.Should().BeSameAs(permissionsBrush);
            subtitle.FontSize.Should().BeGreaterThan(regularSize);
            subtitle.Text.Should().Be("Saved permissions apply across conversations on this device.");
            var view = window.PresentedHostedView.Should().BeOfType<ExactGrantsView>().Which;
            view.IsNativePresented.Should().BeTrue();
            view.FindControl<TextBlock>("InventoryScope")!.IsEffectivelyVisible.Should().BeFalse();
            var search = view.FindControl<TextBox>("PermissionSearch")!;
            search.TranslatePoint(default, view.FindControl<Grid>("PermissionLayoutRoot")!)!.Value.Y.Should().BeApproximately(0, 1);
            var grants = (ExactGrantsViewModel)view.DataContext!;
            view.GetVisualDescendants().OfType<TextBlock>().Should().Contain(text => text.IsEffectivelyVisible
                && string.Equals(text.Text, "Counts on this page", StringComparison.Ordinal));
            if (grants.Records.IsEmpty) { await grants.NextAsync(fixture.Token); }
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var inventory = view.GetVisualDescendants().OfType<ScrollableListBox>()
                .Single(list => list.DataContext is PermissionTypeChoice { Label: "Other actions" });
            inventory.IsEffectivelyVisible.Should().BeTrue();
            inventory.ItemCount.Should().Be(1);
            inventory.ContainerFromIndex(0)!.IsEffectivelyVisible.Should().BeTrue();
            window.IsSessionWorkspacePresented.Should().BeFalse();
            var active = window.FindControl<Border>("WorkbenchActivities")!.GetVisualDescendants()
                .OfType<Button>().Where(button => button.Classes.Contains("active")).Should().ContainSingle().Which;
            active.Name.Should().Be("PermissionsActivity");
            active.IsEnabled.Should().BeFalse();
            chat.SelectedSessionRecord.Should().Be(selected);
            if (selected is not null) { chat.ComposerBody.Should().Be("Keep this unsent"); }

            Click(window, "SettingsActivity");
            subtitle.FontSize.Should().Be(regularSize);
            subtitle.Foreground.Should().BeSameAs(regularBrush);
            inventory.ItemCount.Should().Be(0);
            Click(window, "PermissionsActivity");
            await permissions.InventoryOperation;
            window.PresentedHostedView.Should().BeSameAs(view);
            view.IsNativePresented.Should().BeTrue();
            grants.InventoryPage.Should().Be(1, "the Permissions rail requests a fresh, admitted first page");
            grants.SelectedPermission.Should().BeNull();
            grants.HasInspection.Should().BeFalse();
            Click(window, "SettingsActivity");
            ownsDesktop = false;
            Click(window, "PermissionsActivity");
            window.ActiveActivity.Should().Be(WorkbenchActivity.Settings);
            view.IsNativePresented.Should().BeFalse();
        });

    private static void Click(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame();
        var button = window.FindControl<Button>(name)!;
        button.IsEffectivelyEnabled.Should().BeTrue(name);
        var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        var hit = window.InputHitTest(point) as Visual;
        (ReferenceEquals(hit, button) || hit?.GetVisualAncestors().Contains(button) == true).Should().BeTrue(name);
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public async Task Permissions_use_one_shell_and_retire_private_records_on_deactivation_without_revocation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetFullPath("."), exactGrants: true);
            await fixture.InitializeAsync();
            using var response = new ResponseWindowController(fixture.Main, NullLogger<ResponseWindowController>.Instance);
            var window = response.PrepareWorkbenchOwner();
            using var permissions = new ExactGrantsWindowController(fixture.Main, fixture.Interactions,
                fixture.ExactGrantControl!, fixture.Access, () => true, NullLogger<ExactGrantsViewModel>.Instance,
                new PermissionGrantManagementService(fixture.Interactions));
            permissions.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Permissions, view));
            var separateWindows = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<ExactGrantsWindow>((_, _) => separateWindows++);
            permissions.Open();
            await permissions.InventoryOperation;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            window.ActiveActivity.Should().Be(WorkbenchActivity.Permissions);
            var view = (ExactGrantsView)window.FindControl<ContentControl>("HostedViewContent")!.Content!;
            var model = (ExactGrantsViewModel)view.DataContext!;
            if (model.Records.IsEmpty)
            {
                model.NextCommand.CanExecute(null).Should().BeTrue("the fixture contains one perpetual grant in at most two bounded pages");
                await model.NextAsync(fixture.Token);
            }
            model.Records.Should().ContainSingle();
            var original = model.Records[0].Grant;
            model.Selected = model.Records[0];
            await model.InspectAsync(fixture.Token);
            model.Reviewed = true;
            model.Inspection.Should().Contain(original.Id.Value.ToString("D"));
            window.ShowSessions(false, activate: false);
            model.Records.Should().BeEmpty();
            model.Reviewed.Should().BeFalse();
            model.Inspection.Should().NotContain(original.Id.Value.ToString("D"));
            (await fixture.Interactions.InspectExactGrantAsync(original.Id, fixture.Token))!.Grant.Should().Be(original);
            separateWindows.Should().Be(0);
            permissions.Open();
            window.ActiveActivity.Should().Be(WorkbenchActivity.Permissions);
            model.Reviewed.Should().BeFalse();
        });
    }
}
