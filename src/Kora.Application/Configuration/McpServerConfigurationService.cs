using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Kora.Core.Configuration;
using Kora.Core.Dependencies;
using Kora.Core.Artifacts;
using Kora.Core.Mcp;
using Kora.Core.Tools;

namespace Kora.Application.Configuration;

public sealed partial class McpServerConfigurationService : IDisposable
{
    private const int MaximumConfigurationBytes = 256 * 1024;
    private const int MaximumServers = 128;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly IApplicationDataPaths paths;
    private readonly IArtifactDirectoryPreferences preferences;
    private readonly string profileRoamingRoot;
    private readonly IArtifactUsePolicy? usePolicy;
    private readonly McpCapabilityPreferences? capabilities;
    private readonly Lock sourceGate = new();
    private readonly Dictionary<string, SourceObservation> observedSources = new(StringComparer.Ordinal);
    private McpCapabilitySelection? observedCapabilities;
    private long nextSourceRevision;
    internal sealed record DescriptorObservation(long Revision, bool Available);
    private DescriptorObservation descriptorObservation = new(0, false);
    private bool disposed;

    public event EventHandler? Changed;
    internal long UseControlRevision => capabilities?.ServerUseRevision ?? usePolicy?.Revision ?? 0;

    public McpServerConfigurationService(
        IApplicationDataPaths paths,
        IArtifactDirectoryPreferences preferences, IArtifactUsePolicy? usePolicy = null,
        McpCapabilityPreferences? capabilities = null)
        : this(paths, preferences, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            usePolicy, capabilities)
    {
    }

    internal McpServerConfigurationService(
        IApplicationDataPaths paths,
        IArtifactDirectoryPreferences preferences,
        string profileRoamingRoot, IArtifactUsePolicy? usePolicy = null,
        McpCapabilityPreferences? capabilities = null)
    {
        this.paths = paths;
        this.preferences = preferences;
        this.profileRoamingRoot = profileRoamingRoot;
        this.usePolicy = usePolicy;
        this.capabilities = capabilities;
    }

    public IReadOnlyList<McpServerConfigurationSummary> LoadCapabilities() =>
        [new(Core.Mcp.KoraMcpCatalog.ServerId, "Kora", "in-process", "Built-in",
            capabilities?.IsServerEnabled(Core.Mcp.KoraMcpCatalog.ServerId) == true, IsBuiltIn: true), .. Load()];

    public IReadOnlyList<McpCapability> ReadBuiltInTools() =>
        KoraMcpCatalog.ToolIds.Select(DescribeBuiltInTool).ToArray();

    public McpCapabilitySelection ReadCapabilitySelection() => preferences.Load().McpCapabilities;

    public bool IsServerSelected(string serverId)
    {
        if (capabilities is not null) { return capabilities.IsServerSelected(serverId); }
        McpCapabilitySelection.ValidateServer(serverId);
        return McpCapabilityPreferences.IsIncluded(preferences.Load(), serverId);
    }

    private static McpCapability DescribeBuiltInTool(string id)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("name", id);
            writer.WriteString("description", ScreenTools.FindExact(id) is null
                ? "Host-owned assistant capability; enabling never supplies authority."
                : ScreenTools.Description(id) + " Enabling never supplies authority.");
            writer.WritePropertyName("inputSchema");
            if (KoraMcpCatalog.Descriptors.SingleOrDefault(tool => string.Equals(tool.Id, id, StringComparison.Ordinal)) is { } descriptor)
            { CapabilityInputSchema.Write(writer, descriptor, includeEmptyRequired: true, boundedOffset: true); }
            else { writer.WriteRawValue(ModelToolProtocol.AskUserInputSchema); }
            writer.WriteEndObject();
        }
        return new(McpCapabilityKind.Tool, id, id, Encoding.UTF8.GetString(stream.ToArray()),
            ReadOnlyCapabilityCatalog.FindExact(id) is not null ? null
                : "Requires a separately admitted assistant source or clarification context; not a standalone invocation.");
    }

    public void SetCapabilityEnabled(string serverId, string? toolId, bool enabled)
    {
        var controls = capabilities ?? throw new InvalidOperationException("MCP capability controls are unavailable.");
        if (!LoadCapabilities().Any(server => string.Equals(server.Id, serverId, StringComparison.Ordinal))
            || toolId is not null && string.Equals(serverId, Core.Mcp.KoraMcpCatalog.ServerId, StringComparison.Ordinal)
                && !Core.Mcp.KoraMcpCatalog.ToolIds.Contains(toolId, StringComparer.Ordinal))
        { throw new InvalidOperationException("The selected MCP capability is not registered."); }
        if (toolId is null) { controls.SetServerEnabled(serverId, enabled); }
        else { controls.SetToolEnabled(serverId, toolId, enabled); }
        NotifyChanged();
    }

    internal bool IsToolEnabled(string serverId, string toolId) =>
        capabilities?.IsToolEnabled(serverId, toolId) != false;

    internal string? CaptureCapabilityRevision(string serverId) => capabilities?.RevisionFor(serverId);

    internal ModelContextEnvelope RestrictTools(ModelContextEnvelope context) =>
        capabilities?.RestrictContext(context) ?? context;

    public IReadOnlyList<McpServerConfigurationSummary> Load()
    {
        lock (sourceGate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            Volatile.Write(ref descriptorObservation, new(checked(descriptorObservation.Revision + 1), false));
            try
            {
                var result = LoadCore();
                Volatile.Write(ref descriptorObservation, new(descriptorObservation.Revision, true));
                return result;
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
                or ArgumentException or NotSupportedException)
            {
                observedSources.Clear();
                observedCapabilities = null;
                throw;
            }
        }
    }

    internal long SourceControlRevision(string serverId)
    {
        lock (sourceGate)
        {
            return observedSources.TryGetValue(serverId, out var observation) ? observation.Revision : -1;
        }
    }

    private McpServerConfigurationSummary[] LoadCore()
    {
        var settings = preferences.Load();
        var sources = DefaultFiles()
            .Select(path => new Source(path, Required: false))
            .Concat(settings.McpConfigurationFiles.Select(path => new Source(path, Required: true)))
            .GroupBy(source => source.Path, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderByDescending(source => source.Required).First());
        var servers = new List<McpServerConfigurationSummary>();
        var candidates = new Dictionary<string, string>(StringComparer.Ordinal);
        Exception? firstFailure = null;
        foreach (var source in sources)
        {
            var parsed = new List<McpServerConfigurationSummary>();
            string digest;
            try
            {
                if (!source.Required && !File.Exists(source.Path)) { continue; }
                digest = LoadFile(source.Path, settings.IncludedMcpServerIds, parsed);
            }
            catch (Exception exception) when (source.Required && exception is IOException or UnauthorizedAccessException
                or InvalidDataException or ArgumentException or NotSupportedException)
            {
                // An unavailable additional file has its own location warning. Never publish a partial parse.
                firstFailure ??= exception;
                continue;
            }
            servers.AddRange(parsed);
            foreach (var server in parsed)
            {
                candidates.Add(server.Id, digest + (server.IsIncluded ? ":included" : ":excluded")
                    + settings.McpCapabilities.Fingerprint(server.Id));
            }
            if (servers.Count > MaximumServers)
            {
                throw new InvalidDataException($"MCP configuration exceeds the {MaximumServers}-server limit.");
            }
        }
        if (servers.Count == 0 && firstFailure is not null) { throw firstFailure; }
        var result = servers
            .Select(server => usePolicy?.IsDisabled(ArtifactUseIdentity.Mcp(server.Id)) == true
                || capabilities?.IsServerEnabled(server.Id) == false
                ? server with { IsIncluded = false } : server)
            .OrderBy(server => server.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(server => server.Source, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        foreach (var id in observedSources.Keys.Except(candidates.Keys, StringComparer.Ordinal).ToArray())
        {
            observedSources.Remove(id);
        }
        foreach (var (id, fingerprint) in candidates)
        {
            if (!observedSources.TryGetValue(id, out var previous)
                || !string.Equals(previous.Fingerprint, fingerprint, StringComparison.Ordinal))
            {
                observedSources[id] = new(fingerprint, ++nextSourceRevision);
            }
        }
        observedCapabilities = settings.McpCapabilities;
        return result;
    }

    public IReadOnlyList<string> SourceFiles
    {
        get
        {
            lock (sourceGate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                Volatile.Write(ref descriptorObservation, new(checked(descriptorObservation.Revision + 1), false));
                var settings = preferences.Load();
                var result = DefaultFiles()
                    .Concat(settings.McpConfigurationFiles)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                Volatile.Write(ref descriptorObservation, new(descriptorObservation.Revision, true));
                return result;
            }
        }
    }

    internal void NotifyChanged()
    {
        lock (sourceGate)
        { Volatile.Write(ref descriptorObservation, new(checked(descriptorObservation.Revision + 1), false)); }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal Func<bool>? CaptureDescriptorObservation()
    {
        var source = Volatile.Read(ref descriptorObservation);
        var control = capabilities?.ObservedDescriptorControl;
        if (!source.Available || control is null || !control.Available
            || !control.Use.Available || !control.Configuration.Available)
        { return null; }
        return () => ReferenceEquals(source, Volatile.Read(ref descriptorObservation))
            && control == capabilities!.ObservedDescriptorControl;
    }

    public void Dispose()
    {
        lock (sourceGate)
        {
            disposed = true;
            Volatile.Write(ref descriptorObservation, new(checked(descriptorObservation.Revision + 1), false));
        }
    }

    internal bool IsCapabilityEnabled(string serverId, McpCapabilityKind kind, string identity)
    {
        lock (sourceGate) { return RequireObservedCapabilities().IsEnabled(serverId, kind, identity); }
    }

    internal bool IsCapabilityExplicitlyDisabled(string serverId, McpCapabilityKind kind, string identity)
    {
        lock (sourceGate) { return RequireObservedCapabilities().IsExplicitlyDisabled(serverId, kind, identity); }
    }

    internal bool MayConsiderCategory(string serverId, McpCapabilityCategory category)
    {
        lock (sourceGate) { return RequireObservedCapabilities().MayConsider(serverId, category); }
    }

    private McpCapabilitySelection RequireObservedCapabilities() => observedCapabilities
        ?? throw new InvalidOperationException("MCP capability preferences require a successful current source observation.");

    private IEnumerable<string> DefaultFiles() => ArtifactDirectorySettings.AutomaticMcpFiles(profileRoamingRoot)
        .Prepend(ArtifactDirectorySettings.FixedPath(paths.RoamingRoot, ArtifactSourceKind.McpServerConfiguration));

    private static string LoadFile(
        string path,
        IReadOnlyList<string> includedServerIds,
        List<McpServerConfigurationSummary> servers)
    {
        var info = new FileInfo(path);
        if (info.Length is 0 or > MaximumConfigurationBytes)
        {
            throw new InvalidDataException($"MCP configuration file '{path}' is empty or exceeds its byte limit.");
        }
        var bytes = File.ReadAllBytes(path);
        LoadBytes(bytes, path, includedServerIds, servers);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    internal static void LoadBytes(byte[] bytes, string path, IReadOnlyList<string> includedServerIds,
        List<McpServerConfigurationSummary> servers)
    {
        if (bytes.Length is 0 or > MaximumConfigurationBytes)
        { throw new InvalidDataException("MCP configuration is empty or exceeds its byte limit."); }
        string text;
        try
        {
            text = Utf8.GetString(bytes);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException($"MCP configuration file '{path}' is not strict UTF-8.", exception);
        }
        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
                MaxDepth = 16,
            });
            var root = document.RootElement;
            ValidateUniqueNames(root);
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException($"MCP configuration file '{path}' must contain a JSON object.");
            }
            var hasServers = root.TryGetProperty("servers", out var vscodeServers);
            var hasMcpServers = root.TryGetProperty("mcpServers", out var desktopServers);
            if (hasServers == hasMcpServers)
            {
                throw new InvalidDataException(
                    $"MCP configuration file '{path}' must contain exactly one servers or mcpServers object.");
            }
            var configuredServers = hasServers ? vscodeServers : desktopServers;
            if (configuredServers.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException($"MCP configuration file '{path}' has an invalid server collection.");
            }
            foreach (var server in configuredServers.EnumerateObject())
            {
                if (server.Value.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidDataException($"MCP server '{server.Name}' in '{path}' must be an object.");
                }
                var hasCommand = server.Value.TryGetProperty("command", out var command)
                    && command.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(command.GetString());
                Uri? parsed = null;
                var hasUrl = server.Value.TryGetProperty("url", out var url)
                    && url.ValueKind == JsonValueKind.String
                    && Uri.TryCreate(url.GetString(), UriKind.Absolute, out parsed)
                    && parsed.Scheme is "http" or "https";
                if (hasCommand == hasUrl)
                {
                    throw new InvalidDataException(
                        $"MCP server '{server.Name}' in '{path}' must declare exactly one command or HTTP(S) URL.");
                }
                if (string.IsNullOrWhiteSpace(server.Name) || server.Name.Length > 128)
                {
                    throw new InvalidDataException($"MCP configuration file '{path}' contains an invalid server name.");
                }
                var id = CreateId(path, server.Name);
                servers.Add(new(
                    id,
                    server.Name,
                    hasCommand ? "stdio" : "http",
                    Path.GetFileName(path),
                    includedServerIds.Contains(id, StringComparer.Ordinal)) { IsHttps = parsed?.Scheme is "https" });
            }
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"MCP configuration file '{path}' is invalid JSON.", exception);
        }
    }

    public static string CreateId(string path, string name) =>
        ArtifactUseIdentity.McpServerId(path, name);

    private static void ValidateUniqueNames(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                { throw new InvalidDataException("Duplicate MCP configuration fields are not admitted."); }
                ValidateUniqueNames(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) { ValidateUniqueNames(item); }
        }
    }

    private sealed record Source(string Path, bool Required);
    private sealed record SourceObservation(string Fingerprint, long Revision);
}
