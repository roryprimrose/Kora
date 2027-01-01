using System.Security.Cryptography;
using System.Text;

using Kora.Core.Configuration;

namespace Kora.Application.Configuration;

public sealed partial class ArtifactDirectoryConfigurationService
{
    private HashSet<string>? observedDefaults;

    private IArtifactLocationProbe Probe => locationProbe
        ?? throw new ArtifactLocationException("This instance of Kora can't check locations. Open Customizations in the desktop app.");

    private static string ObservationKey(ArtifactSourceKind kind, string path) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{kind}\0{path.ToUpperInvariant()}")));

    // Evidence for warnings only. Neither an observation nor its absence changes the registered paths.
    private bool ObserveDefault(ArtifactSourceKind kind, string path, bool available)
    {
        lock (gate)
        {
            var history = preferences as IArtifactLocationHistory;
            observedDefaults ??= new(history?.LoadObservedDefaults() ?? [], StringComparer.Ordinal);
            var key = ObservationKey(kind, path);
            if (observedDefaults.Contains(key)) { return true; }
            if (!available) { return false; }
            var defaults = Probe.Defaults;
            var current = Enum.GetValues<ArtifactSourceKind>().SelectMany(source =>
                defaults.GetPaths(source).Prepend(Probe.FixedPath(source)).Select(item => ObservationKey(source, item)));
            var next = observedDefaults.Intersect(current, StringComparer.Ordinal).Append(key).ToArray();
            history?.SaveObservedDefaults(next);
            observedDefaults = new(next, StringComparer.Ordinal);
            return true;
        }
    }

    private ArtifactDirectorySettings LocationSettings()
    {
        var current = ReadCurrentCore();
        return locationProbe is null ? current : current.WithDefaults(locationProbe.Defaults);
    }

    private void RequireEditable(ArtifactSourceKind kind, string path)
    {
        if (locationProbe is null) { return; }
        if (string.Equals(locationProbe.FixedPath(kind), path, StringComparison.OrdinalIgnoreCase))
        { throw new ArtifactLocationException("Kora manages this location. Choose a different User location."); }
        if (kind == ArtifactSourceKind.McpServerConfiguration && locationProbe.IsAutomaticMcpFile(path))
        { throw new ArtifactLocationException("Kora finds this file automatically. Choose another JSON file."); }
    }

    internal IReadOnlyList<string> UserPaths(ArtifactDirectorySettings settings, ArtifactSourceKind kind)
    {
        if (locationProbe is null) { return settings.GetPaths(kind); }
        var fixedPath = locationProbe.FixedPath(kind);
        return settings.WithDefaults(locationProbe.Defaults).GetPaths(kind)
            .Where(path => !string.Equals(path, fixedPath, StringComparison.OrdinalIgnoreCase)
                && (kind != ArtifactSourceKind.McpServerConfiguration || !locationProbe.IsAutomaticMcpFile(path)))
            .ToArray();
    }

    internal IReadOnlyList<ArtifactLocation> ReadLocations(ArtifactSourceKind kind, CancellationToken token)
    {
        var fixedPath = Probe.FixedPath(kind);
        var defaults = Probe.Defaults.GetPaths(kind);
        // A health check is not a new configuration or descriptor observation.
        var paths = UserPaths(preferences.Load(), kind);
        var result = new List<ArtifactLocation>();
        foreach (var path in paths.Prepend(fixedPath))
        {
            token.ThrowIfCancellationRequested();
            var isFixed = string.Equals(fixedPath, path, StringComparison.OrdinalIgnoreCase);
            var isDefault = !isFixed && defaults.Contains(path, StringComparer.OrdinalIgnoreCase);
            var check = isFixed ? LocationCheck.Fixed : isDefault ? LocationCheck.Default : LocationCheck.User;
            var problem = Check(kind, path, check, token);
            result.Add(new(path, isFixed, isDefault, problem));
        }
        return result;
    }

    private enum LocationCheck { Candidate, User, Default, Fixed }

    private string? Check(ArtifactSourceKind kind, string path, LocationCheck check, CancellationToken token)
    {
        var file = kind == ArtifactSourceKind.McpServerConfiguration;
        var optional = check is LocationCheck.Fixed or LocationCheck.Default;
        var noun = file ? "file" : "folder";
        var impact = file ? "Kora can’t load MCP servers from this file" : "Kora can’t load items from this folder";
        string Recover(string detail) => check == LocationCheck.Candidate ? detail + "." : detail + ", then choose Refresh.";
        try
        {
            if (file)
            {
                var servers = new List<McpServerConfigurationSummary>();
                McpServerConfigurationService.LoadBytes(Probe.ReadMcpFile(path, token), path, [], servers);
                if (servers.Count > ArtifactDirectorySettings.MaximumIncludedMcpServers)
                { return Recover($"{impact} because it lists more than 128 servers. Reduce the list to 128 or fewer"); }
            }
            else { Probe.CheckFolder(kind, path, token); }
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            if (optional && !ObserveDefault(kind, path, false)) { return null; }
            return $"{impact} because it’s missing. " + (check switch
            {
                LocationCheck.Candidate => $"Enter the path of an existing {noun} or choose Browse.",
                LocationCheck.Fixed => $"Restore this {noun} and choose Refresh.",
                _ => $"Choose Change to select another {noun}, or restore this {noun} and choose Refresh.",
            });
        }
        catch (UnauthorizedAccessException)
        { return Recover($"{impact} because access was denied. Check access in Windows"); }
        catch (ArtifactLocationException exception) { return $"{impact}. {exception.Message}"; }
        catch (InvalidDataException) when (file)
        { return Recover($"{impact}. Check that it’s a supported local MCP JSON file up to 256 KB"); }
        catch (Exception exception) when (exception is InvalidDataException or IOException or ArgumentException or NotSupportedException)
        { return Recover($"{impact}. Check that it’s on a local drive, readable and not a link"); }
        token.ThrowIfCancellationRequested();
        if (optional) { ObserveDefault(kind, path, true); }
        return null;
    }

    internal void ValidateLocation(ArtifactSourceKind kind, string path, CancellationToken token)
    {
        string normalized;
        try
        {
            normalized = Normalize(kind, path);
            if (normalized.Length > 1024) { throw new ArtifactLocationException("Enter a path of up to 1,024 characters."); }
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ArtifactLocationException(kind == ArtifactSourceKind.McpServerConfiguration
                ? "Enter the full path to a local MCP JSON file, including the drive."
                : "Enter the full path to a local folder, including the drive.");
        }
        RequireEditable(kind, normalized);
        if (kind == ArtifactSourceKind.McpServerConfiguration
            && !string.Equals(Path.GetExtension(normalized), ".json", StringComparison.OrdinalIgnoreCase))
        { throw new ArtifactLocationException("Choose an MCP configuration file ending in .json."); }
        if (Check(kind, normalized, LocationCheck.Candidate, token) is { } problem)
        { throw new ArtifactLocationException(problem); }
        if (Probe.Defaults.GetPaths(kind).Contains(normalized, StringComparer.OrdinalIgnoreCase))
        { ObserveDefault(kind, normalized, true); }
    }

    internal ArtifactDirectorySettings RestoreDefaults(ArtifactSourceKind kind)
    {
        if (kind == ArtifactSourceKind.McpServerConfiguration)
        { throw new ArtifactLocationException("Kora finds standard MCP files automatically. Add another JSON file instead."); }
        lock (gate)
        {
            settings = LocationSettings();
            var current = settings.GetPaths(kind);
            var missing = Probe.Defaults.GetPaths(kind)
                .Where(path => !string.Equals(path, Probe.FixedPath(kind), StringComparison.OrdinalIgnoreCase))
                .Except(current, StringComparer.OrdinalIgnoreCase).ToArray();
            if (missing.Length == 0) { return settings; }
            if (current.Count + missing.Length > ArtifactDirectorySettings.MaximumConfiguredDirectoriesPerKind)
            { throw new ArtifactLocationException("There isn't room for all default folders. Remove unused locations before restoring them."); }
            return Save(Replace(settings, kind, [.. current, .. missing]));
        }
    }
}
