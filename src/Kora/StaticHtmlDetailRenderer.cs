using System.Diagnostics;
using System.Net;
using System.Text;

using Kora.Core.Presentation;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class StaticHtmlDetailRenderer(
    ILogger<StaticHtmlDetailRenderer> logger, bool available = true, string profile = StaticHtmlProfile.Name,
    bool richClipboardQualified = false)
{
    private static readonly ActivitySource ActivitySource =
        new("Kora.Desktop", typeof(StaticHtmlDetailRenderer).Assembly.GetName().Version!.ToString());

    internal NativeDocumentResult Render(AdmittedDetailContent content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        using var activity = ActivitySource.StartActivity("presentation.static-html.render");
        activity?.SetStatus(ActivityStatusCode.Error);
        activity?.SetTag("kora.item.id", content.Reference.ItemId.Value);
        activity?.SetTag("kora.item.revision", content.Reference.Revision);
        activity?.SetTag("kora.presentation.profile", StaticHtmlProfile.Name);
        if (content.SessionSource is { } session)
        {
            activity?.SetTag("kora.session.id", session.SessionId.Value);
            activity?.SetTag("kora.request.id", session.RequestId.Value);
            activity?.SetTag("kora.task.id", session.TaskId.Value);
        }
        else if (content.HistorySession is { } historySession)
        {
            activity?.SetTag("kora.session.id", historySession.Value);
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (content.Kind != DetailContentKind.StaticHtml)
        {
            throw new InvalidDataException("Only explicitly admitted static HTML can enter this renderer.");
        }
        if (!string.Equals(profile, StaticHtmlProfile.Name, StringComparison.Ordinal))
        {
            return Fallback(content, "UnknownProfile",
                "Static HTML profile unknown; exact whole-source fallback. Nothing was rendered or truncated.");
        }
        if (!available)
        {
            return Fallback(content, "Unavailable",
                "static-html-v1 rendering is unavailable. Use Original text to read the complete original text; nothing was rendered or truncated.");
        }
        var document = StaticHtmlParser.Parse(content.Source, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (document.IsFallback)
        {
            return Fallback(content, document.Failure.ToString(),
                $"static-html-v1 rejected ({document.Failure}); the complete unchanged source is shown instead. Nothing was stripped or truncated.",
                document);
        }
        var clipboardHtml = richClipboardQualified ? ClipboardHtml(document, cancellationToken) : null;
        cancellationToken.ThrowIfCancellationRequested();
        activity?.SetStatus(ActivityStatusCode.Ok);
        return new(content.Source, document.SemanticText,
            "Rendered the strict static-html-v1 text fragment. No attributes, resources, active controls or document styling are used. The source stays exact and is not treated as permission to act."
                + (richClipboardQualified ? string.Empty : " Rich clipboard formatting is unavailable; permitted copy uses plain text."),
            false, [], document.BlockCount, document.NodeCount, document.Depth, document,
            ClipboardHtml: clipboardHtml);
    }

    private static string ClipboardHtml(StaticHtmlDocument document, CancellationToken cancellationToken)
    {
        var html = new StringBuilder();
        foreach (var section in document.Sections)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (section.Kind == StaticHtmlSectionKind.Divider)
            {
                html.Append("<hr>");
                continue;
            }
            var tag = section.Kind switch
            {
                StaticHtmlSectionKind.Heading1 => "h1",
                StaticHtmlSectionKind.Heading2 => "h2",
                StaticHtmlSectionKind.Heading3 => "h3",
                StaticHtmlSectionKind.Heading4 => "h4",
                StaticHtmlSectionKind.Heading5 => "h5",
                StaticHtmlSectionKind.Heading6 => "h6",
                StaticHtmlSectionKind.Code => "pre",
                StaticHtmlSectionKind.Quote => "blockquote",
                _ => "p",
            };
            html.Append('<').Append(tag).Append('>');
            html.Append(WebUtility.HtmlEncode(section.Text));
            html.Append("</").Append(tag).Append('>');
        }
        cancellationToken.ThrowIfCancellationRequested();
        return html.ToString();
    }

    private NativeDocumentResult Fallback(AdmittedDetailContent content, string reason, string status,
        StaticHtmlDocument? document = null)
    {
        RenderFallback(logger, reason, content.Reference.ItemId.Value, content.Reference.Revision, StaticHtmlProfile.Name);
        return new(content.Source, content.Source, status, true, [],
            document?.BlockCount ?? 0, document?.NodeCount ?? 0, document?.Depth ?? 0, document);
    }
}
