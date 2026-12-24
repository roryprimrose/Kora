using System.Security.Cryptography;
using System.Text.Json;

using Kora.Application.Mcp;
using Kora.Core.Authorization;
using Kora.Core.Customizations;

namespace Kora.Application.Configuration;

public sealed partial class McpServerConfigurationService
{
    public sealed record MatchingConfiguration(CustomizationScope Scope, bool LocalProcess, string? VerifiedServerId = null);

    // Older MCP grants identify a file revision, not a server ID. Never infer a server
    // from a name, a position in a multi-server file or the current connection.
    public async Task<MatchingConfiguration?> InspectMatchingConfigurationAsync(
        ExactOperationBinding binding, Func<bool> admitted, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(admitted);
        if (binding.SourcePartition is not "mcp" || binding.Target is not { Kind: PermissionGrantArtifactKind.McpServer,
            Scope: CustomizationScope.User or CustomizationScope.Kora }
            || !admitted()) { return null; }

        var scope = binding.Target.Scope.Value;
        var sources = SourceFiles;
        var owned = Path.GetFullPath(Path.Combine(paths.RoamingRoot, "Mcp", "mcp.json"));
        string? match = null;
        foreach (var path in sources)
        {
            token.ThrowIfCancellationRequested();
            if ((scope == CustomizationScope.Kora) != string.Equals(Path.GetFullPath(path), owned, StringComparison.OrdinalIgnoreCase)
                || !File.Exists(path)) { continue; }
            if (!admitted()) { return null; }
            var bytes = await ReadBoundedAsync(path, token);
            if (!Matches(bytes)) { continue; }
            if (match is not null) { return null; }
            match = path;
        }
        if (match is null || !admitted()) { return null; }
        var current = await ReadBoundedAsync(match, token);
        token.ThrowIfCancellationRequested();
        if (!Matches(current) || !sources.SequenceEqual(SourceFiles, StringComparer.OrdinalIgnoreCase)) { return null; }
        var servers = new List<McpServerConfigurationSummary>();
        LoadBytes(current, match, [], servers);
        if (servers.Count != 1 || !admitted()) { return null; }
        var server = servers[0];
        var source = new McpReviewSource(server.Name, match, binding.TrackedContentDigest);
        var digest = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(source)));
        var verified = string.Equals(binding.DeclaredResourceDigest, digest, StringComparison.Ordinal);
        return new(scope, server.Transport is "stdio", verified ? server.Id : null);

        bool Matches(byte[] bytes) => string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)),
            binding.TrackedContentDigest, StringComparison.Ordinal);
    }
}
