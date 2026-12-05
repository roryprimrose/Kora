namespace Kora.Core.Authorization.FileAccess;

/// <summary>Deliberate native folder selection starting at a host-chosen folder; the selection is not authority.</summary>
public interface IFileAccessFolderPicker
{
    /// <returns>The selected local folder path, or null when the user cancels.</returns>
    Task<string?> PickFolderAsync(FileAccessLocation start, CancellationToken cancellationToken);
}
