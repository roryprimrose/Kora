using Kora.Application.Documentation;
using Kora.Core.Tools;

namespace Kora;

// Offsets refer to the complete, bounded semantic section, including any list marker.
internal sealed record GuideLink(int Start, int LabelEnd, int End, string Destination)
{
    private const string SettingPrefix = "setting:";

    internal string? SettingId => Destination.StartsWith(SettingPrefix + "settings.", StringComparison.Ordinal)
        && SettingsNavigationTool.IsValidNamespace(Destination[SettingPrefix.Length..])
            ? Destination[SettingPrefix.Length..] : null;

    internal (UserDocumentationPage Page, string? Heading)? ResolvePage(
        UserDocumentationPage current, IReadOnlyList<UserDocumentationPage> pages)
    {
        var hash = Destination.IndexOf('#', StringComparison.Ordinal);
        var file = hash < 0 ? Destination : Destination[..hash];
        var heading = hash < 0 ? null : NativeDocumentInteraction.DecodeFragment(Destination[hash..]);
        if (hash >= 0 && heading is null) { return null; }
        if (hash == 0) { return (current, heading); }
        if (!file.EndsWith(".md", StringComparison.Ordinal)) { return null; }
        var id = file[..^3];
        if (id.Length == 0 || id.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) { return null; }
        var page = pages.SingleOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));
        return page is null ? null : (page, heading);
    }
}
