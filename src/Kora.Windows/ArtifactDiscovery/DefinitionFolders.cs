using System.Security.AccessControl;
using System.Security.Principal;

using Kora.Core.Dependencies;

namespace Kora.Windows.Artifacts;

// Customization folders are searched a few levels deep. A folder link is followed to its final real folder, so
// readers pin and verify the real path and never pass through the link itself. The real folder must be on a fixed
// local drive, outside protected system folders and owned by a trusted profile owner.
internal static class DefinitionFolders
{
    internal const int MaximumDepth = 3;
    internal const string RefusedLink =
        "Kora doesn't follow this folder link because it points to a removable, system or another account's folder.";

    internal static bool IsLink(string directory) =>
        (File.GetAttributes(directory) & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint;

    internal static bool Inside(string path, string root) =>
        string.Equals(path, root, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(Path.TrimEndingDirectorySeparator(root) + '\\', StringComparison.OrdinalIgnoreCase);

    internal static bool IsKoraData(string path, IApplicationDataPaths paths, string roaming) =>
        Inside(path, paths.RoamingRoot) || Inside(path, paths.LocalRoot) && !Inside(path, roaming)
        || Inside(path, Path.Combine(roaming, "Kora"));

    // Returns the folder to search: the folder itself, or a link's admitted real folder; null when a link is refused.
    internal static string? Real(string directory)
    {
        try
        {
            if (!IsLink(directory)) { return directory; }
            if (Directory.ResolveLinkTarget(directory, returnFinalTarget: true) is not DirectoryInfo { Exists: true } target
                || IsLink(target.FullName))
            { return null; }
            var real = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target.FullName));
            using var identity = WindowsIdentity.GetCurrent();
            return new DriveInfo(real).DriveType == DriveType.Fixed && !WindowsOwnedDefinitionFileAccess.Protected(real)
                && ProfileFileOwner.IsTrusted(
                    target.GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier,
                    identity.User)
                ? real : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        { return null; }
    }

    internal static bool IsSkipped(string directory) =>
        Path.GetFileName(directory) is ".git" or "node_modules";
}
