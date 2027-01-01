using Avalonia.Controls;
using Avalonia.Platform.Storage;

using Kora.Core.Configuration;

namespace Kora;

internal static class LocationFolderPicker
{
    internal delegate Task<(bool Opened, string? Selected)> Pick(
        TopLevel owner, string startPath, Func<bool> current, CancellationToken token);

    internal static async Task<(bool Opened, string? Selected)> PickAsync(
        TopLevel owner, string startPath, Func<bool> current, CancellationToken token)
    {
        var storage = owner.StorageProvider;
        using var suggested = storage.CanPickFolder ? await storage.TryGetFolderFromPathAsync(startPath) : null;
        EnsureCurrent(current, token);
        if (suggested is null) { return (false, null); }

        var folders = await storage.OpenFolderPickerAsync(new()
        {
            Title = "Choose a replacement folder",
            AllowMultiple = false,
            SuggestedStartLocation = suggested,
        });
        try
        {
            EnsureCurrent(current, token);
            if (folders.Count == 0) { return (true, null); }
            if (folders.Count != 1 || folders[0].TryGetLocalPath() is not { } proposed)
            { throw new ArtifactLocationException("The picker didn’t return a local folder. Choose Change to select a local folder."); }
            return (true, proposed);
        }
        finally
        {
            foreach (var folder in folders) { folder.Dispose(); }
        }
    }

    internal static void EnsureCurrent(Func<bool> current, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!current()) { throw new OperationCanceledException(token); }
    }
}
