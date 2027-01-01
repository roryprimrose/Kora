using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Mcp;

namespace Kora.Application.Configuration;

public sealed partial class ArtifactDirectoryConfigurationService(
    IArtifactDirectoryPreferences preferences,
    ISecurityAuditLog auditLog,
    IArtifactLocationProbe? locationProbe = null)
{
    private readonly Lock gate = new();
    private ArtifactDirectorySettings settings = ArtifactDirectorySettings.Empty;
    internal sealed record DescriptorObservation(long Revision, bool Available);
    private DescriptorObservation descriptorObservation = new(0, true);
    internal DescriptorObservation ObservedDescriptorControl => Volatile.Read(ref descriptorObservation);

    public event EventHandler? Changed;

    public ArtifactDirectorySettings Load()
    {
        lock (gate)
        {
            settings = ReadCurrentCore();
            Changed?.Invoke(this, EventArgs.Empty);
            return settings;
        }
    }

    internal ArtifactDirectorySettings ReadCurrent()
    {
        lock (gate)
        {
            settings = ReadCurrentCore();
            return settings;
        }
    }

    public ArtifactDirectorySettings Add(ArtifactSourceKind kind, string path) =>
        Change(kind, path, add: true);

    public ArtifactDirectorySettings Remove(ArtifactSourceKind kind, string path) =>
        Change(kind, path, add: false);

    // Editing a source keeps its place in the list and saves once, so a rejected path never loses the original.
    public ArtifactDirectorySettings ReplacePath(ArtifactSourceKind kind, string originalPath, string path)
    {
        var normalized = Normalize(kind, path);
        RequireEditable(kind, originalPath);
        RequireEditable(kind, normalized);
        lock (gate)
        {
            settings = LocationSettings();
            var next = settings.GetPaths(kind).ToArray();
            var index = Array.FindIndex(next, item => string.Equals(item, originalPath, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                throw new ArtifactLocationException("That path is no longer in the list. Choose Cancel, then Refresh to see the current locations.");
            }
            if (string.Equals(next[index], normalized, StringComparison.Ordinal))
            {
                return settings;
            }
            if (next.Where((_, position) => position != index).Contains(normalized, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArtifactLocationException("That path is already in the list. Choose another location.");
            }
            next[index] = normalized;
            return Save(Replace(settings, kind, next));
        }
    }

    public ArtifactDirectorySettings SetMcpServerIncluded(string serverId, bool included)
        => SetMcpServerIncluded(serverId, included, SecurityAuditInitiator.LocalUser);

    public ArtifactDirectorySettings SetMcpServerIncluded(string serverId, bool included, SecurityAuditInitiator initiator)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serverId);
        lock (gate)
        {
            settings = ReadCurrentCore();
            if (!string.Equals(serverId, KoraMcpCatalog.ServerId, StringComparison.Ordinal)
                && settings.IncludedMcpServerIds.Contains(serverId, StringComparer.Ordinal) == included)
            {
                return settings;
            }
            return SetMcpCapabilities(serverId, included, settings.McpCapabilities,
                settings.McpCapabilities.Fingerprint(serverId), initiator);
        }
    }

    public ArtifactDirectorySettings SetMcpCategoryEnabled(string serverId, McpCapabilityCategory category, bool enabled)
    {
        lock (gate)
        {
            settings = ReadCurrentCore();
            return Save(WithCapabilities(settings.McpCapabilities.SetCategory(serverId, category, enabled)));
        }
    }

    public ArtifactDirectorySettings SetMcpItemEnabled(string serverId, McpCapabilityKind kind, string identity, bool enabled)
    {
        lock (gate)
        {
            settings = ReadCurrentCore();
            return Save(WithCapabilities(settings.McpCapabilities.SetItem(serverId, kind, identity, enabled)));
        }
    }

    private ArtifactDirectorySettings WithCapabilities(McpCapabilitySelection capabilities)
    {
        var included = settings.IncludedMcpServerIds.AsEnumerable();
        if (!settings.McpCapabilities.Categories.Any(category =>
                string.Equals(category.ServerId, KoraMcpCatalog.ServerId, StringComparison.Ordinal))
            && capabilities.Categories.Any(category =>
                string.Equals(category.ServerId, KoraMcpCatalog.ServerId, StringComparison.Ordinal))
            && !settings.IncludedMcpServerIds.Contains(KoraMcpCatalog.ServerId, StringComparer.Ordinal))
        { included = included.Append(KoraMcpCatalog.ServerId); }
        return new(settings.SkillDirectories, settings.InstructionDirectories, settings.PromptDirectories,
            settings.AgentDirectories, settings.McpConfigurationFiles, included.ToArray(),
            settings.UseDefaultDirectories, capabilities);
    }

    public ArtifactDirectorySettings SetMcpCapabilities(string serverId, bool included,
        McpCapabilitySelection proposed, string expectedFingerprint)
        => SetMcpCapabilities(serverId, included, proposed, expectedFingerprint, SecurityAuditInitiator.LocalUser);

    public ArtifactDirectorySettings SetMcpCapabilities(string serverId, bool included,
        McpCapabilitySelection proposed, string expectedFingerprint, SecurityAuditInitiator initiator)
    {
        ArgumentNullException.ThrowIfNull(proposed);
        lock (gate)
        {
            settings = ReadCurrentCore();
            if (!string.Equals(settings.McpCapabilities.Fingerprint(serverId), expectedFingerprint, StringComparison.Ordinal))
            { throw new InvalidOperationException("MCP capability preferences changed. Review a fresh inventory."); }
            var replacements = Enum.GetValues<McpCapabilityCategory>().Select(category =>
            {
                var item = proposed.Categories.SingleOrDefault(value => string.Equals(value.ServerId, serverId, StringComparison.Ordinal)
                    && value.Category == category) ?? new McpCategorySelection(serverId, category, true, []);
                var revision = settings.McpCapabilities.Categories.SingleOrDefault(current =>
                    string.Equals(current.ServerId, serverId, StringComparison.Ordinal) && current.Category == item.Category)?.Revision ?? 0;
                if (revision == long.MaxValue) { throw new InvalidOperationException("The MCP category revision is exhausted."); }
                return new McpCategorySelection(serverId, item.Category, item.Enabled, item.Items, revision + 1);
            });
            var selection = new McpCapabilitySelection(settings.McpCapabilities.Categories
                .Where(item => !string.Equals(item.ServerId, serverId, StringComparison.Ordinal))
                .Concat(replacements));
            var includedIds = settings.IncludedMcpServerIds.Where(id => !string.Equals(id, serverId, StringComparison.Ordinal));
            if (included) { includedIds = includedIds.Append(serverId); }
            return Save(new(settings.SkillDirectories, settings.InstructionDirectories, settings.PromptDirectories,
                settings.AgentDirectories, settings.McpConfigurationFiles, includedIds.ToArray(),
                settings.UseDefaultDirectories, selection), initiator);
        }
    }

    private static string Normalize(ArtifactSourceKind kind, string path) =>
        kind == ArtifactSourceKind.McpServerConfiguration
            ? LocalArtifactDirectoryPreferences.NormalizeFile(path)
            : LocalArtifactDirectoryPreferences.NormalizeDirectory(path);

    private ArtifactDirectorySettings Change(ArtifactSourceKind kind, string path, bool add)
    {
        var normalized = Normalize(kind, path);
        RequireEditable(kind, normalized);
        lock (gate)
        {
            settings = LocationSettings();
            var current = settings.GetPaths(kind);
            var next = add
                ? current.Append(normalized).ToArray()
                : current.Where(item => !string.Equals(item, normalized, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (add && current.Contains(normalized, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArtifactLocationException("That path is already in the list. Choose another location.");
            }
            if (add && current.Count >= (kind == ArtifactSourceKind.McpServerConfiguration || settings.UseDefaultDirectories
                ? ArtifactDirectorySettings.MaximumPathsPerKind : ArtifactDirectorySettings.MaximumConfiguredDirectoriesPerKind))
            { throw new ArtifactLocationException("The list is full. Remove an unused location before adding another."); }
            if (!add && next.Length == current.Count)
            {
                throw new ArtifactLocationException("That path is no longer in the list. Choose Cancel, then Refresh to see the current locations.");
            }
            return Save(Replace(settings, kind, next));
        }
    }

    private ArtifactDirectorySettings Save(ArtifactDirectorySettings proposed,
        SecurityAuditInitiator initiator = SecurityAuditInitiator.LocalUser)
    {
        Volatile.Write(ref descriptorObservation, new(checked(descriptorObservation.Revision + 1), false));
        var audit = new SecurityAuditEvent(
                Guid.NewGuid(),
                SecurityAuditCategory.ConfigurationWrite,
                "configuration.artifact-sources",
                SecurityAuditOutcome.Requested,
                initiator,
                "preferences.device-local");
        auditLog.Write(audit);
        try
        {
            preferences.Save(proposed);
            var readBack = preferences.Load();
            if (!Equivalent(proposed, readBack))
            {
                throw new InvalidDataException("Saved artifact source preferences did not match readback.");
            }

            settings = readBack;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or ArgumentException
            or NotSupportedException)
        {
            auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Failed,
                exception is IOException ? "io-error"
                : exception is UnauthorizedAccessException ? "access-denied"
                : "invalid-data"));
            throw;
        }
        auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Succeeded));
        Volatile.Write(ref descriptorObservation, new(descriptorObservation.Revision, true));
        Changed?.Invoke(this, EventArgs.Empty);
        return settings;
    }

    private ArtifactDirectorySettings ReadCurrentCore()
    {
        Volatile.Write(ref descriptorObservation, new(checked(descriptorObservation.Revision + 1), false));
        var current = preferences.Load();
        Volatile.Write(ref descriptorObservation, new(descriptorObservation.Revision, true));
        return current;
    }

    private static ArtifactDirectorySettings Replace(
        ArtifactDirectorySettings current,
        ArtifactSourceKind kind,
        IReadOnlyList<string> paths) => new(
        kind == ArtifactSourceKind.Skill ? paths : current.SkillDirectories,
        kind == ArtifactSourceKind.Instruction ? paths : current.InstructionDirectories,
        kind == ArtifactSourceKind.Prompt ? paths : current.PromptDirectories,
        kind == ArtifactSourceKind.Agent ? paths : current.AgentDirectories,
        kind == ArtifactSourceKind.McpServerConfiguration ? paths : current.McpConfigurationFiles,
        current.IncludedMcpServerIds, current.UseDefaultDirectories, current.McpCapabilities);

    private static bool Equivalent(ArtifactDirectorySettings left, ArtifactDirectorySettings right) =>
        left.UseDefaultDirectories == right.UseDefaultDirectories
        && Enum.GetValues<ArtifactSourceKind>().All(kind =>
            left.GetPaths(kind).SequenceEqual(right.GetPaths(kind), StringComparer.OrdinalIgnoreCase))
        && left.IncludedMcpServerIds.SequenceEqual(right.IncludedMcpServerIds, StringComparer.Ordinal)
        && left.McpCapabilities.Categories.Select(category => category.ServerId)
            .Concat(right.McpCapabilities.Categories.Select(category => category.ServerId))
            .All(serverId => string.Equals(left.McpCapabilities.Fingerprint(serverId),
                right.McpCapabilities.Fingerprint(serverId), StringComparison.Ordinal));
}
