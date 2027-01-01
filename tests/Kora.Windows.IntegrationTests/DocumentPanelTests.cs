using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Controls;
using Kora.Core.Presentation;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class DocumentPanelTests
{
    private sealed class Parts
    {
        internal TextBox Find { get; } = new() { Name = "PanelFindInput" };
        internal TextBox Line { get; } = new() { Name = "PanelLineInput" };
        internal TextBox Text { get; } = new() { Classes = { DocumentPanel.DocumentTextClass }, Text = "one\ntwo" };
        internal ListBox Files { get; } = new() { ItemsSource = new[] { "a.md", "b.md" } };
        internal TextBox AskBox { get; } = new() { Name = "PanelAsk" };
        internal TextBlock DetailsText { get; } = new() { Text = "Source", Focusable = true };
    }

    private static (Window Window, DocumentPanel Panel, Parts Parts) Show(double width, bool withGoToLine = true)
    {
        var parts = new Parts();
        var panel = new DocumentPanel
        {
            Title = "Example",
            FileBrowser = parts.Files,
            Document = parts.Text,
            FindContent = parts.Find,
            GoToLineContent = withGoToLine ? parts.Line : null,
            Ask = parts.AskBox,
            Details = parts.DetailsText,
        };
        var window = new Window { Width = width, Height = 600, Content = panel };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, panel, parts);
    }

    [Fact]
    public Task FindAndGoToLineStayHiddenUntilTheirShortcutsAndEscapeClosesThemBeforeAnythingElse() => HeadlessSession.RunAsync(() =>
    {
        var (window, panel, parts) = Show(1200);
        try
        {
            panel.FindBar.IsVisible.Should().BeFalse("Find is hidden until Ctrl+F");
            panel.GoToLineBar.IsVisible.Should().BeFalse();
            parts.Text.Focus();

            window.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.F, null);
            panel.IsFindOpen.Should().BeTrue();
            parts.Find.IsFocused.Should().BeTrue();
            panel.FindBar.GetVisualParent<StackPanel>()!.HorizontalAlignment.Should().Be(Avalonia.Layout.HorizontalAlignment.Right);
            panel.FindBar.GetVisualParent<StackPanel>()!.VerticalAlignment.Should().Be(Avalonia.Layout.VerticalAlignment.Top);

            window.KeyPress(Key.G, RawInputModifiers.Control, PhysicalKey.G, null);
            panel.IsGoToLineOpen.Should().BeTrue();
            panel.IsFindOpen.Should().BeFalse("only one bar is open at a time");
            parts.Line.IsFocused.Should().BeTrue();

            var closed = 0;
            panel.GoToLineClosed += (_, _) => closed++;
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            panel.IsGoToLineOpen.Should().BeFalse();
            closed.Should().Be(1);
            parts.Text.IsFocused.Should().BeTrue("closing a bar returns to the document");
            panel.Handle(Key.Escape, KeyModifiers.None).Should().BeFalse("with no bar open Escape belongs to the owner");
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task GoToLineShortcutDoesNothingWithoutGoToLineContent() => HeadlessSession.RunAsync(() =>
    {
        var (window, panel, parts) = Show(1200, withGoToLine: false);
        try
        {
            parts.Text.Focus();
            window.KeyPress(Key.G, RawInputModifiers.Control, PhysicalKey.G, null);
            panel.IsGoToLineOpen.Should().BeFalse();
            parts.Text.IsFocused.Should().BeTrue();
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task F6CyclesVisiblePanesInBothDirections() => HeadlessSession.RunAsync(() =>
    {
        var (window, panel, parts) = Show(1200);
        try
        {
            panel.DetailsVisible = true;
            Dispatcher.UIThread.RunJobs();
            parts.Text.Focus();

            window.KeyPress(Key.F6, RawInputModifiers.None, PhysicalKey.F6, null);
            parts.DetailsText.IsFocused.Should().BeTrue("the closed Find bar is skipped");
            window.KeyPress(Key.F6, RawInputModifiers.None, PhysicalKey.F6, null);
            parts.AskBox.IsFocused.Should().BeTrue();
            window.KeyPress(Key.F6, RawInputModifiers.None, PhysicalKey.F6, null);
            parts.Files.IsKeyboardFocusWithin.Should().BeTrue("F6 wraps to the file list");
            window.KeyPress(Key.F6, RawInputModifiers.Shift, PhysicalKey.F6, null);
            parts.AskBox.IsFocused.Should().BeTrue("Shift+F6 cycles backwards");
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task NarrowWindowsCollapseTheFileListAndDetailsReplacesTheDocument() => HeadlessSession.RunAsync(() =>
    {
        var (window, panel, parts) = Show(1200);
        try
        {
            panel.DetailsVisible = true;
            Dispatcher.UIThread.RunJobs();
            panel.IsNarrow.Should().BeFalse();
            parts.Files.IsEffectivelyVisible.Should().BeTrue();
            parts.Text.IsEffectivelyVisible.Should().BeTrue();
            parts.DetailsText.IsEffectivelyVisible.Should().BeTrue();

            window.Width = DocumentPanel.NarrowWidth - 1;
            Dispatcher.UIThread.RunJobs();
            panel.IsNarrow.Should().BeTrue();
            parts.Files.IsEffectivelyVisible.Should().BeFalse("the list collapses below 1000");
            parts.Text.IsEffectivelyVisible.Should().BeFalse("Details replaces the document");
            parts.DetailsText.IsEffectivelyVisible.Should().BeTrue();

            panel.DetailsVisible = false;
            Dispatcher.UIThread.RunJobs();
            parts.Text.IsEffectivelyVisible.Should().BeTrue();

            window.Width = DocumentPanel.NarrowWidth + 100;
            Dispatcher.UIThread.RunJobs();
            parts.Files.IsEffectivelyVisible.Should().BeTrue();
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task MoreAndBannerHideWhenNothingIsUsableAndTheDocumentHasNoBox() => HeadlessSession.RunAsync(() =>
    {
        var (window, panel, parts) = Show(1200);
        try
        {
            panel.MoreButton.IsVisible.Should().BeFalse("no flyout means no ellipsis button");
            panel.MoreFlyout = new Flyout { Content = new TextBlock() };
            panel.MoreButton.IsVisible.Should().BeTrue();
            panel.MoreVisible = false;
            panel.MoreButton.IsVisible.Should().BeFalse("owners hide it when no action is usable");

            var review = new TextBlock { Text = "Review needed", IsVisible = false };
            panel.BannerContent = review;
            panel.Banner.IsVisible.Should().BeFalse();
            review.IsVisible = true;
            panel.RefreshBanner();
            panel.Banner.IsVisible.Should().BeTrue();

            window.UpdateLayout();
            var border = parts.Text.GetVisualDescendants().OfType<Border>().Single(item => string.Equals(item.Name, "PART_BorderElement", StringComparison.Ordinal));
            border.BorderThickness.Should().Be(new Avalonia.Thickness(0));
            parts.Text.Focus();
            Dispatcher.UIThread.RunJobs();
            border.BorderThickness.Should().Be(new Avalonia.Thickness(0), "focus does not draw a box around the document");
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task ReviewContentsUsesTheSharedPanelWithAReadOnlyNotice() => HeadlessSession.RunAsync(() =>
    {
        var single = new ReviewContentsView(ReviewContents.FromText("Prompt", "request.md", "Hello"));
        var multi = new ReviewContentsView(new ReviewContents("Skill", "0123456789abcdef",
            [ReviewDocument.FromText("SKILL.md", "# Skill"), ReviewDocument.FromText("run.ps1", "1")], []));
        var host = new StackPanel();
        host.Children.Add(single);
        host.Children.Add(multi);
        var window = new Window { Content = host };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            single.Panel.Title.Should().Be("Prompt");
            single.Panel.FileBrowser.Should().BeNull("single-file items show no file list");
            single.Panel.Notice.Should().Be("Read-only. Viewing these files doesn't approve them.");
            single.Panel.MoreButton.IsVisible.Should().BeFalse();
            multi.Panel.FileBrowser.Should().BeSameAs(multi.Tree);
        }
        finally { window.Close(); }
    });
}
