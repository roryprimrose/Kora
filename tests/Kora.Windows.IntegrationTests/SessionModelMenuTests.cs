using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Presentation;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionModelMenuTests
{
    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("privacy")]
    public async Task OnlineSwitchUsesInlineExactReviewAndKeepsTheSameChatAndComposer(string decision)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            await using var admission = new AudioControlAdmission(f.Store, f.Store, new(f.Tasks));
            var preferences = new LocalProviderProfilePreferences(f.Paths);
            preferences.Save(new(ProviderService.Local,
                [new(ProviderService.Local, new("account"), new(1), new("model"), new("effort"), new("window"))]));
            var appBytes = preferences.Load()!.Serialize();
            var catalogue = new SessionsProviderProfileTests.CopilotChatCatalogue(f.Time);
            var app = new ProviderProfileConfigurationService(preferences, catalogue, admission, new Audit(), f.Time);
            var profiles = new SessionProviderProfileConfigurationService(workspace, f.Store, preferences, catalogue, f.Time,
                NullLogger<SessionProviderProfileConfigurationService>.Instance, app, new SeededLocalMode());
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(workspace,
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance, providers: profiles);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "Keep this unsent message";
            var before = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1200, Height = 900 };
            SessionPermissionControlsTests.PrepareChatPopupTheme(window, true);
            window.Show();
            HeadlessSession.SetActivation(window, true);
            try
            {
                var chip = view.FindControl<ToggleButton>("ModelChip")!;
                chip.IsChecked = true;
                await view.Operation;
                await model.ApplyChatModelAsync(model.ChatModelGroups.Single(group => group.Service == ProviderService.Copilot)
                    .Rows.Single(row => row.Model is not null));
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                model.IsHostedModelReviewOpen.Should().BeTrue();
                view.FindControl<TextBlock>("HostedModelReviewDescription")!.Text.Should()
                    .Contain("This chat: GitHub Copilot").And.Contain("Synthetic Copilot model")
                    .And.Contain("Effort: Provider default").And.Contain("Context: Provider default")
                    .And.Contain("earlier messages you wrote").And.Contain("Changing the model sends nothing");
                (await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token)).Revision.Should().Be(before.Revision);
                model.ModelChipLabel.Should().StartWith("On-device");

                if (decision is "cancel")
                {
                    view.FindControl<Button>("CancelHostedModel")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                }
                else
                {
                    if (decision is "privacy") { access.ControlRevision++; }
                    view.FindControl<Button>("ConfirmHostedModel")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    await view.Operation;
                }
                var after = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
                after.Session.Should().Be(before.Session);
                after.Revision.Should().Be(before.Revision + (decision is "confirm" ? 1 : 0));
                after.HostedProcessing.Should().Be(decision is "confirm"
                    ? SessionHostedProcessingAuthorization.AllowEligibleHistory : SessionHostedProcessingAuthorization.ExistingSessionMode);
                if (decision is "privacy")
                { model.ComposerBody.Should().BeEmpty("private-source retirement keeps its existing content-clearing boundary"); }
                else { model.ComposerBody.Should().Be("Keep this unsent message"); }
                preferences.Load()!.Serialize().Should().Be(appBytes);
                f.Count("conversation_messages").Should().Be(0);
                model.ConversationMessages.Should().BeEmpty();
                if (decision is "confirm")
                { model.ModelChipLabel.Should().Contain("Synthetic Copilot model"); }
            }
            finally { window.Close(); model.Close(); }
        });
    }

    private sealed class SeededLocalMode : ISessionProviderModeSource
    {
        public Kora.Core.Dependencies.ModelProviderMode Observe(Kora.Core.Hosting.HostId<Kora.Core.Hosting.SessionIdentity> session) =>
            Kora.Core.Dependencies.ModelProviderMode.LocalOnly;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Opening_focuses_search_and_filtering_keeps_the_list_height_and_explains_no_matches(bool dark)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            await using var admission = new AudioControlAdmission(f.Store, f.Store, new(f.Tasks));
            new LocalProviderProfilePreferences(f.Paths).Save(new(ProviderService.Local,
                [new(ProviderService.Local, new("account"), new(1), new("model"), new("effort"), new("window"))]));
            var services = new ServiceCollection();
            services.AddSingleton<IPreferenceStore>(new LocalPreferenceStore(f.Paths));
            services.AddSingleton(f.Store);
            services.AddSingleton(workspace);
            services.AddSingleton(admission);
            services.AddSingleton<ISecurityAuditLog>(new Audit());
            services.AddSingleton<TimeProvider>(f.Time);
            services.AddSingleton<Microsoft.Extensions.Logging.ILogger<SessionProviderProfileConfigurationService>>(
                NullLogger<SessionProviderProfileConfigurationService>.Instance);
            ProviderProfileComposition.Configure(services);
            services.AddSingleton<IProviderCapabilityCatalogue>(new SessionsProviderProfileTests.Catalogue(f.Time));
            await using var provider = services.BuildServiceProvider();
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(workspace,
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance, providers: provider.GetRequiredService<SessionProviderProfileConfigurationService>());
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1200, Height = 900 };
            SessionPermissionControlsTests.PrepareChatPopupTheme(window, dark);
            window.Show();
            HeadlessSession.SetActivation(window, true);
            try
            {
                window.UpdateLayout();
                var chip = view.FindControl<ToggleButton>("ModelChip")!;
                var search = view.FindControl<TextBox>("ChatModelSearchBox")!;
                var scroll = view.FindControl<ScrollViewer>("ChatModelScroll")!;
                var noMatches = view.FindControl<Kora.Controls.ModelPickerList>("ChatModelGroupList")!.FindControl<TextBlock>("NoSearchMatches")!;
                void Layout()
                {
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }

                // Settle activation first: its focus-scope restore would otherwise clear focus set after opening.
                Layout();
                chip.IsChecked = true;
                Layout();
                await view.Operation;
                Layout();
                search.IsFocused.Should().BeTrue("keyboard users land in the popup's search box");
                model.ChatModelGroups.Should().NotBeEmpty();
                var opened = scroll.Bounds.Height;
                model.IsChatModelListOpen.Should().BeTrue();
                scroll.IsEffectivelyVisible.Should().BeTrue();
                opened.Should().BeGreaterThan(0);
                noMatches.IsVisible.Should().BeFalse();
                var backing = (Border)view.FindControl<Popup>("ModelMenu")!.Child!;
                SessionPermissionControlsTests.ChatBrushColor(backing.Background).Should()
                    .Be(SessionPermissionControlsTests.ChatResourceColor(window, "KoraSurfaceBrush"));
                SessionPermissionControlsTests.ChatBrushColor(backing.Background).A.Should().Be(255);
                var picker = view.FindControl<Kora.Controls.ModelPickerList>("ChatModelGroupList")!;
                var rows = picker.GetVisualDescendants().OfType<Button>()
                    .Where(button => !button.Classes.Contains("icon") && button.DataContext is ChatModelRow).ToArray();
                var current = rows.First(button => button.DataContext is ChatModelRow { IsCurrent: true, Enabled: true, Model: not null });
                var unavailable = rows.First(button => button.DataContext is ChatModelRow { Enabled: false });
                var currentRow = (ChatModelRow)current.DataContext!;
                var badges = current.GetVisualDescendants().OfType<TextBlock>()
                    .Single(text => string.Equals(text.Text, currentRow.Badges, StringComparison.Ordinal));
                var choice = model.ModelChipDescription;
                var invoked = 0;
                picker.RowInvoked += (_, _) => invoked++;
                picker.PinToggled += (_, _) => invoked++;
                picker.DetailsRequested += (_, _) => invoked++;
                var root = TopLevel.GetTopLevel(current)!;
                foreach (var row in new[] { current, unavailable })
                {
                    row.BringIntoView();
                    Layout();
                    var bounds = row.Bounds;
                    var presenter = SessionPermissionControlsTests.ChatRowPresenter(row);
                    var point = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), root)!.Value;
                    root.MouseMove(point);
                    SessionPermissionControlsTests.RenderChatPopup(root);
                    SessionPermissionControlsTests.ChatBrushColor(presenter.Background).Should().Be(row.IsEnabled
                        ? SessionPermissionControlsTests.ChatResourceColor(window, "KoraAccentBrush") : Colors.Transparent,
                        "row {0} pointer state {1} at {2} in {3}, bounds {4}, padding {5}",
                        ((ChatModelRow)row.DataContext!).Label, row.IsPointerOver, point, root.GetType().Name, row.Bounds, row.Padding);
                    if (row.IsEnabled)
                    {
                        SessionPermissionControlsTests.ChatBrushColor(badges.Foreground).Should()
                            .Be(SessionPermissionControlsTests.ChatResourceColor(window, "KoraAccentForegroundBrush"));
                    }
                    root.MouseMove(new Point(1, 1));
                    root.FocusManager!.Focus(null);
                    SessionPermissionControlsTests.RenderChatPopup(root);
                    SessionPermissionControlsTests.ChatBrushColor(presenter.Background).Should().Be(Colors.Transparent);
                    if (row.IsEnabled)
                    {
                        row.Focus(NavigationMethod.Tab).Should().BeTrue();
                        SessionPermissionControlsTests.RenderChatPopup(root);
                        SessionPermissionControlsTests.ChatBrushColor(presenter.Background).Should()
                            .Be(SessionPermissionControlsTests.ChatResourceColor(window, "KoraAccentBrush"));
                        SessionPermissionControlsTests.ChatBrushColor(presenter.BorderBrush).Should()
                            .Be(SessionPermissionControlsTests.ChatResourceColor(window, "KoraAccentForegroundBrush"));
                        root.FocusManager.Focus(null);
                    }
                    row.Bounds.Should().Be(bounds);
                }
                badges.Text.Should().Contain("Current");
                badges.IsEffectivelyVisible.Should().BeTrue();
                current.DataContext.Should().BeSameAs(currentRow);
                model.ModelChipDescription.Should().Be(choice, "hover and focus never commit a different model");
                invoked.Should().Be(0);

                search.Text = "no such model";
                Layout();
                model.ChatModelGroups.Should().BeEmpty();
                scroll.Bounds.Height.Should().BeGreaterThanOrEqualTo(opened, "filtering must not move the search box");
                (noMatches.IsVisible, noMatches.Text).Should().Be((true, "No models match \"no such model\". Clear the search to see every model."));

                search.Text = "next";
                Layout();
                model.ChatModelGroups.Should().ContainSingle();
                noMatches.IsVisible.Should().BeFalse();
                scroll.Bounds.Height.Should().BeGreaterThanOrEqualTo(opened);

                chip.IsChecked = false;
                Layout();
                model.ChatModelSearch.Should().BeEmpty();
                scroll.IsSet(Avalonia.Layout.Layoutable.MinHeightProperty).Should().BeFalse("the next opening measures a fresh list");
            }
            finally { window.Close(); model.Close(); }
        });
    }

    [Fact]
    public async Task Chip_menus_close_from_their_chip_and_with_Escape()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            await using var admission = new AudioControlAdmission(f.Store, f.Store, new(f.Tasks));
            var services = new ServiceCollection();
            services.AddSingleton<IPreferenceStore>(new LocalPreferenceStore(f.Paths));
            services.AddSingleton(f.Store);
            services.AddSingleton(workspace);
            services.AddSingleton(admission);
            services.AddSingleton<ISecurityAuditLog>(new Audit());
            services.AddSingleton<TimeProvider>(f.Time);
            services.AddSingleton<Microsoft.Extensions.Logging.ILogger<SessionProviderProfileConfigurationService>>(
                NullLogger<SessionProviderProfileConfigurationService>.Instance);
            ProviderProfileComposition.Configure(services);
            services.AddSingleton<IProviderCapabilityCatalogue>(new SessionsProviderProfileTests.Catalogue(f.Time));
            await using var provider = services.BuildServiceProvider();
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(workspace,
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance, providers: provider.GetRequiredService<SessionProviderProfileConfigurationService>());
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1200, Height = 900 };
            window.Show();
            HeadlessSession.SetActivation(window, true);
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var chip = view.FindControl<ToggleButton>("ModelChip")!;
                var menu = view.FindControl<Popup>("ModelMenu")!;
                var centre = chip.TranslatePoint(new Avalonia.Point(chip.Bounds.Width / 2, chip.Bounds.Height / 2), window)!.Value;
                async Task Click()
                {
                    window.MouseDown(centre, Avalonia.Input.MouseButton.Left);
                    window.MouseUp(centre, Avalonia.Input.MouseButton.Left);
                    Dispatcher.UIThread.RunJobs();
                    await view.Operation;
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }

                await Click();
                (chip.IsChecked, menu.IsOpen).Should().Be((true, true), "the first click opens the model menu");
                await Click();
                (chip.IsChecked, menu.IsOpen).Should().Be((false, false), "clicking the chip again closes the menu instead of reopening it");

                await Click();
                menu.IsOpen.Should().BeTrue();
                view.FindControl<TextBox>("ChatModelSearchBox")!.IsFocused.Should().BeTrue();
                window.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, Avalonia.Input.RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                (chip.IsChecked, menu.IsOpen).Should().Be((false, false), "Escape closes the model menu for keyboard users");
                chip.IsFocused.Should().BeTrue("focus returns to the chip that opened the menu");

                var permissionChip = view.FindControl<ToggleButton>("PermissionChip")!;
                var permissionMenu = view.FindControl<Popup>("PermissionMenu")!;
                permissionChip.IsChecked = true;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                view.FindControl<Button>("PermissionApproveAll")!.Focus().Should().BeTrue();
                window.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, Avalonia.Input.RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                (permissionChip.IsChecked, permissionMenu.IsOpen).Should().Be((false, false), "Escape closes the permission menu too");
                permissionChip.IsFocused.Should().BeTrue();
            }
            finally { window.Close(); model.Close(); }
        });
    }

    private sealed class Audit : ISecurityAuditLog
    {
        public void Write(SecurityAuditEvent auditEvent) { }
    }
}
