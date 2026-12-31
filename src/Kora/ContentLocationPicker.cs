using Avalonia.Controls;
using Avalonia.Platform.Storage;

using Kora.Application.ViewModels;

namespace Kora;

// The standard Windows pickers for content locations: they return only an existing folder or MCP file. Changing a
// location starts at its folder, or the nearest folder above it that still exists.
internal sealed class ContentLocationPicker(Control owner) : IContentLocationPicker
{
    public async Task<string?> SelectFolderAsync(string? current, CancellationToken cancellationToken)
    {
        var storage = Storage();
        using var start = await StartFolderAsync(storage, current);
        var folders = await storage.OpenFolderPickerAsync(new()
        {
            Title = "Choose a folder", AllowMultiple = false, SuggestedStartLocation = start,
        });
        try { return folders.Count == 0 ? null : LocalPath(folders[0]); }
        finally { foreach (var folder in folders) { folder.Dispose(); } }
    }

    public async Task<string?> SelectFileAsync(string? current, CancellationToken cancellationToken)
    {
        var storage = Storage();
        using var start = await StartFolderAsync(storage, current is null ? null : Path.GetDirectoryName(current));
        var files = await storage.OpenFilePickerAsync(new()
        {
            Title = "Choose an MCP configuration file",
            AllowMultiple = false,
            SuggestedStartLocation = start,
            FileTypeFilter = [new("MCP configuration (*.json)") { Patterns = ["*.json"] }],
        });
        try { return files.Count == 0 ? null : LocalPath(files[0]); }
        finally { foreach (var file in files) { file.Dispose(); } }
    }

    private static async Task<IStorageFolder?> StartFolderAsync(IStorageProvider storage, string? path)
    {
        for (var folder = path; !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
        {
            if (Directory.Exists(folder)) { return await storage.TryGetFolderFromPathAsync(folder); }
        }
        return null;
    }

    private IStorageProvider Storage() => TopLevel.GetTopLevel(owner)?.StorageProvider
        ?? throw new InvalidOperationException($"{AssistantNameDisplay.Current.Name} can't show the Windows picker right now. Try again.");

    private static string LocalPath(IStorageItem item) => item.TryGetLocalPath()
        ?? throw new InvalidDataException("Choose a location on this PC.");
}
