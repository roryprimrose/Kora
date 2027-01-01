using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Customizations;

namespace Kora.Windows.IntegrationTests.ArtifactDiscovery;

// The Customizations document view in the shared document panel: one header line, the "…" menu, Find and Go to
// line bars, the size line only while editing, the Details pane toggle and the narrow-window list collapse.
public sealed partial class CustomizationWindowTests
{
    private static CustomizationSource PanelSource(string name, bool readOnly = false) =>
        new(name, CustomizationKind.Instruction, CustomizationScope.Kora, name, @"C:\Definitions\" + name,
            name + ".instructions.md") { IsReadOnly = readOnly };

    private static void Relayout(Window window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    [Fact]
    public Task NarrowWindowCollapsesTheListWhileAnItemIsShownAndRestoresItWhenWidenedClosedOrAskedFor() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            var window = new CustomizationWindow(_ => { }, f.Main) { Width = 1250, Height = 800, Kind = CustomizationKind.Instruction };
            try
            {
                window.Show();
                var view = window.View;
                view.SetSource(PanelSource("notes"), false);
                window.UpdateLayout();
                view.IsListCollapsed.Should().BeFalse("a wide window keeps the list beside the document");
                view.SourceList.IsEffectivelyVisible.Should().BeTrue();
                view.BackToList.IsVisible.Should().BeFalse();

                window.Width = 900;
                Relayout(window);
                view.IsListCollapsed.Should().BeTrue("below 1000 units the document takes the whole width");
                view.SourceList.IsEffectivelyVisible.Should().BeFalse();
                view.BackToList.IsEffectivelyVisible.Should().BeTrue("there is always a visible way back to the list");
                AutomationProperties.GetName(view.BackToList).Should().Be("Back to the customization list");
                window.Editor.Bounds.Width.Should().BeGreaterThan(700);

                window.Width = 1250;
                Relayout(window);
                view.IsListCollapsed.Should().BeFalse("widening past 1000 brings the list back");
                view.SourceList.IsEffectivelyVisible.Should().BeTrue();
                view.BackToList.IsVisible.Should().BeFalse();

                window.Width = 900;
                Relayout(window);
                view.IsListCollapsed.Should().BeTrue();
                view.BackToList.Focusable.Should().BeTrue();
                view.BackToList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                view.IsListCollapsed.Should().BeFalse("the back button shows the list and types again");
                view.SourceList.IsEffectivelyVisible.Should().BeTrue();

                view.SetSource(PanelSource("other"), false);
                window.UpdateLayout();
                view.IsListCollapsed.Should().BeTrue("selecting another item while narrow shows its document");

                view.SetSource(null, false);
                window.UpdateLayout();
                view.IsListCollapsed.Should().BeFalse("closing the item brings the list back");
                view.BackToList.IsVisible.Should().BeFalse();
                view.SourceList.Bounds.Width.Should().BeGreaterThan(380, "with nothing selected the list still spans the window");
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task ReadOnlyItemShowsAPlainNoticeAndHidesAskEditingActionsAndTheSize() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            var window = new CustomizationWindow(_ => { }, f.Main) { Width = 1250, Height = 800, Kind = CustomizationKind.Instruction };
            try
            {
                window.Show();
                var view = window.View;
                view.SetSource(PanelSource("notes"), false);
                window.UpdateLayout();
                var panel = view.DocumentPanel;
                panel.Title.Should().Be("notes");
                panel.NoticeBlock.IsEffectivelyVisible.Should().BeFalse("an editable item needs no read-only notice");
                window.Request.IsEffectivelyVisible.Should().BeTrue("editable items keep Ask at the bottom");
                view.SourceSizeStatus.IsEffectivelyVisible.Should().BeTrue("the size shows while editing");
                panel.TabsVisible.Should().BeFalse("a single-file item has no file list");

                view.SetSource(PanelSource("notes", readOnly: true), false);
                window.UpdateLayout();
                panel.NoticeBlock.IsEffectivelyVisible.Should().BeTrue();
                panel.Notice.Should().StartWith("This is read-only");
                panel.StateLabels.Children.OfType<Border>().Select(label => ((TextBlock)label.Child!).Text)
                    .Should().Contain("Read-only");
                window.Request.IsEffectivelyVisible.Should().BeFalse("Ask is hidden for read-only items");
                view.SourceSizeStatus.IsEffectivelyVisible.Should().BeFalse("the size shows only while editing");
                window.GetVisualDescendants().OfType<Button>()
                    .Where(button => button.IsEffectivelyVisible && Equals(button.Content, "Save"))
                    .Should().BeEmpty("unusable actions are hidden");
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task FindAndGoToLineBarsStayHiddenUntilTheirShortcutsAndEscapeClosesThem() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            await host.Write(CustomizationKind.Instruction, "example", OwnedHost.Text(CustomizationKind.Instruction, "example", "One\nTwo"));
            await host.Run("instructions edit example");
            var window = host.Window!;
            var view = window.View;
            var panel = view.DocumentPanel;
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            panel.IsFindOpen.Should().BeFalse("Find is hidden until Ctrl+F");
            panel.IsGoToLineOpen.Should().BeFalse();

            window.Editor.Focus().Should().BeTrue();
            window.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.F, null);
            panel.IsFindOpen.Should().BeTrue();
            view.BufferFindQuery.IsFocused.Should().BeTrue();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            panel.IsFindOpen.Should().BeFalse("Esc closes Find");
            window.Editor.IsFocused.Should().BeTrue("Esc returns to the file");

            window.KeyPress(Key.G, RawInputModifiers.Control, PhysicalKey.G, null);
            panel.IsGoToLineOpen.Should().BeTrue();
            view.LineInput.IsFocused.Should().BeTrue();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            panel.IsGoToLineOpen.Should().BeFalse("Esc closes Go to line");
            view.IsGoToLineOpen.Should().BeFalse();
        });

    [Fact]
    public Task DetailsPaneToggleShowsDetailsAndMovesAskIntoIt() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            var window = new CustomizationWindow(_ => { }, f.Main) { Width = 1250, Height = 800, Kind = CustomizationKind.Instruction };
            try
            {
                window.Show();
                var view = window.View;
                IWorkbenchDetailsPane pane = view;
                pane.HasDetailsPane.Should().BeFalse("there is nothing to describe until an item is shown");
                view.SetSource(PanelSource("notes"), false);
                window.UpdateLayout();
                pane.HasDetailsPane.Should().BeTrue();
                pane.DetailsPaneVisible.Should().BeFalse();
                view.DocumentPanel.AskVisible.Should().BeTrue();

                pane.SetDetailsPaneVisible(true);
                window.UpdateLayout();
                pane.DetailsPaneVisible.Should().BeTrue();
                view.DocumentPanel.IsDetailsOpen.Should().BeTrue();
                view.DocumentPanel.AskVisible.Should().BeFalse("Ask moves into the Details pane while it is open");
                window.Request.IsEffectivelyVisible.Should().BeTrue();

                pane.SetDetailsPaneVisible(false);
                window.UpdateLayout();
                view.DocumentPanel.IsDetailsOpen.Should().BeFalse();
                view.DocumentPanel.AskVisible.Should().BeTrue();
                window.Request.IsEffectivelyVisible.Should().BeTrue();
            }
            finally { window.Close(); }
        });
}
