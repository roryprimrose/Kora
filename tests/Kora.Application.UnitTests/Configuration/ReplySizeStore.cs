using Kora.Application.Configuration;

namespace Kora.Application.UnitTests.Configuration;

/// <summary>An in-memory preference store for reply-size callers.</summary>
internal sealed class ReplySizeStore : IPreferenceStore
{
    private readonly Dictionary<string, string> files = new(StringComparer.Ordinal);
    internal bool FailWrite { get; set; }
    public string? ReadText(string fileName) => files.GetValueOrDefault(fileName);
    public string[]? ReadLines(string fileName) => throw new NotSupportedException();
    public void WriteText(string fileName, string contents)
    {
        if (FailWrite) { throw new IOException("Synthetic preference write unavailable."); }
        files[fileName] = contents;
    }
    public void WriteLines(string fileName, IEnumerable<string> contents) => throw new NotSupportedException();
    public void Delete(string fileName) => throw new NotSupportedException();
}
