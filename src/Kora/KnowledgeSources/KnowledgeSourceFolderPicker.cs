using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Kora.Core.Context;

namespace Kora.KnowledgeSources;

internal sealed class KnowledgeSourceFolderPicker(Window owner) : IUserFolderPicker
{
    public async Task<string?> SelectFolderAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!owner.StorageProvider.CanPickFolder)
        { throw new InvalidOperationException("Folder selection isn't available."); }
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new()
        {
            Title = "Choose a folder of text files", AllowMultiple = false,
        });
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (folders.Count == 0) { return null; }
            if (folders.Count != 1) { throw new InvalidDataException("Choose one folder."); }
            return folders[0].TryGetLocalPath()
                ?? throw new InvalidDataException("Choose a folder on a drive in this PC.");
        }
        finally { foreach (var folder in folders) { folder.Dispose(); } }
    }
}
