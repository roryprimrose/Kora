using System.Collections.Immutable;

namespace Kora.Core.Authorization.FileAccess;

/// <summary>
/// Host-resolved protected and broad locations. Protected locations are never grantable; broad scopes are Once only.
/// </summary>
public sealed class FileAccessLocations
{
    /// <param name="protectedRoots">Kora install, bundled content, private data and credential stores and registered source roots.</param>
    /// <param name="broadContainers">Folders broad by themselves or by containment, such as the user profile and Users roots.</param>
    /// <param name="broadSubtrees">Folders broad including all descendants, such as Windows, Program Files and other profiles.</param>
    public FileAccessLocations(IEnumerable<FileAccessLocation> protectedRoots,
        IEnumerable<FileAccessLocation> broadContainers, IEnumerable<FileAccessLocation> broadSubtrees)
    {
        ProtectedRoots = Require(protectedRoots);
        BroadContainers = Require(broadContainers);
        BroadSubtrees = Require(broadSubtrees);
        if (ProtectedRoots.IsEmpty)
        { throw new InvalidDataException("Kora's protected locations must be established before file access is evaluated."); }
    }

    public ImmutableArray<FileAccessLocation> ProtectedRoots { get; }
    public ImmutableArray<FileAccessLocation> BroadContainers { get; }
    public ImmutableArray<FileAccessLocation> BroadSubtrees { get; }

    public bool IsProtected(FileAccessLocation target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return ProtectedRoots.Any(root => root.Contains(target));
    }

    public bool IsBroad(FileAccessScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var location = scope.Location;
        return location.Path.IsDriveRoot
            || BroadSubtrees.Any(root => root.Contains(location))
            || BroadContainers.Any(root => root.IsSame(location))
            || scope.Coverage == FileAccessCoverage.Subtree
                && BroadContainers.Concat(BroadSubtrees).Any(location.Contains);
    }

    private static ImmutableArray<FileAccessLocation> Require(IEnumerable<FileAccessLocation> locations)
    {
        ArgumentNullException.ThrowIfNull(locations);
        var result = locations.ToImmutableArray();
        return result.Any(location => location is null)
            ? throw new InvalidDataException("A classified file-access location is missing.") : result;
    }
}
