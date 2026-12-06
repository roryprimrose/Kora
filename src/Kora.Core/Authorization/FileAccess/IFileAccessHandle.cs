namespace Kora.Core.Authorization.FileAccess;

/// <summary>An open platform handle owned by the host until released to the contained worker or disposed.</summary>
public interface IFileAccessHandle : IDisposable
{
    /// <summary>The volume-bound final location read from the opened handle itself.</summary>
    FileAccessLocation FinalLocation { get; }
    /// <summary>The kind verified on this issued handle.</summary>
    FileAccessTargetKind TargetKind { get; }
    /// <summary>Whether this exact handle was created by its admitted write open.</summary>
    bool WasCreated { get; }

    /// <summary>Reads bounded bytes through this issued file handle.</summary>
    ValueTask<byte[]> ReadAsync(int maximumBytes, CancellationToken cancellationToken);
    /// <summary>Writes through this issued file handle, replacing or appending content.</summary>
    ValueTask WriteAsync(ReadOnlyMemory<byte> content, bool append, CancellationToken cancellationToken);
    /// <summary>Lists only this issued folder's direct children, without following their links.</summary>
    ValueTask<IReadOnlyList<(string Name, bool IsDirectory)>> ListAsync(CancellationToken cancellationToken);
    /// <summary>Marks this exact issued target for deletion.</summary>
    ValueTask DeleteAsync(CancellationToken cancellationToken);
    /// <summary>Renames this exact target into the other issued target's pinned parent.</summary>
    ValueTask MoveAsync(IFileAccessHandle destination, bool replace, CancellationToken cancellationToken);
}
