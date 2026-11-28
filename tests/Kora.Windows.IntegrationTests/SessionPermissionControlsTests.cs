using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionPermissionControlsTests
{
    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task AppliedChatLevelFollowsExactOriginalChannelCommitWithoutManualPolicyReload(RequestOrigin origin)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(workspace,
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time,
                    NullLogger<DurableEvidenceQuery>.Instance), access, NullLogger<SessionsViewModel>.Instance);
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.CurrentSessionPermission.Should().Be("Permission level: Review all");
                var commands = new SessionPermissionCommandService(workspace, access, f.Time);
                var id = f.Request.SessionId.Value;
                await commands.ExecuteAsync(new(SessionCommandOperation.PermissionReview, id)
                    { PermissionLevel = SessionPermissionLevel.ApproveAll }, origin, static () => true, f.Token);
                model.CurrentSessionPermission.Should().Be("Permission level: Review all");
                await commands.ExecuteAsync(new(SessionCommandOperation.PermissionConfirm, id),
                    origin, static () => true, f.Token);
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(static () => { });
                model.CurrentSessionPermission.Should().Be("Permission level: Approve all");
                model.PermissionChoice.Should().Be((int)SessionPermissionLevel.ApproveAll);
                model.CanConfirmPermission.Should().BeFalse();
                (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEmpty();
            }
            finally { model.Close(); }
        });
    }

    [Fact]
    public async Task Native_controls_review_cancel_and_confirm_the_exact_session_without_selection_authority()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(f, access),
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            var control = new SessionPermissionControls { DataContext = model };
            var window = new Window { Content = control };
            window.Show();
            try
            {
                ((Expander)control.Content!).IsExpanded = true;
                control.FindControl<Button>("ReadPolicy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await control.Operation;
                control.GetVisualDescendants().OfType<ComboBox>().Single().SelectedIndex = 2;
                (await f.Store.ReadSessionPermissionAsync(f.Request.SessionId, f.Token)).Level.Should().Be(SessionPermissionLevel.ReviewAll);
                control.FindControl<Button>("ReviewPolicy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                model.CanConfirmPermission.Should().BeTrue();
                control.FindControl<Button>("CancelPolicy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                model.CanConfirmPermission.Should().BeFalse();
                control.FindControl<Button>("ReviewPolicy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                control.FindControl<Button>("ConfirmPolicy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await control.Operation;
                (await f.Store.ReadSessionPermissionAsync(f.Request.SessionId, f.Token)).Level.Should().Be(SessionPermissionLevel.ApproveAll);
                (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEmpty();
            }
            finally { window.Close(); model.Close(); }
        });
    }

    [Fact]
    public async Task Chat_permission_menu_applies_the_picked_level_to_the_exact_session_in_one_step()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(f, access),
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1200, Height = 900 };
            window.Show();
            try
            {
                window.UpdateLayout();
                model.PermissionChipLabel.Should().Be("Review all");
                view.FindControl<Button>("PermissionApproveAll")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await view.Operation;
                (await f.Store.ReadSessionPermissionAsync(f.Request.SessionId, f.Token)).Level.Should().Be(SessionPermissionLevel.ApproveAll);
                model.PermissionChipLabel.Should().Be("Approve all");
                model.CanConfirmPermission.Should().BeFalse("nothing is left awaiting a separate confirmation");
                (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEmpty("a permission level is session policy, not a grant");
                view.FindControl<Button>("PermissionReviewAll")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await view.Operation;
                (await f.Store.ReadSessionPermissionAsync(f.Request.SessionId, f.Token)).Level.Should().Be(SessionPermissionLevel.ReviewAll);
            }
            finally { window.Close(); model.Close(); }
        });
    }
}
