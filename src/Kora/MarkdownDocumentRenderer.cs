using System.Text;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

using Kora.Application.Documentation;
using Kora.Controls;
using Kora.CodeHighlighting;
using Kora.Core.Configuration;
using Kora.Core.Presentation.CodeHighlighting;
using Kora.Core.Presentation.MarkdownStrikethrough;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora;

// The guide and grants share precisely the same admission/parser/rendering profile.
internal static class MarkdownDocumentRenderer
{
    internal static NativeDetailRenderer Renderer { get; set; } =
        new(NullLogger<NativeDetailRenderer>.Instance);

    public static IReadOnlyList<Control> Render(string markdown,
        IReadOnlyDictionary<string, UserDocumentationImage>? images = null) =>
        CreateControls(Renderer.Render(markdown, images: images));

    // Chat never activates destinations. Unsupported markup stays readable as source.
    // App text size scales chat typography from its 100% sizes; layout margins stay fixed.
    internal static IReadOnlyList<Control> RenderChat(string markdown, ChatMarkdownKind kind,
        int textScalePercent = ReaderTextScaleSettings.DefaultPercent)
    {
        ReaderTextScaleSettings.ValidatePercent(textScalePercent);
        var textScale = (double)textScalePercent / ReaderTextScaleSettings.DefaultPercent;
        var result = Renderer.Render(markdown, chat: kind);
        var selectable = kind == ChatMarkdownKind.Answer;
        return result.IsFallback
            ? [CreateText(result.Source.Length == 0 ? result.Status : result.Source, NativeTextStyle.Paragraph, selectable, compact: true, textScale)]
            : CreateControls(result, selectable, chat: kind, textScale: textScale);
    }

    private static void FormatChatText(TextBlock text, string content, NativeClipboardNode block)
    {
        var inlines = new InlineCollection();
        var accessible = new StringBuilder();
        void Append(NativeClipboardNode parent, InlineCollection target)
        {
            var cursor = parent.Start;
            void Literal(int end)
            {
                if (cursor >= end) { return; }
                var value = content[(cursor - block.Start)..(end - block.Start)];
                target.Add(new Run(value));
                accessible.Append(value);
            }
            foreach (var child in parent.Children)
            {
                Literal(child.Start);
                var span = new Span();
                switch (child.Tag)
                {
                    case NativeClipboardTag.Strong: span.FontWeight = FontWeight.Bold; break;
                    case NativeClipboardTag.Emphasis: span.FontStyle = FontStyle.Italic; break;
                    case NativeClipboardTag.Code: span.FontFamily = new FontFamily("Consolas"); break;
                    case NativeClipboardTag.Strike:
                        span.TextDecorations = TextDecorations.Strikethrough;
                        accessible.Append(NativeMarkdownStrikethroughProfile.StartLabel);
                        break;
                }
                Append(child, span.Inlines);
                if (child.Tag == NativeClipboardTag.Strike) { accessible.Append(']'); }
                target.Add(span);
                cursor = child.End;
            }
            Literal(parent.End);
        }
        Append(block, inlines);
        text.Inlines = inlines;
        AutomationProperties.SetName(text, accessible.ToString());
    }

    internal const string FinalInteractionFallbackStatus =
        "Final document interaction exceeds the native control bound; exact source fallback. No links or code actions are active.";

    internal static bool RequiresFinalSourceFallback(NativeDocumentResult result)
    {
        var headingCount = result.Sections.Count(section => section.HeadingId is not null);
        return result.Sections.Sum(section => section.Table is { IsHeader: false } ? 0L
            : (section.Table is { IsHeader: true } table
                ? 7L + table.Data.Headers.Length * 2L + table.Data.Rows.Length * (long)table.Data.Headers.Length : 1L)
                + section.Links.Length + section.ExternalLinks.Count * 2L + (section.Code is null ? 0 : 12))
            + (headingCount == 0 ? 0 : 4L + headingCount * 2L)
            > Core.Presentation.NativeDetailProfile.MaximumNodes;
    }

    internal static IReadOnlyList<Control> CreateControls(NativeDocumentResult result, bool selectable = true,
        NativeDocumentInteraction? interaction = null,
        NativeFinalDocumentInteraction? finalInteraction = null, ChatMarkdownKind? chat = null, double textScale = 1)
    {
        var compact = chat is not null;
        if (result.IsFallback)
        {
            return
            [
                CreateText(result.Status, NativeTextStyle.Status, selectable, compact, textScale),
                CreateText(result.Source, NativeTextStyle.Code, selectable, compact, textScale),
            ];
        }

        if (finalInteraction is not null && RequiresFinalSourceFallback(result))
        {
            return
            [
                CreateText(FinalInteractionFallbackStatus,
                    NativeTextStyle.Status, selectable: false),
                CreateText(result.Source, NativeTextStyle.Code, selectable: false),
            ];
        }

        // Bound the entire view, not just each block; large documents stay ordinary monospace text.
        var codeBytes = result.Sections.Where(section => section.Code is not null)
            .Sum(section => (long)section.Code!.Text.Length);
        var highlight = codeBytes <= CodeHighlightProfile.MaximumUtf8Bytes
            && result.Sections.Count(section => section.Code is not null) <= 16;
        var controls = new List<Control>();
        ChatMarkdownTable? chatTable = null;
        foreach (var section in result.Sections)
        {
            if (compact && section.Table is { } part)
            {
                if (part.IsHeader)
                {
                    chatTable = new ChatMarkdownTable(part.Data, textScale);
                    controls.Add(new ScrollViewer
                    {
                        Content = chatTable,
                        Focusable = true,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    });
                }
                var grid = chatTable ?? throw new InvalidOperationException("Chat table has no header.");
                var row = grid.RowDefinitions.Count;
                var values = part.IsHeader ? part.Data.Headers : part.Data.Rows[row - 1];
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                for (var column = 0; column < values.Length; column++)
                {
                    var value = values[column];
                    var content = value.Length > 0 ? value : part.IsHeader ? "(empty header)" : "(empty cell)";
                    var cell = CreateText(content, NativeTextStyle.Paragraph, selectable, compact, textScale, namedChatText: true);
                    if (section.FormattedBlock?.Children[column] is { Children.IsEmpty: false } formatting)
                    {
                        // The shared semantic row includes a header label before each literal value.
                        FormatChatText(cell, value, formatting with { Start = formatting.End - value.Length, Length = value.Length });
                    }
                    grid.AddCell(cell, part.Data, row, column);
                }
                continue;
            }
            if (interaction is not null && section.Table is { IsHeader: false }) { continue; }
            if (section.Image is { } picture)
            {
                controls.Add(new NativeDocumentImage(picture));
                continue;
            }
            var text = CreateText(section.Text, section.Style, selectable, compact, textScale,
                namedChatText: compact && section.FormattedBlock is not null);
            if (compact && section.FormattedBlock is { } block) { FormatChatText(text, section.Text, block); }
            NativeStrikethroughText.Attach(text, section);
            if (interaction is not null && section.HeadingId is { } id)
            { interaction.RegisterHeading(id, text); }
            Control control = interaction is not null && section.Table is { IsHeader: true } table
                ? interaction.CreateTable(table.Data)
                : chat != ChatMarkdownKind.Preview && section.Code is { } code
                    ? new NativeCodeBlock(code, text, highlight, finalInteraction is null ? null : () => finalInteraction.CanReadCode) : text;
            controls.Add(control);
            if (interaction is not null) { controls.AddRange(interaction.CreateLinks(section.Links)); }
            if (finalInteraction is not null)
            {
                foreach (var link in section.ExternalLinks) { controls.Add(finalInteraction.CreateLink(link)); }
            }
        }
        if (finalInteraction is not null && interaction?.CreateHeadingIndex(result.Sections) is { } index)
        {
            controls.Insert(0, index);
        }
        return controls;
    }

    // The stock peer reads inline text instead of the explicit cell header or strikethrough description.
    private sealed class ChatTextPeer(TextBlock owner) : TextBlockAutomationPeer(owner)
    {
        protected override string? GetNameCore() => AutomationProperties.GetName(Owner) ?? base.GetNameCore();
    }

    private sealed class ChatText : TextBlock
    {
        protected override Type StyleKeyOverride => typeof(TextBlock);
        protected override AutomationPeer OnCreateAutomationPeer() => new ChatTextPeer(this);
    }

    private sealed class SelectableChatText : SelectableTextBlock
    {
        protected override Type StyleKeyOverride => typeof(SelectableTextBlock);
        protected override AutomationPeer OnCreateAutomationPeer() => new ChatTextPeer(this);
    }

    private static TextBlock CreateText(string text, NativeTextStyle style, bool selectable, bool compact = false,
        double textScale = 1, bool namedChatText = false)
    {
        var fontSize = textScale * (style, compact) switch
        {
            (NativeTextStyle.Heading1, false) => 32,
            (NativeTextStyle.Heading2, false) => 23,
            (NativeTextStyle.Heading, false) => 17,
            (NativeTextStyle.Code, false) => 13,
            (_, false) => 14,
            (NativeTextStyle.Heading1, true) => 18,
            (NativeTextStyle.Heading2, true) => 16,
            (NativeTextStyle.Heading, true) => 14,
            (NativeTextStyle.Code, true) => 12,
            _ => NativeReaderTypography.ChatBodyFontSize,
        };
        TextBlock control = namedChatText ? selectable ? new SelectableChatText() : new ChatText()
            : selectable ? new SelectableTextBlock()
            : style is NativeTextStyle.Table or NativeTextStyle.Checklist
                ? new NamedTextBlock { Focusable = true } : new TextBlock();
        control.Text = text;
        control.FontSize = fontSize;
        control.FontWeight = style is NativeTextStyle.Heading1 or NativeTextStyle.Heading2
            or NativeTextStyle.Heading or NativeTextStyle.Status ? FontWeight.SemiBold : FontWeight.Normal;
        control.FontFamily = style == NativeTextStyle.Code ? new FontFamily("Consolas") : FontFamily.Default;
        control.Margin = compact ? new Thickness(0, 2, 0, 6) : new Thickness(0, 4, 0, 10);
        control.LineHeight = fontSize * (compact ? 1.45 : 1.55);
        control.TextWrapping = TextWrapping.Wrap;
        control.HorizontalAlignment = HorizontalAlignment.Stretch;
        control.ContextMenu = null;
        return control;
    }
}
