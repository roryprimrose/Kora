using System.Globalization;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Kora.Controls;

/// <summary>The shared entry rules for whole-number fields: digits, with a leading minus sign only when negatives are allowed.</summary>
internal static class WholeNumberText
{
    public static string RangeMessage(long minimum, long maximum) =>
        string.Create(CultureInfo.CurrentCulture, $"Enter a whole number from {minimum} to {maximum}.");

    /// <summary>Whether text has a whole-number shape; empty and a lone minus sign are unfinished, not malformed.</summary>
    public static bool IsWellFormed(string? text, bool allowNegative)
    {
        if (string.IsNullOrEmpty(text)) { return true; }
        var digits = allowNegative ? SignLength(text) : 0;
        for (var index = digits; index < text.Length; index++)
        {
            if (!char.IsAsciiDigit(text[index])) { return false; }
        }
        return true;
    }

    public static bool TryParse(string? text, long minimum, long maximum, out int value)
    {
        value = 0;
        if (string.IsNullOrEmpty(text) || !IsWellFormed(text, minimum < 0)) { return false; }
        var sign = SignLength(text);
        var normalized = sign == 0 ? text : string.Concat("-", text.AsSpan(sign));
        return int.TryParse(normalized, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value)
            && value >= minimum && value <= maximum;
    }

    /// <summary>
    /// Rejects typed characters that cannot form a whole number and undoes any other change, such as a paste,
    /// that leaves the text malformed.
    /// </summary>
    public static void Restrict(TextBox box, Func<bool> allowNegative)
    {
        var accepted = box.Text;
        box.AddHandler(InputElement.TextInputEvent, (_, args) =>
        {
            if (args.Text is { Length: > 0 } typed && !IsWellFormed(Replace(box, typed), allowNegative()))
            {
                args.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        box.PropertyChanged += (_, args) =>
        {
            if (args.Property != TextBox.TextProperty) { return; }
            var text = args.NewValue as string;
            if (IsWellFormed(text, allowNegative()))
            {
                accepted = text;
                return;
            }
            var caret = CommonPrefixLength(accepted, text);
            box.Text = accepted;
            box.CaretIndex = Math.Min(caret, accepted?.Length ?? 0);
        };
    }

    private static int SignLength(string text)
    {
        var sign = NumberFormatInfo.CurrentInfo.NegativeSign;
        if (sign.Length > 0 && text.StartsWith(sign, StringComparison.Ordinal)) { return sign.Length; }
        return text.StartsWith('-') ? 1 : 0;
    }

    private static string Replace(TextBox box, string typed)
    {
        var text = box.Text ?? string.Empty;
        var start = Math.Clamp(Math.Min(box.SelectionStart, box.SelectionEnd), 0, text.Length);
        var end = Math.Clamp(Math.Max(box.SelectionStart, box.SelectionEnd), 0, text.Length);
        if (start == end) { start = end = Math.Clamp(box.CaretIndex, 0, text.Length); }
        return string.Concat(text.AsSpan(0, start), typed, text.AsSpan(end));
    }

    private static int CommonPrefixLength(string? left, string? right)
    {
        var length = Math.Min(left?.Length ?? 0, right?.Length ?? 0);
        var index = 0;
        while (index < length && left![index] == right![index]) { index++; }
        return index;
    }
}
