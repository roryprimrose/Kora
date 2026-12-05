using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

using Kora.Core.Authorization.FileAccess;

namespace Kora.ScriptFileAccess;

/// <summary>
/// The native folder dialog for file-access scopes. It starts at the host-chosen folder; its result is only a
/// candidate that the host canonicalizes and validates, never authority by itself.
/// </summary>
internal sealed class FileAccessFolderPicker(Func<TopLevel?> owner) : IFileAccessFolderPicker
{
    public Task<string?> PickFolderAsync(FileAccessLocation start, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(start);
        return Dispatcher.UIThread.InvokeAsync(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var top = owner() ?? throw new InvalidOperationException("No Kora window is available to own the folder dialog.");
            if (!top.StorageProvider.CanPickFolder) { throw new InvalidOperationException("Native folder selection is unavailable."); }
            using var suggested = await top.StorageProvider.TryGetFolderFromPathAsync(start.Path.Value);
            var folders = await top.StorageProvider.OpenFolderPickerAsync(new()
            {
                Title = "Choose the folder this answer applies to", AllowMultiple = false, SuggestedStartLocation = suggested,
            });
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                return folders.Count == 1 ? folders[0].TryGetLocalPath() : null;
            }
            finally { foreach (var folder in folders) { folder.Dispose(); } }
        });
    }
}
