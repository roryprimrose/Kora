using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

using Kora.Application.Documentation;
using Kora.Controls;
using Kora.CodeHighlighting;
using Kora.Core.Presentation.CodeHighlighting;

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

    // Chat replies use the same admitted parser at a conversation scale, with no active links or code actions.
    // Unsupported markup (such as tables) shows the reply's exact text without the diagnostic fallback status.
    internal static IReadOnlyList<Control> RenderChat(string markdown)
    {
        var result = Renderer.Render(markdown);
        return result.IsFallback
            ? [CreateText(result.Source, NativeTextStyle.Paragraph, selectable: true, compact: true)]
            : CreateControls(result, compact: true);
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
        NativeFinalDocumentInteraction? finalInteraction = null, bool compact = false)
    {
        if (result.IsFallback)
        {
            return
            [
                CreateText(result.Status, NativeTextStyle.Status, selectable, compact),
                CreateText(result.Source, NativeTextStyle.Code, selectable, compact),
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
        foreach (var section in result.Sections)
        {
            if (interaction is not null && section.Table is { IsHeader: false }) { continue; }
            if (section.Image is { } picture)
            {
                controls.Add(new NativeDocumentImage(picture));
                continue;
            }
            var text = CreateText(section.Text, section.Style, selectable, compact);
            NativeStrikethroughText.Attach(text, section);
            if (interaction is not null && section.HeadingId is { } id)
            { interaction.RegisterHeading(id, text); }
            Control control = interaction is not null && section.Table is { IsHeader: true } table
                ? interaction.CreateTable(table.Data)
                : section.Code is { } code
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

    private static TextBlock CreateText(string text, NativeTextStyle style, bool selectable, bool compact = false)
    {
        var fontSize = (style, compact) switch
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
            _ => 13,
        };
        TextBlock control = selectable ? new SelectableTextBlock()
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
