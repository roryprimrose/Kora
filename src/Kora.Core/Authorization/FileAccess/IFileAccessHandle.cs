namespace Kora.Core.Authorization.FileAccess;

/// <summary>An open platform handle owned by the host until released to the contained worker or disposed.</summary>
public interface IFileAccessHandle : IDisposable
{
    /// <summary>The volume-bound final location read from the opened handle itself.</summary>
    FileAccessLocation FinalLocation { get; }
}
