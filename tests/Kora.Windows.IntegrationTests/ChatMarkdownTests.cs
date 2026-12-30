using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

using AwesomeAssertions;

using Kora.CodeHighlighting;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class ChatMarkdownTests
{
    [Fact]
    public Task PreviewAndBothTranscriptRolesRenderShortSeparatorsAndPreserveTheMessage() => HeadlessSession.RunAsync(() =>
    {
        const string source = "What is the current time in Seattle?\r\n\r\n| test | here |\r\n| - | - |\r\n| here| there |";
        foreach (var kind in Enum.GetValues<ChatMarkdownKind>())
        {
            var block = new ChatMarkdownBlock { Kind = kind, Markdown = source };
            ChatMarkdownBlock.SetTextScalePercent(block, 150);
            block.Markdown.Should().Be(source);
            block.Children.OfType<TextBlock>().Single().Text.Should().Be("What is the current time in Seattle?");
            var grid = block.Children.OfType<ScrollViewer>().Single().Content.Should().BeOfType<ChatMarkdownTable>().Which;
            ControlAutomationPeer.CreatePeerForElement(grid)!.GetAutomationControlType().Should().Be(AutomationControlType.Table);
            var cells = grid.Children.Cast<TextBlock>().ToArray();
            cells.Select(Text).Should().Equal("test", "here", "here", "there");
            cells.Should().OnlyContain(cell => cell.FontSize == 19.5 && cell.TextWrapping == TextWrapping.Wrap);
            cells[0].FontWeight.Should().Be(FontWeight.SemiBold);
            Grid.GetRow(cells[3]).Should().Be(1);
            Grid.GetColumn(cells[3]).Should().Be(1);
            AutomationProperties.GetLabeledBy(cells[3]).Should().BeSameAs(cells[1]);
            ControlAutomationPeer.CreatePeerForElement(cells[3])!.GetName().Should().Contain("here").And.Contain("there");
        }
    });

    [Fact]
    public Task WideTablesWrapAtLargeTextSizesAndReleaseOldCellsOnReplacement() => HeadlessSession.RunAsync(() =>
    {
        var source = $"| Name | Value |\n| --- | --- |\n| Alice | **{new string('a', 128)}** |";
        var block = new ChatMarkdownBlock { Kind = ChatMarkdownKind.Answer, Markdown = source };
        ChatMarkdownBlock.SetTextScalePercent(block, 200);
        var window = new Window { Width = 320, Height = 450, Content = block };
        window.Show();
        try
        {
            window.UpdateLayout();
            var scroll = block.Children.OfType<ScrollViewer>().Single();
            scroll.Extent.Width.Should().BeGreaterThan(scroll.Viewport.Width);
            var grid = (ChatMarkdownTable)scroll.Content!;
            var cell = (TextBlock)grid.Children[3];
            cell.Bounds.Height.Should().BeGreaterThan(cell.LineHeight);
            var peer = ControlAutomationPeer.CreatePeerForElement(cell)!;
            peer.GetName().Should().Contain("Value").And.Contain(new string('a', 128));
            block.Markdown = "replacement";
            grid.Children.Should().BeEmpty();
            AutomationProperties.GetLabeledBy(cell).Should().BeNull();
            peer.GetName().Should().BeNullOrEmpty();
            Text(cell).Should().BeNullOrEmpty();
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task MixedMarkdownKeepsFormattingAndInertDestinationsInsideAndOutsideTables() => HeadlessSession.RunAsync(() =>
    {
        const string source = "# Heading\n\n- [x] **Done**\n- [ ] ~~*later*~~\n\n"
            + "| Name | State |\n| :--- | ---: |\n| **Alpha** | `ok` |\n| a\\|b | |\n\n"
            + "See https://example.org and [label](file:///private).";
        var controls = MarkdownDocumentRenderer.RenderChat(source, ChatMarkdownKind.Answer);
        var lines = controls.OfType<TextBlock>().ToArray();
        lines.Select(Text).Should().Equal("Heading", "- Checked: Done", "- Unchecked: later",
            "See https://example.org (inert destination) and label (destination: file:///private).");
        var struck = lines[2].Inlines!.OfType<Span>().Single();
        struck.TextDecorations.Should().BeSameAs(TextDecorations.Strikethrough);
        struck.Inlines.OfType<Span>().Single().FontStyle.Should().Be(FontStyle.Italic);
        ControlAutomationPeer.CreatePeerForElement(lines[2])!.GetName().Should().Contain("strikethrough: later");
        var grid = (ChatMarkdownTable)controls.OfType<ScrollViewer>().Single().Content!;
        var cells = grid.Children.Cast<TextBlock>().ToArray();
        cells.Select(Text).Should().Equal("Name", "State", "Alpha", "ok", "a|b", "(empty cell)");
        cells[2].Inlines!.OfType<Span>().Single().FontWeight.Should().Be(FontWeight.Bold);
        cells[3].Inlines!.OfType<Span>().Single().FontFamily.Name.Should().Be("Consolas");
        cells[3].TextAlignment.Should().Be(TextAlignment.Right);
        controls.Should().OnlyContain(item => item is TextBlock || item is ScrollViewer);
    });

    [Fact]
    public Task UntrustedMarkupAndDiagramFencesStayTextWithoutFlatteningSurroundingMarkdown() => HeadlessSession.RunAsync(() =>
    {
        const string source = "**Before** &amp; <b>text</b> ![photo](https://example.org/image)\n\n"
            + "<script>ignored()</script>\n\n```mermaid\nflowchart LR\nA -->|go| B\n```\n\n"
            + "~~~text\n| --- | --- |\n~~literal~~\n~~~\n\n    line one\n    line two\n\n*After*";
        foreach (var kind in new[] { ChatMarkdownKind.Preview, ChatMarkdownKind.Answer })
        {
            var controls = MarkdownDocumentRenderer.RenderChat(source, kind);
            controls.Should().OnlyContain(item => item is TextBlock || item is NativeCodeBlock);
            var lines = controls.Select(item => item is NativeCodeBlock code ? code.Reader : (TextBlock)item).ToArray();
            Text(lines[0]).Should().Be("Before & <b>text</b> ![photo](https://example.org/image)");
            Text(lines[1]).Should().Be("<script>ignored()</script>");
            Text(lines[2]).Should().Contain("flowchart LR").And.Contain("A -->|go| B");
            Text(lines[3]).Should().Contain("| --- | --- |").And.Contain("~~literal~~");
            Text(lines[4]).ReplaceLineEndings("\n").Should().Be("line one\nline two");
            lines[5].Inlines!.OfType<Span>().Single().FontStyle.Should().Be(FontStyle.Italic);
        }
    });

    [Fact]
    public Task InvalidAndOverBudgetTablesRetainCompleteSourceRatherThanDroppingCells() => HeadlessSession.RunAsync(() =>
    {
        foreach (var row in new[] { "| one |", "| one | two | three |", $"| {new string('a', 2049)} | two |" })
        {
            var source = "**Before**\n\n| A | B |\n| --- | --- |\n" + row;
            var controls = MarkdownDocumentRenderer.RenderChat(source, ChatMarkdownKind.Preview);
            controls.Should().ContainSingle().Which.Should().BeOfType<TextBlock>().Which.Text.Should().Be(source);
        }
    });

    private static string Text(TextBlock block) => block.Inlines?.Text ?? block.Text!;
}
