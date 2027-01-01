using Kora.Core.Configuration;
using Kora.Core.Customizations;
using Kora.Windows.Coordination;

namespace Kora.Windows.Artifacts;

public sealed partial class WindowsCustomizationStore : IArtifactLocationProbe
{
    public ArtifactDirectorySettings Defaults => ArtifactDirectorySettings.DefaultDirectories(paths.RoamingRoot, profileRoaming, profile);

    public string FixedPath(ArtifactSourceKind kind) => ArtifactDirectorySettings.FixedPath(paths.RoamingRoot, kind);

    public bool IsAutomaticMcpFile(string path) =>
        ArtifactDirectorySettings.AutomaticMcpFiles(profileRoaming).Contains(path, StringComparer.OrdinalIgnoreCase)
        || McpEditorProfileRoots(profileRoaming).Any(root =>
            string.Equals(Path.GetDirectoryName(Path.GetDirectoryName(path)), root, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Path.GetFileName(path), "mcp.json", StringComparison.OrdinalIgnoreCase));

    public static bool IsLocalFolder(string path)
    {
        try
        {
            CheckLocalFolder(path);
            return true;
        }
        catch (Exception exception) when (IsLocationFailure(exception)) { return false; }
    }

    private static bool IsLocationFailure(Exception exception) => exception is InvalidDataException
        or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static void CheckLocalFolder(string path)
    {
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\'
            || path.AsSpan(2).Contains(':') || !string.Equals(Path.GetFullPath(path), path, StringComparison.Ordinal)
            || new DriveInfo(path[..3]).DriveType != DriveType.Fixed)
        { throw new InvalidDataException("Choose a folder on a fixed local drive."); }
        var current = path[..3];
        foreach (var part in path[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries).Prepend(string.Empty))
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            { throw new InvalidDataException("Choose a local folder, not a file or a link."); }
        }
    }

    private void CheckDirectory(ArtifactSourceKind kind, string path)
    {
        if (!string.Equals(path, FixedPath(kind), StringComparison.OrdinalIgnoreCase)
            && DefinitionFolders.IsKoraData(path, paths, profileRoaming))
        { throw new ArtifactLocationException("Kora manages this location. Choose a location outside Kora's data folders."); }
        CheckLocalFolder(kind == ArtifactSourceKind.McpServerConfiguration ? Path.GetDirectoryName(path)! : path);
    }

    public byte[] ReadMcpFile(string path, CancellationToken token)
    {
        CheckDirectory(ArtifactSourceKind.McpServerConfiguration, path);
        using var parent = WindowsOwnedDefinitionFileAccess.PinDefinitionDirectory(Path.GetDirectoryName(path)!, false, token);
        return WindowsOwnedDefinitionFileAccess.ReadDefinitionFile(path, 256 * 1024, token)?.Bytes
            ?? throw new FileNotFoundException("The MCP configuration file is missing.");
    }

    public void CheckFolder(ArtifactSourceKind kind, string path, CancellationToken token)
    {
        CheckDirectory(kind, path);
        var sourceKind = kind switch
        {
            ArtifactSourceKind.Skill => CustomizationKind.Skill,
            ArtifactSourceKind.Instruction => CustomizationKind.Instruction,
            ArtifactSourceKind.Prompt => CustomizationKind.Prompt,
            ArtifactSourceKind.Agent => CustomizationKind.Agent,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var scope = string.Equals(path, FixedPath(kind), StringComparison.OrdinalIgnoreCase)
            ? CustomizationScope.Kora : CustomizationScope.User;
        if (IsProfilesRoot(sourceKind, path))
        {
            foreach (var directory in ProfileDirectories(path, token))
            {
                var prompts = Path.Combine(directory, "prompts");
                if (Directory.Exists(prompts)) { CheckRoot(new(prompts, sourceKind, scope)); }
            }
        }
        else { CheckRoot(new(path, sourceKind, scope)); }

        void CheckRoot(Root configured)
        {
            using var pinned = WindowsOwnedDefinitionFileAccess.PinDefinitionDirectory(configured.Path, false, token);
            if (!string.Equals(CoordinationNative.CanonicalPath(pinned.Handle), configured.Path, StringComparison.Ordinal))
            { throw new InvalidDataException("Choose the exact local folder."); }
            foreach (var (folder, refused) in Folders(configured, token))
            {
                if (refused) { throw new InvalidDataException(DefinitionFolders.RefusedLink); }
                _ = ListRoot(folder, token);
            }
        }
    }
}
