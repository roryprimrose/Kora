using System.Globalization;
using System.Text;

namespace Kora.Core.Context;

public static class LocalFileRetrievalPolicy
{
    public const string Version = "lexical-lines-v1";
    public const string MarkdownVersion = "markdown-structure-v2";
    public const int MaximumQueryCharacters = 256;
    public const int MaximumQueryUtf8Bytes = 512;
    public const int MaximumTerms = 32;
    public const int MaximumTermCharacters = 64;
    public const int MaximumChunkCharacters = 2048;
    public const int MaximumChunkLines = 128;
    public const int MaximumCitations = 8;
    public const int MaximumExcerptUtf8Bytes = 16 * 1024;
    public const int MaximumTermFrequency = 16;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static bool TryVersion(LocalFileRetrievalMode mode, out string version)
    {
        version = mode switch
        {
            LocalFileRetrievalMode.LexicalLines => Version,
            LocalFileRetrievalMode.MarkdownStructure => MarkdownVersion,
            _ => "unsupported",
        };
        return mode is LocalFileRetrievalMode.LexicalLines or LocalFileRetrievalMode.MarkdownStructure;
    }

    internal static bool IsMarkdown(string canonicalPath)
    {
        LocalFilePolicy.ValidatePath(canonicalPath);
        return canonicalPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
            || canonicalPath.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase);
    }

    public static bool TryQuery(string query, out IReadOnlySet<string> terms)
    {
        terms = new HashSet<string>(StringComparer.Ordinal);
        if (!IsBoundedQuery(query)) { return false; }
        var unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (var token in Tokens(query, CancellationToken.None))
        {
            if (token.Length == 0) { return false; }
            unique.Add(token);
            if (unique.Count > MaximumTerms) { return false; }
        }
        terms = unique;
        return unique.Count != 0;
    }

    internal static bool IsBoundedQuery(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Length is 0 or > MaximumQueryCharacters) { return false; }
        try { return Utf8.GetByteCount(query) <= MaximumQueryUtf8Bytes; }
        catch (EncoderFallbackException) { return false; }
    }

    // Oversized source words are skipped whole, never indexed as a matching prefix/suffix.
    internal static IEnumerable<string> Tokens(string text, CancellationToken token)
        => TokenSpans(text, token).Select(word => word.Value);

    internal readonly record struct LexicalToken(string Value, int Start, int Length);

    internal static IEnumerable<LexicalToken> TokenSpans(string text, CancellationToken token)
    {
        var word = new StringBuilder(MaximumTermCharacters);
        var oversize = false;
        var offset = 0;
        var start = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            token.ThrowIfCancellationRequested();
            var category = Rune.GetUnicodeCategory(rune);
            var continuation = Rune.IsLetterOrDigit(rune)
                || ((word.Length != 0 || oversize) && category is UnicodeCategory.NonSpacingMark
                    or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark);
            if (continuation)
            {
                if (word.Length == 0 && !oversize) { start = offset; }
                if (!oversize && word.Length + rune.Utf16SequenceLength <= MaximumTermCharacters) { word.Append(rune); }
                else { oversize = true; }
            }
            else if (word.Length != 0 || oversize)
            {
                yield return new(oversize ? string.Empty : word.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant(),
                    start, offset - start);
                word.Clear();
                oversize = false;
            }
            offset += rune.Utf16SequenceLength;
        }
        if (word.Length != 0 || oversize)
        {
            yield return new(oversize ? string.Empty : word.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant(),
                start, offset - start);
        }
    }
}