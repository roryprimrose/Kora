using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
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
    [Fact]
    public async Task Opening_focuses_search_and_filtering_keeps_the_list_height_and_explains_no_matches()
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
                opened.Should().BeGreaterThan(0);
                noMatches.IsVisible.Should().BeFalse();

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
