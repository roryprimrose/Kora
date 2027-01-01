using System.Security.Principal;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Core.Configuration;
using Kora.Core.Customizations;
using Kora.NativeUxFixture;
using Kora.Windows.Artifacts;
using Kora.Windows.IntegrationTests.ArtifactDiscovery;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class ArtifactDirectoryConfigurationUiContractTests
{
    private static readonly int[] WorkbenchWidths = [1200, 480];

    [Fact]
    public Task EmptyUserGroupOpensOneModalAcrossTheWorkbenchAndRestoresFocusAndFilter() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = CustomizationWindowTests.OwnedSession();
            using var user = CustomizationWindowTests.OwnedSession();
            var prefs = new LocalArtifactDirectoryPreferences(f);
            const string normalPath = @"C:\Workspaces\Team configuration\Shared project settings\Default instruction folder\General";
            var paths = new[] { normalPath }.Concat(Enumerable.Range(1, 13).Select(index =>
                Path.Combine(@"C:\Workspaces", new string('a', 160), index.ToString(System.Globalization.CultureInfo.InvariantCulture)))).ToArray();
            await Initialize(f, prefs, user.LocalRoot);
            await using var host = CustomizationWindowTests.OwnedHost.Create(f, locations: prefs);
            using var responses = new ResponseWindowController(f.Main, NullLogger<ResponseWindowController>.Instance);
            host.Controller.BindWorkbench(responses.PrepareWorkbenchOwner,
                view => responses.ShowHostedView(WorkbenchActivity.Customizations, view));
            host.Controller.Open();
            await host.Controller.WaitForOperation();
            var window = responses.PrepareWorkbenchOwner();
            var view = window.GetVisualDescendants().OfType<CustomizationView>().Single();
            view.Search.Text = "does-not-match";
            Layout(window);
            var opened = 0;
            using var watch = Window.WindowOpenedEvent.AddClassHandler<Window>((_, _) => opened++);
            var manage = ById(view, "UserManageLocations");
            manage.Focus().Should().BeTrue();
            Click(manage);
            await host.Controller.WaitForOperation();
            var overlay = view.LocationEditor!;
            overlay.Present(paths.Select(path => new ArtifactLocation(path, false, false, null)).ToArray());
            var rail = window.FindControl<Control>("WorkbenchActivities")!;
            rail.IsEffectivelyEnabled.Should().BeFalse();
            view.Search.Focus().Should().BeFalse();
            overlay.IsKeyboardFocusWithin.Should().BeTrue();
            var card = overlay.FindControl<Border>("Card")!;
            var scroll = overlay.FindControl<ScrollViewer>("Viewport")!;
            foreach (var width in WorkbenchWidths)
            {
                window.Width = width;
                window.Height = 620;
                Layout(window);
                overlay.Bounds.Width.Should().BeApproximately(width, 1);
                card.Bounds.Width.Should().BeApproximately(width == 1200 ? 960 : width - 32, 1);
                card.TranslatePoint(default, overlay)!.Value.X.Should().BeApproximately((overlay.Bounds.Width - card.Bounds.Width) / 2, 1);
                scroll.Extent.Height.Should().BeGreaterThan(scroll.Viewport.Height);
                var labels = scroll.GetVisualDescendants().OfType<TextBlock>().ToArray();
                var normal = labels.Single(text => string.Equals(text.Text, normalPath, StringComparison.Ordinal));
                if (width == 1200) { normal.TextLayout.TextLines.Should().ContainSingle(); }
                else { normal.TextLayout.TextLines.Count.Should().BeGreaterThan(1); }
                var longPath = labels.Single(text => string.Equals(text.Text, paths[1], StringComparison.Ordinal));
                longPath.TextLayout.TextLines.Count.Should().BeGreaterThan(1);
                longPath.TextLayout.TextLines.Should().OnlyContain(line => !line.HasCollapsed);
                foreach (var button in new[] { ByName(overlay, "Change " + normalPath), ByName(overlay, "Remove " + normalPath) })
                {
                    button.IsEffectivelyEnabled.Should().BeTrue();
                    var right = button.TranslatePoint(default, scroll)!.Value.X + button.Bounds.Width;
                    right.Should().BeLessThanOrEqualTo(scroll.Viewport.Width);
                }
                var add = overlay.FindControl<Button>("AddLocation")!;
                var recheck = overlay.FindControl<Button>("RefreshLocations")!;
                if (width == 1200) { recheck.Bounds.Y.Should().Be(add.Bounds.Y); }
                var done = overlay.FindControl<Button>("CloseLocations")!;
                var cardOrigin = card.TranslatePoint(default, overlay)!.Value;
                (done.TranslatePoint(default, overlay)!.Value.X + done.Bounds.Width).Should().BeLessThan(cardOrigin.X + card.Bounds.Width);
                var top = done.TranslatePoint(default, overlay)!.Value.Y;
                scroll.ScrollToEnd();
                Layout(window);
                done.TranslatePoint(default, overlay)!.Value.Y.Should().Be(top);
                (top + done.Bounds.Height).Should().BeLessThanOrEqualTo(overlay.Bounds.Height);
                done.Focus();
                window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                overlay.IsKeyboardFocusWithin.Should().BeTrue();
            }
            window.Width = 1200;
            Layout(window);
            var closeIcon = overlay.FindControl<Button>("CloseEditor")!;
            var closePoint = closeIcon.TranslatePoint(new Point(closeIcon.Bounds.Width / 2, closeIcon.Bounds.Height / 2), window)!.Value;
            window.MouseMove(closePoint);
            Layout(window);
            var presenter = closeIcon.GetVisualDescendants().OfType<ContentPresenter>()
                .Single(control => string.Equals(control.Name, "PART_ContentPresenter", StringComparison.Ordinal));
            presenter.Background.Should().BeAssignableTo<ISolidColorBrush>().Subject.Color.Should().Be(Color.Parse("#C42B1C"));
            presenter.Foreground.Should().BeAssignableTo<ISolidColorBrush>().Subject.Color.Should().Be(Colors.White);
            var sessions = window.FindControl<Button>("SessionsActivity")!;
            var outside = sessions.TranslatePoint(new Point(sessions.Bounds.Width / 2, sessions.Bounds.Height / 2), window)!.Value;
            var inside = card.TranslatePoint(new Point(card.Bounds.Width / 2, 12), window)!.Value;
            var backgroundActions = 0;
            var backgroundReleases = 0;
            sessions.Click += (_, _) => backgroundActions++;
            sessions.AddHandler(InputElement.PointerReleasedEvent, (_, _) => backgroundReleases++, handledEventsToo: true);
            window.MouseMove(inside);
            window.MouseDown(inside, MouseButton.Left);
            window.MouseMove(outside, RawInputModifiers.LeftMouseButton);
            window.MouseUp(outside, MouseButton.Left);
            ReferenceEquals(view.LocationEditor, overlay).Should().BeTrue("a drag that starts inside the card cannot dismiss it");
            Click(overlay.FindControl<Button>("AddLocation")!);
            var input = overlay.GetVisualDescendants().OfType<TextBox>().Single();
            input.Text = @"C:\Pending";
            window.MouseDown(outside, MouseButton.Left);
            window.MouseUp(outside, MouseButton.Left);
            view.LocationEditor.Should().BeSameAs(overlay);
            input.Text.Should().Be(@"C:\Pending");
            input.IsFocused.Should().BeTrue();
            Click(overlay.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Cancel")));
            window.MouseDown(outside, MouseButton.Left);
            view.LocationEditor.Should().BeSameAs(overlay);
            window.MouseUp(outside, MouseButton.Left);
            Layout(window);
            backgroundActions.Should().Be(0);
            backgroundReleases.Should().Be(0);
            opened.Should().Be(0);
            view.LocationEditor.Should().BeNull();
            view.Search.Text.Should().Be("does-not-match");
            rail.IsEffectivelyEnabled.Should().BeTrue();
            ById(view, "UserManageLocations").IsFocused.Should().BeTrue();
        });

    [Fact]
    public Task InlineChangesValidateAndPersistAndNeverRedirectAnOpenUserInstruction() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = CustomizationWindowTests.OwnedSession();
            var prefs = new LocalArtifactDirectoryPreferences(f);
            using var user = CustomizationWindowTests.OwnedSession();
            var first = Path.Combine(user.LocalRoot, "first");
            var second = Path.Combine(user.LocalRoot, "second");
            using var identity = WindowsIdentity.GetCurrent();
            RestrictedStorageDirectory.CreateRestrictedDirectory(first, identity.User!);
            RestrictedStorageDirectory.CreateRestrictedDirectory(second, identity.User!);
            prefs.Save(new([], [first], [], [], [], [], false));
            await Initialize(f, prefs, user.LocalRoot);
            var picker = new FolderPicker(canOpen: true);
            await using var host = CustomizationWindowTests.OwnedHost.Create(f, locations: prefs,
                locationFolderPicker: picker.Pick);
            host.Controller.Open();
            await host.Controller.WaitForOperation();
            var window = host.Window!;
            Layout(window);
            Click(ByName(window, "Add to User"));
            await host.Controller.WaitForOperation();
            window.View.InstructionFolder!.Path.Should().Be(first);
            window.NewName.Text = "retain-me";
            Click(ById(window, "UserManageLocations"));
            await host.Controller.WaitForOperation();
            var overlay = window.View.LocationEditor!;
            Layout(window);
            var change = ByName(overlay, "Change " + first);
            Click(change);
            await host.Controller.WaitForOperation();
            picker.RequestedStarts.Should().Equal(first);
            picker.Owner.Should().BeSameAs(window);
            change.IsFocused.Should().BeTrue();
            overlay.GetVisualDescendants().OfType<TextBox>().Should().BeEmpty();
            prefs.Load().InstructionDirectories.Should().Equal(first);
            picker.Selected = second;
            Click(change);
            await host.Controller.WaitForOperation();
            picker.RequestedStarts.Should().Equal(first, first);
            overlay.GetVisualDescendants().OfType<TextBox>().Single().Text.Should().Be(second);
            prefs.Load().InstructionDirectories.Should().Equal(first);
            // The native selection is staged; the existing review still allows manual correction and browsing.
            await Perform("Browse");
            overlay.GetVisualDescendants().OfType<TextBlock>().Should().Contain(text => string.Equals(text.Text, second, StringComparison.Ordinal));
            await Perform("Use folder");
            var input = overlay.GetVisualDescendants().OfType<TextBox>().Single();
            input.Text = "relative";
            await Perform("Apply");
            prefs.Load().InstructionDirectories.Should().Equal(first);
            input.Classes.Should().Contain("invalid");
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            window.View.LocationEditor.Should().BeSameAs(overlay);
            input.Text.Should().Be("relative");
            input.Text = second;
            await Perform("Apply");
            prefs.Load().InstructionDirectories.Should().Equal(second);
            window.NewName.Text.Should().Be("retain-me");
            window.View.InstructionFolder.Should().BeNull();
            window.View.InstructionFolders.IsVisible.Should().BeTrue();
            await Perform("Add folder");
            overlay.GetVisualDescendants().OfType<TextBox>().Single().Text = first;
            await Perform("Apply");
            prefs.Load().InstructionDirectories.Should().Equal(second, first);
            Click(ByName(overlay, "Remove " + first));
            prefs.Load().InstructionDirectories.Should().Contain(first);
            await Perform("Confirm removal");
            prefs.Load().InstructionDirectories.Should().Equal(second);
            Directory.Exists(first).Should().BeTrue();
            await Perform("Restore default folders");
            prefs.Load().InstructionDirectories.Should().Contain(second).And.Contain(Path.Combine(user.LocalRoot, "owned-profile", "Code", "User", "prompts"));
            overlay.GetVisualDescendants().OfType<TextBlock>().Should().Contain(text => string.Equals(text.Text, "Default", StringComparison.Ordinal));
            overlay.GetVisualDescendants().OfType<Button>().Should().NotContain(button =>
                string.Equals(AutomationProperties.GetName(button), "Remove " + Path.Combine(f.RoamingRoot, "Instructions"), StringComparison.Ordinal));
            await Perform("Close");
            window.View.LocationEditor.Should().BeNull();
            window.NewName.Text.Should().Be("retain-me");

            async Task Perform(string caption)
            {
                Click(overlay.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, caption)));
                await host.Controller.WaitForOperation();
                Layout(window);
            }
        });

    [Fact]
    public Task WarningOpensTheAffectedRowAndRecheckClearsItWithoutChangingTheList() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = CustomizationWindowTests.OwnedSession();
            var prefs = new LocalArtifactDirectoryPreferences(f);
            using var user = CustomizationWindowTests.OwnedSession();
            var missing = Path.Combine(user.LocalRoot, "missing");
            var other = Path.Combine(user.LocalRoot, "additional.json");
            prefs.Save(new([], [missing], [], [], [other], [], false));
            await Initialize(f, prefs, user.LocalRoot);
            var fixedPath = Path.Combine(f.RoamingRoot, "Instructions");
            Directory.CreateDirectory(fixedPath);
            var picker = new FolderPicker(canOpen: false);
            await using var host = CustomizationWindowTests.OwnedHost.Create(f, locations: prefs,
                locationFolderPicker: picker.Pick);
            host.Controller.Open();
            await host.Controller.WaitForOperation();
            var window = host.Window!;
            Layout(window);
            Click(ById(window, "UserLocationIssues"));
            await host.Controller.WaitForOperation();
            Layout(window);
            var overlay = window.View.LocationEditor!;
            overlay.GetVisualDescendants().OfType<Border>().Single(row => row.Classes.Contains("location")).IsFocused.Should().BeTrue();
            overlay.GetVisualDescendants().OfType<TextBlock>().Should().ContainSingle(text => string.Equals(text.Text,
                "Kora can’t load items from this folder because it’s missing. Choose Change to select another folder, or restore this folder and choose Refresh.",
                StringComparison.Ordinal));
            Click(ByName(overlay, "Change " + missing));
            await host.Controller.WaitForOperation();
            picker.RequestedStarts.Should().Equal(missing);
            overlay.GetVisualDescendants().OfType<TextBox>().Single().Text.Should().Be(missing);
            prefs.Load().InstructionDirectories.Should().Equal(missing);
            Click(overlay.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Cancel")));
            using var identity = WindowsIdentity.GetCurrent();
            RestrictedStorageDirectory.CreateRestrictedDirectory(missing, identity.User!);
            var moved = Path.Combine(f.RoamingRoot, "temporarily-moved");
            Directory.Move(fixedPath, moved);
            Click(overlay.FindControl<Button>("RefreshLocations")!);
            await host.Controller.WaitForOperation();
            Click(overlay.FindControl<Button>("CloseLocations")!);
            Layout(window);
            prefs.Load().InstructionDirectories.Should().Equal(missing);
            window.GetVisualDescendants().OfType<Button>().Should().NotContain(button =>
                string.Equals(AutomationProperties.GetAutomationId(button), "UserLocationIssues", StringComparison.Ordinal));
            Click(ById(window, "KoraLocationIssues"));
            await host.Controller.WaitForOperation();
            Layout(window);
            var recovery = window.View.LocationEditor!;
            recovery.GetVisualDescendants().OfType<TextBlock>().Should().Contain(text => string.Equals(text.Text, fixedPath, StringComparison.Ordinal));
            recovery.GetVisualDescendants().OfType<TextBlock>().Should().ContainSingle(text => string.Equals(text.Text,
                "Kora can’t load items from this folder because it’s missing. Restore this folder and choose Refresh.", StringComparison.Ordinal));
            recovery.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible)
                .Should().NotContain(button => Equals(button.Content, "Add folder") || Equals(button.Content, "Change")
                    || Equals(button.Content, "Remove") || Equals(button.Content, "Restore default folders"));
            Directory.Move(moved, fixedPath);
            Click(recovery.FindControl<Button>("RefreshLocations")!);
            await host.Controller.WaitForOperation();
            Click(recovery.FindControl<Button>("CloseLocations")!);
            Layout(window);
            await host.Controller.WaitForOperation();
            Layout(window);
            ById(window, "UserManageLocations").IsFocused.Should().BeTrue();
            window.Kind = CustomizationKind.McpServer;
            Layout(window);
            Click(ByName(window, "Manage configuration files"));
            await host.Controller.WaitForOperation();
            Layout(window);
            var files = window.View.LocationEditor!;
            files.FindControl<Button>("RestoreDefaults")!.IsVisible.Should().BeFalse();
            files.GetVisualDescendants().OfType<TextBlock>().Should().Contain(text => string.Equals(text.Text, other, StringComparison.Ordinal))
                .And.NotContain(text => string.Equals(text.Text, missing, StringComparison.Ordinal));
            Click(ByName(files, "Change " + other));
            picker.RequestedStarts.Should().Equal(missing);
            files.GetVisualDescendants().OfType<TextBox>().Single().Text.Should().Be(other);
            Click(files.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Cancel")));
            Click(files.FindControl<Button>("CloseEditor")!);
            window.View.LocationEditor.Should().BeNull();
        });

    private sealed class FolderPicker(bool canOpen)
    {
        internal List<string> RequestedStarts { get; } = [];
        internal TopLevel? Owner { get; private set; }
        internal string? Selected { get; set; }
        internal Task<(bool Opened, string? Selected)> Pick(TopLevel owner, string start, Func<bool> current, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            current().Should().BeTrue();
            Owner = owner;
            RequestedStarts.Add(start);
            return Task.FromResult((canOpen, Selected));
        }
    }

    private static Task Initialize(NativeUxFixtureSession f, LocalArtifactDirectoryPreferences prefs, string profile)
    {
        var store = new WindowsCustomizationStore(f, Path.Combine(profile, "owned-profile"), Path.Combine(profile, "owned-user"), prefs);
        return f.InitializeAsync(null, artifactDirectoryConfiguration: new(prefs, f.Audit, store));
    }

    private static void Layout(Window window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static Button ById(Control root, string id) => root.GetVisualDescendants().OfType<Button>()
        .Single(button => string.Equals(AutomationProperties.GetAutomationId(button), id, StringComparison.Ordinal));

    private static Button ByName(Control root, string name) => root.GetVisualDescendants().OfType<Button>()
        .Single(button => string.Equals(AutomationProperties.GetName(button), name, StringComparison.Ordinal));

    private static void Click(Button button)
    {
        button.IsEffectivelyEnabled.Should().BeTrue();
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
}
