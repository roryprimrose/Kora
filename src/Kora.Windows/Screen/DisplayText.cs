using System.Text;

namespace Kora.Windows.Screen;

/// <summary>Normalizes untrusted native text (window titles, file descriptions) before it leaves the seam.</summary>
internal static class DisplayText
{
    public const int MaximumTitleLength = 256;
    public const int MaximumNameLength = 128;

    public static string Clean(string? value, int maximum)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }
        var text = new StringBuilder(Math.Min(value.Length, maximum));
        foreach (var character in value)
        {
            if (!char.IsControl(character))
            {
                text.Append(character);
            }
        }
        var cleaned = text.ToString().Trim();
        if (cleaned.Length > maximum)
        {
            cleaned = cleaned[..maximum];
            if (char.IsHighSurrogate(cleaned[^1]))
            {
                cleaned = cleaned[..^1];
            }
            cleaned = cleaned.TrimEnd();
        }
        return cleaned;
    }
}
