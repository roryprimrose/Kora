using Avalonia.Controls;
using Avalonia.Platform.Storage;

using Kora.Core.Context;

namespace Kora;

// The standard Windows pickers for content locations: they return only an existing folder or MCP file.
internal sealed class ContentLocationPicker(Control owner) : IUserFolderPicker, IUserFilePicker
{
    public async Task<string?> SelectFolderAsync(CancellationToken cancellationToken)
    {
        var folders = await Storage().OpenFolderPickerAsync(new() { Title = "Choose a folder", AllowMultiple = false });
        try { return folders.Count == 0 ? null : LocalPath(folders[0]); }
        finally { foreach (var folder in folders) { folder.Dispose(); } }
    }

    public async Task<string?> SelectAsync(CancellationToken cancellationToken)
    {
        var files = await Storage().OpenFilePickerAsync(new()
        {
            Title = "Choose an MCP configuration file",
            AllowMultiple = false,
            FileTypeFilter = [new("MCP configuration (*.json)") { Patterns = ["*.json"] }],
        });
        try { return files.Count == 0 ? null : LocalPath(files[0]); }
        finally { foreach (var file in files) { file.Dispose(); } }
    }

    private IStorageProvider Storage() => TopLevel.GetTopLevel(owner)?.StorageProvider
        ?? throw new InvalidOperationException($"{AssistantNameDisplay.Current.Name} can't show the Windows picker right now. Try again.");

    private static string LocalPath(IStorageItem item) => item.TryGetLocalPath()
        ?? throw new InvalidDataException("Choose a location on this PC.");
}
