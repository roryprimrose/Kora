using System.Text;
using System.Text.Json;

using Kora.Core.Artifacts;
using Kora.Core.Configuration;
using Kora.Core.Dependencies;
using Kora.Core.Mcp;

namespace Kora.Application.Configuration;

public sealed class LocalArtifactDirectoryPreferences : IArtifactDirectoryPreferences, IArtifactLocationHistory
{
    private const string FileName = "artifact-directories.json";
    private const string ObservationsFile = "artifact-defaults-seen-v1.txt";
    private const int MaximumPreferenceBytes = 64 * 1024;
    private readonly IPreferenceStore store;
    private readonly ArtifactDirectorySettings? defaults;

    public LocalArtifactDirectoryPreferences(IApplicationDataPaths paths)
        : this(new LocalPreferenceStore(paths))
    {
    }

    internal LocalArtifactDirectoryPreferences(IPreferenceStore store, ArtifactDirectorySettings? defaults = null)
    {
        this.store = store;
        this.defaults = defaults;
    }

    IReadOnlyList<string> IArtifactLocationHistory.LoadObservedDefaults()
    {
        var text = store.ReadText(ObservationsFile, 4096);
        if (text is null) { return []; }
        try
        {
            var digests = text.Split('\n').Select(ArtifactDigest.Validate).ToArray();
            if (digests.Distinct(StringComparer.Ordinal).Count() != digests.Length)
            { throw new InvalidDataException("Duplicate default location observation."); }
            return digests;
        }
        catch (ArgumentException exception)
        { throw new InvalidDataException("Invalid default location observation.", exception); }
    }

    void IArtifactLocationHistory.SaveObservedDefaults(IReadOnlyList<string> digests) =>
        store.WriteText(ObservationsFile, string.Join('\n', digests));

    public ArtifactDirectorySettings Load()
    {
        var text = store.ReadText(FileName, MaximumPreferenceBytes);
        if (text is null)
        {
            return defaults ?? ArtifactDirectorySettings.Empty;
        }

        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 8 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Version", out var versionElement))
            { throw new InvalidDataException("The artifact directory preference version is missing."); }
            var version = versionElement.GetInt32();
            if (version is not (2 or 3 or 4))
            {
                throw new InvalidDataException("The artifact directory preference version is unavailable.");
            }
            string[] properties = ["Version", "Skills", "Instructions", "Prompts", "Agents",
                "McpConfigurationFiles", "IncludedMcpServerIds"];
            RequireProperties(root, version == 2 ? properties : version == 3
                ? [.. properties, "UseDefaultDirectories"]
                : [.. properties, "UseDefaultDirectories", "McpCapabilities"]);
            var useDefaults = version == 2 || root.GetProperty("UseDefaultDirectories").GetBoolean();
            var limit = useDefaults ? ArtifactDirectorySettings.MaximumPathsPerKind
                : ArtifactDirectorySettings.MaximumConfiguredDirectoriesPerKind;
            var settings = new ArtifactDirectorySettings(
                ReadDirectories(root, "Skills", limit),
                ReadDirectories(root, "Instructions", limit),
                ReadDirectories(root, "Prompts", limit),
                ReadDirectories(root, "Agents", limit),
                ReadFiles(root, "McpConfigurationFiles"),
                ReadIdentifiers(root, "IncludedMcpServerIds"), useDefaults,
                version == 4 ? ReadCapabilities(root.GetProperty("McpCapabilities")) : McpCapabilitySelection.Default);
            return defaults is null ? settings : settings.WithDefaults(defaults);
        }
        catch (Exception exception) when (exception is JsonException
            or InvalidOperationException
            or ArgumentException
            or NotSupportedException)
        {
            throw new InvalidDataException(
                "The saved artifact directory preferences are invalid. No additional artifact directories may be read.",
                exception);
        }
    }

    public void Save(ArtifactDirectorySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalized = new ArtifactDirectorySettings(
            Normalize(settings.SkillDirectories),
            Normalize(settings.InstructionDirectories),
            Normalize(settings.PromptDirectories),
            Normalize(settings.AgentDirectories),
            NormalizeFiles(settings.McpConfigurationFiles),
            settings.IncludedMcpServerIds, settings.UseDefaultDirectories, settings.McpCapabilities);
        var text = JsonSerializer.Serialize(new
        {
            Version = 4,
            normalized.UseDefaultDirectories,
            Skills = normalized.SkillDirectories,
            Instructions = normalized.InstructionDirectories,
            Prompts = normalized.PromptDirectories,
            Agents = normalized.AgentDirectories,
            McpConfigurationFiles = normalized.McpConfigurationFiles,
            IncludedMcpServerIds = normalized.IncludedMcpServerIds,
            McpCapabilities = normalized.McpCapabilities.Categories,
        });
        if (Encoding.UTF8.GetByteCount(text) > MaximumPreferenceBytes)
        {
            throw new InvalidDataException("The artifact directory preferences exceed the persisted byte limit.");
        }
        store.WriteText(FileName, text);
    }

    private static McpCapabilitySelection ReadCapabilities(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > McpCapabilitySelection.MaximumCategories)
        { throw new InvalidDataException("MCP capability categories must be a bounded array."); }
        return new(value.EnumerateArray().Select(category =>
        {
            if (category.ValueKind != JsonValueKind.Object)
            { throw new InvalidDataException("An MCP capability category must be an object."); }
            RequireProperties(category, "ServerId", "Category", "Enabled", "Items", "Revision");
            if (category.GetProperty("ServerId").ValueKind != JsonValueKind.String
                || category.GetProperty("Category").ValueKind != JsonValueKind.Number
                || !category.GetProperty("Category").TryGetInt32(out var kind)
                || category.GetProperty("Enabled").ValueKind is not (JsonValueKind.True or JsonValueKind.False)
                || category.GetProperty("Revision").ValueKind != JsonValueKind.Number
                || !category.GetProperty("Revision").TryGetInt64(out var revision) || revision < 0
                || category.GetProperty("Items") is not { ValueKind: JsonValueKind.Array } items
                || items.GetArrayLength() > McpCapabilitySelection.MaximumOverrides)
            { throw new InvalidDataException("The saved MCP capability category is invalid."); }
            return new McpCategorySelection(category.GetProperty("ServerId").GetString()!, (McpCapabilityCategory)kind,
                category.GetProperty("Enabled").GetBoolean(), items.EnumerateArray().Select(item =>
                {
                    if (item.ValueKind != JsonValueKind.Object)
                    { throw new InvalidDataException("An MCP capability override must be an object."); }
                    RequireProperties(item, "Key", "Enabled");
                    if (item.GetProperty("Key").ValueKind != JsonValueKind.String
                        || item.GetProperty("Enabled").ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    { throw new InvalidDataException("The saved MCP capability override is invalid."); }
                    return new McpItemSelection(item.GetProperty("Key").GetString()!, item.GetProperty("Enabled").GetBoolean());
                }), revision);
        }));
    }

    internal static string NormalizeDirectory(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        if (!Path.IsPathFullyQualified(directory))
        {
            throw new ArgumentException("Artifact directories must be absolute paths.", nameof(directory));
        }
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
    }

    internal static string NormalizeFile(string file)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        if (!Path.IsPathFullyQualified(file))
        {
            throw new ArgumentException("MCP configuration files must use absolute paths.", nameof(file));
        }
        return Path.GetFullPath(file);
    }

    private static string[] ReadDirectories(JsonElement root, string propertyName, int maximumPaths)
    {
        var value = root.GetProperty(propertyName);
        if (value.ValueKind != JsonValueKind.Array
            || value.GetArrayLength() > maximumPaths)
        {
            throw new InvalidDataException($"The {propertyName} artifact directories are not a bounded array.");
        }
        return Normalize(value.EnumerateArray()
            .Select(item => item.ValueKind == JsonValueKind.String
                ? item.GetString()!
                : throw new InvalidDataException($"A {propertyName} artifact directory is not a string.")));
    }

    private static string[] ReadFiles(JsonElement root, string propertyName)
    {
        var value = root.GetProperty(propertyName);
        if (value.ValueKind != JsonValueKind.Array
            || value.GetArrayLength() > ArtifactDirectorySettings.MaximumPathsPerKind)
        {
            throw new InvalidDataException("The MCP configuration files are not a bounded array.");
        }
        return NormalizeFiles(value.EnumerateArray()
            .Select(item => item.ValueKind == JsonValueKind.String
                ? item.GetString()!
                : throw new InvalidDataException("An MCP configuration file is not a string.")));
    }

    private static string[] ReadIdentifiers(JsonElement root, string propertyName)
    {
        var value = root.GetProperty(propertyName);
        if (value.ValueKind != JsonValueKind.Array
            || value.GetArrayLength() > ArtifactDirectorySettings.MaximumIncludedMcpServers + 1)
        {
            throw new InvalidDataException("The included MCP server identifiers are not a bounded array.");
        }
        return value.EnumerateArray()
            .Select(item => item.ValueKind == JsonValueKind.String
                ? item.GetString()!
                : throw new InvalidDataException("An included MCP server identifier is not a string."))
            .ToArray();
    }

    private static string[] Normalize(IEnumerable<string> directories)
    {
        var result = directories.Select(NormalizeDirectory).ToArray();
        if (result.Distinct(StringComparer.OrdinalIgnoreCase).Count() != result.Length)
        {
            throw new InvalidDataException("Artifact directories must be unique within each kind.");
        }
        return result;
    }

    private static string[] NormalizeFiles(IEnumerable<string> files)
    {
        var result = files.Select(NormalizeFile).ToArray();
        if (result.Distinct(StringComparer.OrdinalIgnoreCase).Count() != result.Length)
        {
            throw new InvalidDataException("MCP configuration files must be unique.");
        }
        return result;
    }

    private static void RequireProperties(JsonElement element, params string[] expected)
    {
        if (!element.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(expected.Order(StringComparer.Ordinal), StringComparer.Ordinal))
        {
            throw new InvalidDataException("The preference contains missing, duplicate or unknown properties.");
        }
    }
}
