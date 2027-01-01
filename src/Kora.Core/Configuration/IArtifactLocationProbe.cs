namespace Kora.Core.Configuration;

public interface IArtifactLocationProbe
{
    ArtifactDirectorySettings Defaults { get; }
    string FixedPath(ArtifactSourceKind kind);
    bool IsAutomaticMcpFile(string path);
    void CheckFolder(ArtifactSourceKind kind, string path, CancellationToken token);
    byte[] ReadMcpFile(string path, CancellationToken token);
}
