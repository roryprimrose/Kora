using Avalonia.Controls;

using Kora.Core.Configuration;
using Kora.Windows.Artifacts;

namespace Kora;

internal sealed partial class ContentLocationsView
{
    private const int PageSize = 32;
    private StackPanel? browser;
    private string? browsePath;
    private int page;
    internal bool Browsing { get; private set; }
    internal bool PickingFolder => folderChange is not null;

    internal async Task PickReplacementFolderAsync(TopLevel owner, LocationFolderPicker.Pick picker, Func<bool> current, CancellationToken token)
    {
        if (folderChange is not { } pending)
        { throw new InvalidOperationException("No folder change is awaiting selection."); }

        var (opened, selected) = await picker(owner, pending.Path, current, token);
        LocationFolderPicker.EnsureCurrent(current, token);
        folderChange = null;
        SetWorking(false);
        Message(null);
        if (!opened)
        {
            BeginEdit(pending.Trigger, pending.Panel, ArtifactLocationChange.Replace, pending.Path);
            Message("The picker couldn’t open at the current folder. Enter a replacement path or choose Browse.");
        }
        else if (selected is null) { pending.Trigger.Focus(); }
        else { BeginEdit(pending.Trigger, pending.Panel, ArtifactLocationChange.Replace, pending.Path, selected); }
    }

    private void BeginBrowse()
    {
        var path = Proposed;
        if (string.IsNullOrWhiteSpace(path)) { path = locations.Length == 0 ? null : locations[0].Path; }
        if (IsFile && string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
        { path = Path.GetDirectoryName(path); }
        Navigate(path);
    }

    private void Navigate(string? path, int start = 0)
    {
        browsePath = path;
        page = start;
        Browsing = true;
        request();
    }

    internal async Task BrowseAsync(Func<bool> current, CancellationToken token)
    {
        try
        {
            var result = await Task.Run(() => ReadPage(browsePath, page, IsFile, token), token);
            token.ThrowIfCancellationRequested();
            if (!current() || edit is null) { throw new OperationCanceledException(token); }
            SetWorking(false);
            Message(null);
            if (browser is null)
            {
                browser = new StackPanel { Spacing = 4 };
                edit.Children.Add(browser);
            }
            browser.Children.Clear();
            var folder = result.Folder;
            var heading = Label(folder ?? "Local drives");
            heading.Focusable = true;
            heading.IsTabStop = false;
            browser.Children.Add(heading);
            var commands = new WrapPanel { ItemSpacing = 6, LineSpacing = 4 };
            browser.Children.Add(commands);
            if (folder is not null)
            {
                commands.Children.Add(ActionButton("Up", () => Navigate(Path.GetDirectoryName(folder))));
                if (!IsFile) { commands.Children.Add(ActionButton("Use folder", () => Choose(folder))); }
            }
            if (page > 0) { commands.Children.Add(ActionButton("Previous", () => Navigate(folder, page - PageSize))); }
            if (result.Items.Count > PageSize) { commands.Children.Add(ActionButton("Next", () => Navigate(folder, page + PageSize))); }
            commands.Children.Add(ActionButton("Close browser", () => Choose(null)));
            if (result.Items.Count == 0)
            { browser.Children.Add(Label(IsFile ? "No folders or JSON files here." : "No subfolders here.")); }
            foreach (var (path, file) in result.Items.Take(PageSize))
            {
                var name = folder is null ? path : Path.GetFileName(path);
                var button = ActionButton(name, () =>
                {
                    if (file) { Choose(path); }
                    else { Navigate(path); }
                });
                button.Content = Label((file ? "File: " : "Folder: ") + name);
                browser.Children.Add(button);
            }
            heading.Focus();
            heading.BringIntoView();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new ArtifactLocationException("Kora couldn’t list this folder. Check access in Windows or enter a different local path.");
        }
        finally { Browsing = false; }
    }

    private void Choose(string? path)
    {
        if (path is not null) { input!.Text = path; }
        edit!.Children.Remove(browser!);
        browser = null;
        input!.Focus();
        input.BringIntoView();
    }

    private static (string? Folder, List<(string Path, bool File)> Items) ReadPage(
        string? start, int skip, bool files, CancellationToken token)
    {
        var folder = start;
        while (!string.IsNullOrEmpty(folder) && !WindowsCustomizationStore.IsLocalFolder(folder))
        {
            token.ThrowIfCancellationRequested();
            folder = Path.GetDirectoryName(folder);
        }
        if (string.IsNullOrEmpty(folder))
        {
            return (null, Directory.GetLogicalDrives().Where(WindowsCustomizationStore.IsLocalFolder)
                .Select(drive => (drive, false)).ToList());
        }
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var items = new List<(string, bool)>();
        foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
        {
            token.ThrowIfCancellationRequested();
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) { continue; }
            var file = entry is FileInfo;
            if (file && (!files || !string.Equals(entry.Extension, ".json", StringComparison.OrdinalIgnoreCase))) { continue; }
            if (skip-- > 0) { continue; }
            items.Add((entry.FullName, file));
            if (items.Count > PageSize) { break; }
        }
        return (folder, items);
    }
}
