using System.Diagnostics;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;

using Kora.Application.Documentation;
using Kora.Core.Presentation;
using Kora.Core.Presentation.MarkdownStrikethrough;
using Kora.Core.Presentation.CodeHighlighting;
using Kora.CodeHighlighting;

using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Markdig.Renderers.Html;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class NativeDetailRenderer(
    ILogger<NativeDetailRenderer> logger, bool available = true, bool pipeTablesAvailable = false,
    bool checklistsAvailable = false, bool strikethroughAvailable = false)
{
    private static readonly ActivitySource ActivitySource =
        new("Kora.Desktop", typeof(NativeDetailRenderer).Assembly.GetName().Version!.ToString());
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder
    {
        MaximumNestingDepth = NativeDetailProfile.MaximumNesting,
    }.UsePreciseSourceLocation().UseAutoIdentifiers(AutoIdentifierOptions.None).Build();
    private static readonly MarkdownPipeline GuidePipeline = new MarkdownPipelineBuilder
    {
        MaximumNestingDepth = NativeDetailProfile.MaximumNesting,
    }.UsePreciseSourceLocation().UseAutoIdentifiers(AutoIdentifierOptions.GitHub).Build();
    private static readonly MarkdownPipeline TablePipeline = new MarkdownPipelineBuilder
    {
        MaximumNestingDepth = NativeDetailProfile.MaximumNesting,
    }.UsePipeTables(new PipeTableOptions
    {
        RequireHeaderSeparator = true,
        UseHeaderForColumnCount = false,
    }).UsePreciseSourceLocation().UseAutoIdentifiers(AutoIdentifierOptions.None).Build();
    private static readonly MarkdownPipeline ChecklistPipeline = new MarkdownPipelineBuilder
    {
        MaximumNestingDepth = NativeDetailProfile.MaximumNesting,
    }.UseTaskLists().UsePreciseSourceLocation().UseAutoIdentifiers(AutoIdentifierOptions.None).Build();
    private static readonly MarkdownPipeline ChatPipeline = new MarkdownPipelineBuilder
    {
        MaximumNestingDepth = NativeDetailProfile.MaximumNesting,
    }.UsePipeTables(new PipeTableOptions
    {
        // GFM normalization silently discards excess cells. Validate the untrimmed rows instead.
        RequireHeaderSeparator = true,
        UseHeaderForColumnCount = false,
    }).UseTaskLists().UseEmphasisExtras(EmphasisExtraOptions.Strikethrough).UseAutoLinks()
        .UsePreciseSourceLocation().Build();
    private static readonly HashSet<Type> SupportedTypes =
    [
        typeof(MarkdownDocument), typeof(HeadingBlock), typeof(ParagraphBlock), typeof(ListBlock),
        typeof(ListItemBlock), typeof(QuoteBlock), typeof(CodeBlock), typeof(FencedCodeBlock),
        typeof(ThematicBreakBlock), typeof(LinkReferenceDefinition), typeof(LinkReferenceDefinitionGroup),
        typeof(LiteralInline), typeof(CodeInline), typeof(LineBreakInline),
        typeof(AutolinkInline), typeof(LinkInline), typeof(EmphasisInline), typeof(ContainerInline),
    ];

    // Supported: CommonMark headings, paragraphs, lists, quotes, breaks, literal/code text,
    // Destinations stay inert here. Help and scoped Details own their separate navigation rules.
    // Images are admitted only from a host-supplied bundled catalogue; every other image stays unsupported.
    internal NativeDocumentResult Render(
        string source,
        DetailContentKind kind = DetailContentKind.Markdown,
        DetailContentReference? reference = null,
        NativeDetailFormat format = NativeDetailFormat.TextV1,
        IReadOnlyDictionary<string, UserDocumentationImage>? images = null,
        bool guide = false,
        ChatMarkdownKind? chat = null)
    {
        var isChat = chat is not null;
        var tables = isChat || kind == DetailContentKind.Markdown
            && format == NativeDetailFormat.PipeTablesV2 && pipeTablesAvailable;
        var checklists = kind == DetailContentKind.Markdown && format == NativeDetailFormat.MarkdownChecklistsV3;
        var strikethrough = kind == DetailContentKind.Markdown && format == NativeDetailFormat.MarkdownStrikethroughV4;
        var profile = isChat ? "native-chat-v1" : strikethrough ? NativeMarkdownStrikethroughProfile.Name : checklists ? NativeMarkdownChecklistProfile.Name
            : tables ? NativeMarkdownTableProfile.Name : NativeDetailProfile.Name;
        NativeDocumentResult Fallback(string text, string reason, string message, DetailContentReference? item,
            int blocks = 0, int nodes = 0, int depth = 0) =>
            SourceFallback(text, reason, message, item, blocks, nodes, depth, profile);
        using var render = ActivitySource.StartActivity("presentation.render");
        render?.SetStatus(ActivityStatusCode.Error);
        render?.SetTag("kora.item.id", reference?.ItemId.Value);
        render?.SetTag("kora.item.revision", reference?.Revision);
        render?.SetTag("kora.presentation.profile", profile);
        ArgumentNullException.ThrowIfNull(source);
        int byteCount;
        try { byteCount = Utf8.GetByteCount(source); }
        catch (EncoderFallbackException)
        {
            return Fallback(string.Empty, "InvalidUnicode", "Invalid Unicode source; rendering refused.", reference);
        }
        if (byteCount > NativeDetailProfile.MaximumUtf8Bytes)
        {
            // Unadmitted callers (guide/grants facade) cannot create an oversized source control.
            return Fallback(string.Empty, "ByteLimit",
                "Source exceeds native-text-v1 256 KiB UTF-8; rendering refused. Nothing was truncated.", reference);
        }
        if (string.IsNullOrWhiteSpace(source))
        {
            return Fallback(source, "EmptySource", "Source has no readable text; rendering refused.", reference);
        }
        if (!available)
        {
            return Fallback(source, "Unavailable", "Renderer unavailable; the unchanged source is shown instead.", reference);
        }
        if (kind is not (DetailContentKind.PlainText or DetailContentKind.Markdown) || !Enum.IsDefined(format)
            || chat is { } mode && (!Enum.IsDefined(mode) || kind != DetailContentKind.Markdown
                || format != NativeDetailFormat.TextV1 || guide || images is not null || reference is not null))
        {
            return Fallback(source, "UnsupportedKind", "Unsupported content kind; exact source fallback.", reference);
        }
        if (kind == DetailContentKind.PlainText)
        {
            render?.SetStatus(ActivityStatusCode.Ok);
            return Success(source, [new(source, NativeTextStyle.Paragraph)], 0, 1, 1);
        }
        if (checklists && !checklistsAvailable)
        {
            return Fallback(source, "ChecklistUnavailable",
                $"{profile} unavailable pending profile qualification; exact source fallback.", reference);
        }
        if (strikethrough && !strikethroughAvailable)
        {
            return Fallback(source, "StrikethroughUnavailable",
                $"{profile} unavailable pending profile qualification; exact source fallback.", reference);
        }
        var preflight = Preflight(source, format, tables, checklists, strikethrough, isChat);
        if (preflight is not null)
        {
            return Fallback(source, "SourcePreflight", preflight, reference);
        }

        MarkdownDocument document;
        try { document = Markdown.Parse(source, isChat ? ChatPipeline : strikethrough ? StrikethroughPipeline
            : checklists ? ChecklistPipeline : tables ? TablePipeline : guide ? GuidePipeline : Pipeline); }
        catch (InvalidOperationException)
        {
            // Markdig's nesting guard throws InvalidOperationException. Never log its source-bearing message.
            return Fallback(source, "ParserGuard", "Parser nesting/error guard; exact source fallback.", reference);
        }

        var validation = Validate(document, tables, checklists || isChat, strikethrough || isChat, images, isChat);
        if (validation.Error is not null)
        {
            return Fallback(source, "Structure", validation.Error, reference,
                validation.Blocks, validation.Nodes, validation.Depth);
        }
        // Keep ordinary chat lines and spacing as typed unless Markdown actually transforms the text.
        if (chat is ChatMarkdownKind.Message or ChatMarkdownKind.Preview && document.Count > 0 && document.All(block =>
            block is ParagraphBlock { Inline: { } paragraph } && paragraph.All(inline =>
                inline is LiteralInline { IsFirstCharacterEscaped: false } or LineBreakInline { IsBackslash: false })))
        {
            render?.SetStatus(ActivityStatusCode.Ok);
            return Success(source, [new(source, NativeTextStyle.Paragraph)], validation.Blocks, validation.Nodes, validation.Depth);
        }
        if (tables && ValidateTables(document, source, isChat) is { } tableError)
        {
            return Fallback(source, "TableStructure", tableError, reference,
                validation.Blocks, validation.Nodes, validation.Depth);
        }
        if (!isChat && document.Descendants<CodeBlock>().Any(code => !HasContiguousCodeSource(code, source)))
        {
            return Fallback(source, "CodeSource",
                "Noncontiguous literal code source; exact source fallback (container markers are not code).", reference,
                validation.Blocks, validation.Nodes, validation.Depth);
        }
        List<NativeTextSection> sections;
        try
        {
            if (isChat)
            {
                // Keep the literal image syntax, including destination, without creating an image or link.
                foreach (var image in document.Descendants<LinkInline>().Where(link => link.IsImage).ToArray())
                {
                    image.ReplaceBy(new LiteralInline(source.Substring(image.Span.Start, image.Span.Length)), copyChildren: false);
                }
            }
            sections = Flatten(document, source, strikethrough, images, guide, isChat);
        }
        catch (InvalidDataException)
        {
            return Fallback(source, "SemanticLimit",
                tables ? "Semantic text limit exceeded (including table-cell UTF-8 limits); exact source fallback."
                    : "Semantic text limit exceeded; exact source fallback.", reference);
        }
        catch (InvalidOperationException)
        {
            return Fallback(source, "RenderGuard", "Native rendering guard failed; exact source fallback.", reference,
                validation.Blocks, validation.Nodes, validation.Depth);
        }
        // Native controls are one per section, never a recursive control tree.
        if (sections.Count > NativeDetailProfile.MaximumNodes
            || isChat && sections.Sum(section => section.Table is { IsHeader: true } table
                ? 2 + table.Data.Headers.Length * (table.Data.Rows.Length + 1) : 1) > NativeDetailProfile.MaximumNodes)
        {
            return Fallback(source, "ControlLimit", "Native control limit exceeded; exact source fallback.", reference);
        }
        var semantic = string.Join(Environment.NewLine + Environment.NewLine, sections.Select(section => section.Text));
        if (string.IsNullOrWhiteSpace(semantic))
        {
            return Fallback(source, "EmptyProjection", "No readable native projection; exact source fallback.", reference);
        }
        NativeClipboardSelection selection;
        try { selection = ClipboardSelection(document, sections, semantic, strikethrough); }
        catch (InvalidOperationException)
        {
            return Fallback(source, "ClipboardMapping", "Native clipboard mapping failed; exact source fallback.", reference,
                validation.Blocks, validation.Nodes, validation.Depth);
        }
        render?.SetStatus(ActivityStatusCode.Ok);
        if (isChat)
        {
            return new(source, semantic, "Rendered read-only chat Markdown.", false, sections,
                validation.Blocks, validation.Nodes, validation.Depth);
        }
        return new(source, semantic,
            $"Rendered the {profile} subset of CommonMark text. External links cannot run actions, and emphasis appears as plain text."
                + " Heading navigation within this document is available in Details."
                + (tables ? " Tables keep complete rows labelled by their headers. Details offers read-only cell navigation and text sorting by ordinal comparison." : string.Empty)
                + (checklists ? " Checklist states are display text only, not tasks or interactive checkboxes." : string.Empty)
                + (strikethrough ? " Struck-through wording is labelled display text, not a change review, task state, action or permission." : string.Empty)
                + (sections.Any(section => section.Image is not null)
                    ? " Bundled images appear with their text alternatives. Nothing is loaded from external files or the network." : string.Empty),
            false, sections, validation.Blocks, validation.Nodes, validation.Depth,
            ClipboardHtml: ClipboardHtml(document), ClipboardSelection: selection);
    }

    private static NativeDocumentResult Success(
        string source, IReadOnlyList<NativeTextSection> sections, int blocks, int nodes, int depth) =>
        new(source, source, "Rendered native-text-v1 plain text.", false, sections, blocks, nodes, depth);

    private NativeDocumentResult SourceFallback(
        string source, string reason, string message, DetailContentReference? reference,
        int blocks, int nodes, int depth, string profile)
    {
        RenderFallback(logger, reason, reference?.ItemId.Value, reference?.Revision,
            profile, blocks, nodes, depth);
        return new(source, source, message, true, [], blocks, nodes, depth);
    }

    private static string? Preflight(string source, NativeDetailFormat format, bool tables, bool checklists, bool strikethrough, bool isChat)
    {
        // Conservative lexical rejection complements Markdig's pre-parse nesting cap.
        // False positives stay readable as exact source rather than being partially rendered.
        var brackets = 0;
        var parentheses = 0;
        foreach (var line in source.AsSpan().EnumerateLines())
        {
            var indent = 0;
            var quotes = 0;
            foreach (var character in line)
            {
                if (character == ' ') { indent++; }
                else if (character == '\t') { indent += 4; }
                else { break; }
            }
            var prefix = line.TrimStart();
            while (!prefix.IsEmpty && prefix[0] == '>')
            {
                quotes++;
                prefix = prefix[1..].TrimStart();
            }
            if (quotes > NativeDetailProfile.MaximumNesting || indent / 2 > NativeDetailProfile.MaximumNesting)
            {
                return "Source nesting preflight exceeds depth 32; exact source fallback.";
            }
            foreach (var character in line)
            {
                switch (character)
                {
                    case '[': brackets++; break;
                    case ']': brackets = Math.Max(0, brackets - 1); break;
                    case '(': parentheses++; break;
                    case ')': parentheses = Math.Max(0, parentheses - 1); break;
                }
                if (brackets > NativeDetailProfile.MaximumNesting || parentheses > NativeDetailProfile.MaximumNesting)
                {
                    return "Source nesting preflight exceeds depth 32; exact source fallback.";
                }
            }
            // Bound padding work before the pipe parser can expand a very wide, ragged row.
            // Chat checks actual column counts later, after resolving escapes and inline code.
            if (isChat)
            {
                if (line.Count('|') > NativeMarkdownTableProfile.MaximumCellsPerDocument + 1)
                {
                    return "Table delimiter limit exceeded; exact source fallback.";
                }
                continue;
            }
            var trimmed = line.Trim();
            if (trimmed.Contains('|') && IsTableSeparator(trimmed) && !tables)
            {
                return format == NativeDetailFormat.PipeTablesV2
                    ? $"{NativeMarkdownTableProfile.Name} unavailable pending profile qualification; exact source fallback."
                    : "Unsupported Markdown extension/table; exact source fallback.";
            }
            if (!strikethrough && trimmed.Contains("~~", StringComparison.Ordinal)
                || trimmed.StartsWith(":::", StringComparison.Ordinal)
                || trimmed.StartsWith("[^", StringComparison.Ordinal)
                || !checklists && (trimmed.Contains("[ ]", StringComparison.Ordinal)
                    || trimmed.Contains("[x]", StringComparison.OrdinalIgnoreCase)))
            {
                return "Unsupported Markdown extension/table; exact source fallback.";
            }
        }
        return null;
    }

    private static bool IsTableSeparator(ReadOnlySpan<char> line)
    {
        var dash = false;
        foreach (var character in line)
        {
            if (character == '-') { dash = true; }
            else if (character is not ('|' or ':' or ' ' or '\t')) { return false; }
        }
        return dash;
    }

    internal static (string? Error, int Blocks, int Nodes, int Depth) Validate(
        MarkdownDocument document, bool tables = false, bool checklists = false, bool strikethrough = false,
        IReadOnlyDictionary<string, UserDocumentationImage>? images = null, bool isChat = false)
    {
        var pending = new Stack<(MarkdownObject Node, int Depth)>();
        pending.Push((document, 0));
        var blocks = 0;
        var nodes = 0;
        var depth = 0;
        string? unsupported = null;
        while (pending.TryPop(out var entry))
        {
            nodes++;
            if (entry.Node is Block and not MarkdownDocument) { blocks++; }
            depth = Math.Max(depth, entry.Depth);
            if (blocks > NativeDetailProfile.MaximumBlocks || nodes > NativeDetailProfile.MaximumNodes
                || depth > NativeDetailProfile.MaximumNesting)
            {
                return ("Structural limit exceeded (512 blocks / 4096 nodes / depth 32); exact source fallback.",
                    blocks, nodes, depth);
            }
            unsupported ??= Unsupported(entry.Node, tables, checklists, strikethrough, images, isChat);
            // Advance siblings without recursively constructing or queuing a large visual tree.
            switch (entry.Node)
            {
                case ContainerBlock container:
                    for (var index = container.Count - 1; index >= 0; index--)
                    {
                        pending.Push((container[index], entry.Depth + 1));
                        if (pending.Count + nodes > NativeDetailProfile.MaximumNodes)
                        {
                            return ("Structural limit exceeded (4096 nodes); exact source fallback.",
                                blocks, pending.Count + nodes, depth);
                        }
                    }
                    break;
                case LeafBlock { Inline: { } inline }:
                    pending.Push((inline, entry.Depth + 1));
                    break;
                case ContainerInline container:
                    for (var child = container.LastChild; child is not null; child = child.PreviousSibling)
                    {
                        pending.Push((child, entry.Depth + 1));
                        if (pending.Count + nodes > NativeDetailProfile.MaximumNodes)
                        {
                            return ("Structural limit exceeded (4096 nodes); exact source fallback.",
                                blocks, pending.Count + nodes, depth);
                        }
                    }
                    break;
            }
        }
        return (unsupported, blocks, nodes, depth);
    }

    private static string? Unsupported(MarkdownObject node, bool tables, bool checklists, bool strikethrough,
        IReadOnlyDictionary<string, UserDocumentationImage>? images, bool isChat) =>
        node switch
        {
            HtmlBlock or HtmlInline or HtmlEntityInline or LinkInline { IsImage: true } or FencedCodeBlock when isChat => null,
            HtmlBlock or HtmlInline => "Unsupported raw HTML; exact source fallback (no HTML/resource loading).",
            LinkInline { IsImage: true } image when FindAdmittedImage(image, images) is not null => null,
            LinkInline { IsImage: true } => "Unsupported image; exact source fallback (no resource loading).",
            FencedCodeBlock code when code.Info?.TrimStart().StartsWith("mermaid", StringComparison.OrdinalIgnoreCase) == true =>
                "Unsupported Mermaid; exact source fallback (no diagram execution).",
            EmphasisInline { DelimiterCount: not (1 or 2) } =>
                "Unsupported emphasis extension; exact source fallback.",
            EmphasisInline { DelimiterChar: '~' } emphasis when !strikethrough || emphasis.DelimiterCount != 2 =>
                "Unsupported emphasis extension; exact source fallback.",
            _ when tables && (node.GetType() == typeof(Table) || node.GetType() == typeof(TableRow)
                || node.GetType() == typeof(TableCell)) => null,
            TaskList when checklists => null,
            _ when SupportedTypes.Contains(node.GetType()) => null,
            _ => "Unsupported Markdown node/extension; exact source fallback.",
        };

    // An admitted image is the only content of a body paragraph, has literal alternative text and no title,
    // and names an exact entry in the host-supplied bundled catalogue.
    private static UserDocumentationImage? FindAdmittedImage(
        LinkInline image, IReadOnlyDictionary<string, UserDocumentationImage>? images)
    {
        if (images is null || image.Url is not { } url || !string.IsNullOrEmpty(image.Title)
            || image.Parent is not { ParentBlock: ParagraphBlock { Parent: not TableCell } } paragraph
            || !ReferenceEquals(paragraph.FirstChild, image) || !ReferenceEquals(paragraph.LastChild, image)
            || image.Any(child => child is not LiteralInline)
            || string.IsNullOrWhiteSpace(ImageAlternativeText(image)))
        {
            return null;
        }
        return images.GetValueOrDefault(url);
    }

    private static string ImageAlternativeText(LinkInline image) =>
        string.Concat(image.OfType<LiteralInline>().Select(literal => literal.Content.ToString()));

    private static string ImageText(LinkInline image) => "Image: " + ImageAlternativeText(image);

    private static bool HasContiguousCodeSource(CodeBlock code, string source)
    {
        for (var index = 1; index < code.Lines.Count; index++)
        {
            var end = code.Lines.Lines[index - 1].Slice.End + 1;
            if (end < source.Length && source[end] == '\r') { end++; }
            if (end < source.Length && source[end] == '\n') { end++; }
            if (end != code.Lines.Lines[index].Slice.Start) { return false; }
        }
        return true;
    }

    private static List<NativeTextSection> Flatten(MarkdownDocument document, string source, bool strikethrough,
        IReadOnlyDictionary<string, UserDocumentationImage>? images, bool guide, bool isChat)
    {
        var sections = new List<NativeTextSection>();
        var semanticBudget = new BoundedNativeText();
        var tableNumber = 0;
        void AddSection(NativeTextSection section)
        {
            if (sections.Count != 0) { semanticBudget.Append(Environment.NewLine + Environment.NewLine); }
            semanticBudget.Append(section.Text);
            sections.Add(section);
        }
        var pending = new Stack<(Block Block, string Prefix)>();
        for (var index = document.Count - 1; index >= 0; index--) { pending.Push((document[index], string.Empty)); }
        while (pending.TryPop(out var entry))
        {
            var block = entry.Block;
            if (block is Table table)
            {
                var tableLinks = new List<NativeExternalDocumentLink>();
                foreach (var node in table.Descendants<Inline>())
                {
                    if (node is LinkInline link) { CaptureExternalLink(link, link.Url, tableLinks); }
                    else if (node is AutolinkInline autolink) { CaptureExternalLink(autolink, autolink.Url, tableLinks); }
                }
                foreach (var section in ProjectTable(table, ++tableNumber))
                {
                    AddSection(section.Table is { IsHeader: true } ? section with { ExternalLinks = tableLinks } : section);
                }
                continue;
            }
            // CommonMark definitions are counted metadata; each used destination is
            // projected by its link, while unused definitions remain in exact source.
            if (block is LinkReferenceDefinition) { continue; }
            if (block is ContainerBlock container)
            {
                var number = block is ListBlock list && int.TryParse(list.OrderedStart,
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out var start) ? start : 1;
                for (var index = container.Count - 1; index >= 0; index--)
                {
                    var prefix = block switch
                    {
                        QuoteBlock => entry.Prefix + "> ",
                        ListBlock { IsOrdered: true } => entry.Prefix + (number + (long)index).ToString(CultureInfo.InvariantCulture) + ". ",
                        ListBlock => entry.Prefix + "- ",
                        _ => entry.Prefix,
                    };
                    pending.Push((container[index], prefix));
                }
                continue;
            }
            var strikeProjection = strikethrough ? new InlineStrikethroughProjection(entry.Prefix.Length) : null;
            var links = ImmutableArray.CreateBuilder<NativeDocumentLink>();
            var externalLinks = new List<NativeExternalDocumentLink>();
            List<GuideLink>? guideLinks = guide ? [] : null;
            var text = block switch
            {
                HtmlBlock html => html.Lines.ToString(),
                CodeBlock code => code.Lines.ToString(),
                ThematicBreakBlock => "—",
                LeafBlock leaf => InlineText(leaf.Inline, strikeProjection, links, externalLinks,
                    guideLinks: guideLinks, prefixLength: entry.Prefix.Length),
                _ => throw new InvalidOperationException("The validated native block is unsupported."),
            };
            var style = block switch
            {
                HeadingBlock { Level: 1 } => NativeTextStyle.Heading1,
                HeadingBlock { Level: 2 } => NativeTextStyle.Heading2,
                HeadingBlock => NativeTextStyle.Heading,
                CodeBlock => NativeTextStyle.Code,
                LeafBlock { Inline.FirstChild: TaskList } => NativeTextStyle.Checklist,
                _ => NativeTextStyle.Paragraph,
            };
            CodeSource? codeSource = null;
            if (block is CodeBlock codeBlock && codeBlock.Lines.Count > 0
                && (!isChat || HasContiguousCodeSource(codeBlock, source)))
            {
                var first = codeBlock.Lines.Lines[0].Slice;
                var last = codeBlock.Lines.Lines[codeBlock.Lines.Count - 1].Slice;
                // Markdig slices refer to the admitted string. Never rebuild a colored source from tokens.
                var start = first.Start;
                var end = last.End + 1;
                if (end < source.Length && source[end] == '\r') { end++; }
                if (end < source.Length && source[end] == '\n') { end++; }
                var length = end - start;
                if (start >= 0 && length >= 0 && start <= source.Length - length)
                {
                    codeSource = new(source.Substring(start, length),
                        CodeHighlightProfile.Resolve(fenceLanguage: (block as FencedCodeBlock)?.Info), start);
                }
            }
            AddSection(new(entry.Prefix + text, style)
            {
                Code = codeSource,
                Strikethrough = strikeProjection?.Spans ?? [],
                HeadingId = block is HeadingBlock ? block.GetAttributes().Id : null,
                HeadingLevel = block is HeadingBlock heading ? heading.Level : 0,
                Links = links.ToImmutable(),
                ExternalLinks = externalLinks,
                GuideLinks = guideLinks ?? [],
                GuideListPrefix = guide && block is ParagraphBlock { Parent: ListItemBlock } ? entry.Prefix : string.Empty,
                Image = block is ParagraphBlock { Inline.FirstChild: LinkInline { IsImage: true } image }
                    && FindAdmittedImage(image, images) is { } asset
                    ? new NativeImagePart(asset, ImageAlternativeText(image)) : null,
            });
        }
        return sections;
    }

    private static string InlineText(ContainerInline? root, InlineStrikethroughProjection? strikethrough = null,
        ImmutableArray<NativeDocumentLink>.Builder? links = null,
        List<NativeExternalDocumentLink>? externalLinks = null,
        Action<Inline, int, int>? captureFormatting = null,
        List<GuideLink>? guideLinks = null, int prefixLength = 0)
    {
        if (root is null) { return string.Empty; }
        var text = new BoundedNativeText();
        var linkStarts = new Dictionary<LinkInline, int>();
        var formattingStarts = new Dictionary<EmphasisInline, int>();
        var pending = new Stack<(Inline Node, bool Exit)>();
        pending.Push((root, false));
        while (pending.TryPop(out var entry))
        {
            if (entry.Exit)
            {
                var strikeExit = strikethrough?.Exit(entry.Node, text) == true;
                if (entry.Node is EmphasisInline emphasis && formattingStarts.Remove(emphasis, out var from))
                {
                    captureFormatting!(emphasis, from, text.Length - from);
                }
                if (strikeExit) { continue; }
            }
            if (entry.Exit && entry.Node is LinkInline link)
            {
                if (linkStarts.Remove(link, out var start) && link.Url is { } destination && destination.StartsWith('#'))
                {
                    links!.Add(new(text.ToString()[start..], destination));
                }
                CaptureExternalLink(link, link.Url, externalLinks);
                var labelEnd = text.Length;
                if (link.IsAutoLink) { text.Append(" (inert destination)"); }
                else
                {
                    text.Append(" (destination: ");
                    text.Append(link.Url);
                    text.Append(")");
                }
                guideLinks?.Add(new(prefixLength + start, prefixLength + labelEnd,
                    prefixLength + text.Length, link.Url ?? string.Empty));
                continue;
            }
            if (entry.Exit) { continue; }
            switch (entry.Node)
            {
                case LiteralInline literal: text.Append(literal.Content.ToString()); break;
                case HtmlInline html: text.Append(html.Tag); break;
                case HtmlEntityInline entity: text.Append(entity.Transcoded.ToString()); break;
                case CodeInline code:
                    var codeStart = text.Length;
                    text.Append(code.Content);
                    captureFormatting?.Invoke(code, codeStart, text.Length - codeStart);
                    break;
                case TaskList task: text.Append(task.Checked ? "Checked:" : "Unchecked:"); break;
                // A soft line break is source wrapping inside a paragraph and reads as a space; only a hard break starts a new line.
                case LineBreakInline lineBreak: text.Append(lineBreak.IsHard ? Environment.NewLine : " "); break;
                case LinkInline { IsImage: true } image: text.Append(ImageText(image)); break;
                case AutolinkInline autolink:
                    CaptureExternalLink(autolink, autolink.Url, externalLinks);
                    var autoStart = text.Length;
                    text.Append(autolink.Url);
                    text.Append(" (inert destination)");
                    guideLinks?.Add(new(prefixLength + autoStart, prefixLength + autoStart + autolink.Url.Length,
                        prefixLength + text.Length, autolink.Url));
                    break;
                case ContainerInline container:
                    var capture = captureFormatting is not null && container is EmphasisInline;
                    if (capture) { formattingStarts.Add((EmphasisInline)container, text.Length); }
                    if (container is LinkInline local && (guideLinks is not null
                        || links is not null && local.Url?.StartsWith('#') == true))
                    {
                        linkStarts.Add(local, text.Length);
                    }
                    if (strikethrough?.Enter(container, text) == true || container is LinkInline || capture)
                    { pending.Push((container, true)); }
                    for (var child = container.LastChild; child is not null; child = child.PreviousSibling)
                    {
                        pending.Push((child, false));
                    }
                    break;
                default: throw new InvalidOperationException("The validated native inline is unsupported.");
            }
        }
        return text.ToString();
    }

    private static void CaptureExternalLink(Inline node, string? destination, List<NativeExternalDocumentLink>? links)
    {
        if (links is null || destination is null || destination.StartsWith('#')
            || node.Span.Start < 0 || node.Span.End < node.Span.Start) { return; }
        links.Add(new(destination, node.Span.Start, node.Span.End - node.Span.Start + 1));
    }
}
