using Kora.Application.Documentation;

namespace Kora.Application.UnitTests.Documentation;

// Large guides are split across pages to stay within the native reader limits.
// Content assertions target the whole guide family rather than an incidental page boundary.
internal static class DocumentationGuides
{
    private static readonly string[] CommandPages =
    [
        "commands", "commands-records-and-devices", "commands-window-tasks", "commands-settings-tasks",
        "commands-tasks",
    ];

    private static readonly string[] SettingsPages = ["settings", "settings-appearance-and-voice"];

    internal static string CommandGuide(this IReadOnlyList<UserDocumentationPage> pages) => Join(pages, CommandPages);

    internal static string SettingsGuide(this IReadOnlyList<UserDocumentationPage> pages) => Join(pages, SettingsPages);

    private static string Join(IReadOnlyList<UserDocumentationPage> pages, string[] ids) =>
        string.Join("\n\n", ids.Select(id => pages.Single(page => string.Equals(page.Id, id, StringComparison.Ordinal)).Markdown));
}
