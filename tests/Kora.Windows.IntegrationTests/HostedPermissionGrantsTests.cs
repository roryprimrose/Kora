using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.NativeUxFixture;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class HostedPermissionGrantsTests
{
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
                fixture.Sessions, fixture.Access, new NewRequestFindNoAdmission(), TimeProvider.System,
                NullLogger<SessionConversationService>.Instance);
            await using var sessions = new SessionsWindowController(fixture.Main, fixture.Sessions, fixture.Evidence,
                fixture.Access, NullLogger<SessionsViewModel>.Instance,
                conversation: fromLogsWithoutSelection ? null : conversation);
            sessions.CreateInteraction = (model, owner) => response.PrepareSessions(model, owner, sessions.Open);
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
            Click(window, "PermissionsActivity");
            await permissions.InventoryOperation;
            await window.SessionView.AutomaticSelection;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            window.ActiveActivity.Should().Be(WorkbenchActivity.Permissions);
            var view = window.PresentedHostedView.Should().BeOfType<ExactGrantsView>().Which;
            view.IsNativePresented.Should().BeTrue();
            var inventory = view.FindControl<ListBox>("PermissionInventory")!;
            inventory.IsEffectivelyVisible.Should().BeTrue();
            var grants = (ExactGrantsViewModel)view.DataContext!;
            if (grants.Records.IsEmpty) { await grants.NextAsync(fixture.Token); }
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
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
            inventory.ItemCount.Should().Be(0);
            Click(window, "PermissionsActivity");
            window.PresentedHostedView.Should().BeSameAs(view);
            view.IsNativePresented.Should().BeTrue();
            inventory.ItemCount.Should().Be(0, "returning requires an explicit refresh");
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
