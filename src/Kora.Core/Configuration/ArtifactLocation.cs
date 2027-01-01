namespace Kora.Core.Configuration;

public sealed record ArtifactLocation(string Path, bool IsFixed, bool IsDefault, string? Problem);
