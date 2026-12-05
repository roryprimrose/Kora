namespace Kora.Core.Authorization.FileAccess;

public sealed record FileAccessScope
{
    public FileAccessScope(FileAccessLocation location, FileAccessCoverage coverage)
    {
        ArgumentNullException.ThrowIfNull(location);
        if (!Enum.IsDefined(coverage)) { throw new InvalidDataException("The file-access coverage is invalid."); }
        Location = location;
        Coverage = coverage;
    }

    public FileAccessLocation Location { get; }
    public FileAccessCoverage Coverage { get; }

    public bool Covers(FileAccessLocation target) =>
        Coverage == FileAccessCoverage.Exact ? Location.IsSame(target) : Location.Contains(target);

    /// <summary>True when this scope covers nothing outside <paramref name="outer"/> and differs from it.</summary>
    public bool IsStrictlyWithin(FileAccessScope outer)
    {
        ArgumentNullException.ThrowIfNull(outer);
        return outer.Covers(Location) && (outer.Coverage == FileAccessCoverage.Subtree || Coverage == FileAccessCoverage.Exact)
            && !(Coverage == outer.Coverage && Location.IsSame(outer.Location));
    }
}
