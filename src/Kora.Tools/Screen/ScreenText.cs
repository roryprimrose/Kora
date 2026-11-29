using System.Text;

namespace Kora.Tools.Screen;

/// <summary>Bounds untrusted native text: control characters become spaces and surrogate pairs are never split.</summary>
internal static class ScreenText
{
    internal static string Bound(string value, int maximumLength)
    {
        var builder = new StringBuilder(Math.Min(value.Length, maximumLength));
        foreach (var rune in value.EnumerateRunes())
        {
            var printable = Rune.IsControl(rune) ? new Rune(' ') : rune;
            if (builder.Length + printable.Utf16SequenceLength > maximumLength) { break; }
            builder.Append(printable);
        }
        return builder.ToString();
    }
}
