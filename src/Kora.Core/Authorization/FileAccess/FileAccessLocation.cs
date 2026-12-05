namespace Kora.Core.Authorization.FileAccess;

/// <summary>
/// A volume-bound canonical location. Matching uses the volume identity and volume-relative components,
/// so a removable volume keeps its rules under another drive letter and a different volume never inherits them.
/// </summary>
public sealed record FileAccessLocation
{
    public FileAccessLocation(Guid volume, FileAccessPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (volume == Guid.Empty) { throw new InvalidDataException("A file-access location requires its volume identity."); }
        Volume = volume;
        Path = path;
    }

    public Guid Volume { get; }
    public FileAccessPath Path { get; }
    [System.Text.Json.Serialization.JsonIgnore]
    public FileAccessLocation? Parent => Path.Parent is { } parent ? new(Volume, parent) : null;

    public bool Contains(FileAccessLocation other) =>
        other is not null && Volume == other.Volume && Path.ContainsWithinVolume(other.Path);

    public bool IsSame(FileAccessLocation other) =>
        other is not null && Volume == other.Volume && Path.IsSameWithinVolume(other.Path);

    public FileAccessLocation Append(string component) => new(Volume, Path.Append(component));
}
