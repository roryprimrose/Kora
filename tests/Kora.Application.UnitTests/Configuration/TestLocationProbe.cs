using Kora.Core.Configuration;

namespace Kora.Application.UnitTests.Configuration;

internal sealed class TestLocationProbe(string root) : IArtifactLocationProbe
{
    public ArtifactDirectorySettings Defaults { get; } = ArtifactDirectorySettings.DefaultDirectories(
        root, Path.Combine(root, "editor"), Path.Combine(root, "user"));
    public string FixedPath(ArtifactSourceKind kind) => ArtifactDirectorySettings.FixedPath(root, kind);
    public string AutomaticFile => Path.Combine(root, "automatic.json");
    public bool IsAutomaticMcpFile(string path) => string.Equals(AutomaticFile, path, StringComparison.OrdinalIgnoreCase);
    internal Dictionary<string, Exception> Errors { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<string, string> Contents { get; } = new(StringComparer.OrdinalIgnoreCase);
    public void CheckFolder(ArtifactSourceKind kind, string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Errors.TryGetValue(path, out var failure)) { throw failure; }
    }
    public byte[] ReadMcpFile(string path, CancellationToken token)
    {
        CheckFolder(ArtifactSourceKind.McpServerConfiguration, path, token);
        return Contents.TryGetValue(path, out var text) ? System.Text.Encoding.UTF8.GetBytes(text) : """{"servers":{}}"""u8.ToArray();
    }
}
