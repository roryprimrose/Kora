using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace Kora.Application.Documentation;

public sealed partial class EmbeddedUserDocumentationProvider : IUserDocumentationProvider
{
    private const string ResourcePrefix = "Kora.Docs.";
    private const string ResourceSuffix = ".md";
    private const string ImageResourcePrefix = "Kora.Docs.images.";
    private const string ImageResourceSuffix = ".png";
    private const string LightThemeImageSuffix = ".light.png";
    private const string ImageReferencePrefix = "images/";
    private const string StartPageId = "readme";

    private static readonly string[] PreferredOrder =
    [
        StartPageId,
        "getting-started",
        "voice-and-audio",
        "responses-and-calls",
        "settings",
        "settings-appearance-and-voice",
        "session-permission-levels",
        "commands",
        "commands-records-and-devices",
        "commands-window-tasks",
        "commands-settings-tasks",
        "commands-tasks",
        "tools-and-built-in-skills",
        "customizations",
        "instruction-editor",
        "conversation-instructions",
        "windows-and-tray",
        "sessions-window",
        "data-storage",
        "privacy-safety-and-logs",
        "skill-and-task-execution-design",
        "troubleshooting",
    ];

    private readonly Func<string[]> getResourceNames;
    private readonly Func<string, Stream?> openResource;
    private IReadOnlyList<UserDocumentationPage>? pages;
    private IReadOnlyDictionary<string, UserDocumentationImage>? images;

    public EmbeddedUserDocumentationProvider()
        : this(
            typeof(EmbeddedUserDocumentationProvider).Assembly.GetManifestResourceNames,
            typeof(EmbeddedUserDocumentationProvider).Assembly.GetManifestResourceStream)
    {
    }

    internal EmbeddedUserDocumentationProvider(
        Func<string[]> getResourceNames,
        Func<string, Stream?> openResource)
    {
        this.getResourceNames = getResourceNames;
        this.openResource = openResource;
    }

    public IReadOnlyList<UserDocumentationPage> GetPages() =>
        pages ??= LoadPages();

    public IReadOnlyDictionary<string, UserDocumentationImage> GetImages() =>
        images ??= LoadImages();

    public UserDocumentationPage GetStartPage() =>
        GetPages().FirstOrDefault(page => string.Equals(
            page.Id,
            StartPageId,
            StringComparison.Ordinal))
        ?? throw new InvalidOperationException(
            "The embedded documentation start page is unavailable.");

    private UserDocumentationPage[] LoadPages()
    {
        var order = PreferredOrder
            .Select((id, index) => new { id, index })
            .ToDictionary(item => item.id, item => item.index, StringComparer.Ordinal);
        var result = getResourceNames()
            .Where(name =>
                name.StartsWith(ResourcePrefix, StringComparison.Ordinal)
                && name.EndsWith(ResourceSuffix, StringComparison.Ordinal))
            .Select(LoadPage)
            .OrderBy(page => order.GetValueOrDefault(page.Id, int.MaxValue))
            .ThenBy(page => page.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        if (result.Length == 0)
        {
            throw new InvalidOperationException(
                "No embedded Kora documentation pages are available.");
        }

        return result;
    }

    private UserDocumentationPage LoadPage(string resourceName)
    {
        using var stream = openResource(resourceName)
            ?? throw new InvalidOperationException(
                $"The embedded documentation resource '{resourceName}' is unavailable.");
        using var reader = new StreamReader(stream);
        var markdown = reader.ReadToEnd();
        var id = resourceName[ResourcePrefix.Length..^ResourceSuffix.Length];
        var title = markdown
            .Split('\n')
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.StartsWith("# ", StringComparison.Ordinal))?[2..]
            .Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new InvalidDataException(
                $"The embedded documentation page '{id}' has no level-one heading.");
        }

        return new UserDocumentationPage(id, title, markdown);
    }

    private ImmutableDictionary<string, UserDocumentationImage> LoadImages()
    {
        var names = getResourceNames()
            .Where(name => name.StartsWith(ImageResourcePrefix, StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        var result = ImmutableDictionary.CreateBuilder<string, UserDocumentationImage>(StringComparer.Ordinal);
        foreach (var name in names.Order(StringComparer.Ordinal))
        {
            if (!name.EndsWith(ImageResourceSuffix, StringComparison.Ordinal))
            {
                throw InvalidImageName(name);
            }
            var isLightTheme = name.EndsWith(LightThemeImageSuffix, StringComparison.Ordinal);
            var suffixLength = (isLightTheme ? LightThemeImageSuffix : ImageResourceSuffix).Length;
            var stem = name.Length > ImageResourcePrefix.Length + suffixLength
                ? name[ImageResourcePrefix.Length..^suffixLength] : string.Empty;
            if (!ImageName().IsMatch(stem))
            {
                throw InvalidImageName(name);
            }
            var lightThemeName = ImageResourcePrefix + stem + LightThemeImageSuffix;
            if (isLightTheme)
            {
                if (!names.Contains(ImageResourcePrefix + stem + ImageResourceSuffix))
                {
                    throw new InvalidDataException(
                        $"The embedded documentation image resource '{name}' has no default-theme image.");
                }
                continue;
            }
            var reference = ImageReferencePrefix + stem + ImageResourceSuffix;
            result.Add(reference, new UserDocumentationImage(reference, ReadImage(name),
                names.Contains(lightThemeName) ? ReadImage(lightThemeName) : null));
        }

        return result.ToImmutable();
    }

    private byte[] ReadImage(string resourceName)
    {
        using var stream = openResource(resourceName)
            ?? throw new InvalidOperationException(
                $"The embedded documentation resource '{resourceName}' is unavailable.");
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = stream.Read(chunk)) > 0)
        {
            if (buffer.Length + read > UserDocumentationImage.MaximumBytes)
            {
                throw new InvalidDataException(
                    $"The embedded documentation image resource '{resourceName}' exceeds 256 KiB.");
            }
            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static InvalidDataException InvalidImageName(string resourceName) =>
        new($"The embedded documentation image resource '{resourceName}' must be a lowercase hyphenated .png name.");

    [GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*\z", RegexOptions.CultureInvariant, 100)]
    private static partial Regex ImageName();
}
