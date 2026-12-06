using System.Buffers;
using System.Globalization;
using System.Text;

namespace Kora.Core.Hosting;

/// <summary>User content only; never an authority key or diagnostic label.</summary>
public sealed record SessionName
{
    /// <summary>Shown for a session without a name, and given to sessions created for a new request.</summary>
    public const string Default = "New session";
    public const int MaximumScalars = 120;
    public const int MaximumUtf8Bytes = 480;
    public const int MaximumDerivedScalars = 60;
    private readonly int scalarCount;

    public SessionName(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (string.IsNullOrWhiteSpace(value) || !string.Equals(value, value.Trim(), StringComparison.Ordinal))
        {
            throw new InvalidDataException("A session name must be nonblank with no surrounding whitespace.");
        }
        var remaining = value.AsSpan();
        var scalars = 0;
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) != OperationStatus.Done
                || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
                    or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                throw new InvalidDataException("A session name must contain valid single-line Unicode without control or format characters.");
            }
            scalars++;
            remaining = remaining[consumed..];
        }
        if (Encoding.UTF8.GetByteCount(value) > MaximumUtf8Bytes || scalars > MaximumScalars
            || !value.IsNormalized(NormalizationForm.FormC))
        {
            throw new InvalidDataException("A session name must be NFC Unicode within 120 scalars and 480 UTF-8 bytes.");
        }
        Value = value;
        scalarCount = scalars;
    }

    public string Value { get; }

    public int GetScalarCount() => scalarCount;

    /// <summary>
    /// Host-normalized title from untrusted text such as a request body or model proposal: the first nonblank line,
    /// with whitespace, control and format characters collapsed, bounded to <see cref="MaximumDerivedScalars"/>.
    /// </summary>
    /// <returns>Null when no presentable text remains.</returns>
    public static SessionName? Derive(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var words = new StringBuilder();
        var separated = false;
        foreach (var rune in text.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (rune.Value is '\r' or '\n' || category is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                if (words.Length > 0) { break; }
            }
            else if (Rune.IsWhiteSpace(rune) || rune == Rune.ReplacementChar
                || category is UnicodeCategory.Control or UnicodeCategory.Format)
            {
                separated = words.Length > 0;
            }
            else
            {
                if (separated) { words.Append(' '); separated = false; }
                words.Append(rune);
            }
        }
        if (words.Length == 0) { return null; }
        var runes = words.ToString().Normalize(NormalizationForm.FormC).EnumerateRunes().ToArray();
        var value = runes.Length <= MaximumDerivedScalars ? string.Concat(runes)
            : string.Concat(runes.Take(MaximumDerivedScalars - 1)).TrimEnd().Normalize(NormalizationForm.FormC) + "\u2026";
        return new SessionName(value);
    }
}
