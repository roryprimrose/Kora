using Avalonia.Controls;

using Kora.Core.Configuration;

namespace Kora;

internal sealed partial class CustomizationWindowController
{
    private async Task ReadLocationHealth(Func<bool> current, CancellationToken token)
    {
        if (window is not { LocationEditor: null, IsKnowledgeSourcesSelected: false } opened
            || !main.CanChangeArtifactDirectories || !current()) { return; }
        var kind = opened.LocationKind;
        try
        {
            var rows = await main.ReadArtifactLocationsAsync(kind, token);
            RequireCurrent(current, token);
            if (kind == opened.LocationKind && !opened.IsKnowledgeSourcesSelected) { opened.SetLocationRows(rows); }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            CustomizationFailed(logger, exception.GetType().Name);
            if (current() && kind == opened.LocationKind)
            {
                opened.SetLocationRows([]);
                opened.Status.Text = "Kora couldn’t check these locations. Open the cog beside User and choose Refresh.";
            }
        }
    }

    private async Task ManageLocations(CustomizationView opened, Func<bool> current, CancellationToken token)
    {
        if (opened.LocationEditor is not { } editor) { return; }
        var presentation = opened.CapturePresentation();
        bool SameEditor() => current() && presentation() && ReferenceEquals(editor, opened.LocationEditor)
            && opened.LocationKind == editor.Kind && !opened.IsKnowledgeSourcesSelected;
        RequireCurrent(SameEditor, token);
        editor.SetWorking(true);
        if (editor.PickingFolder)
        {
            var owner = TopLevel.GetTopLevel(editor)
                ?? throw new InvalidOperationException("No Kora window is available to own the folder picker.");
            await editor.PickReplacementFolderAsync(owner, locationFolderPicker ?? LocationFolderPicker.PickAsync, SameEditor, token);
            return;
        }
        if (editor.Browsing)
        {
            await editor.BrowseAsync(SameEditor, token);
            return;
        }
        var refresh = editor.LoadedList;
        if (editor.Change is { } change)
        {
            if (!main.CanChangeArtifactDirectories)
            { throw new ArtifactLocationException("Finish the current interaction before changing this list."); }
            await main.ChangeArtifactLocationAsync(editor.Kind, change, editor.Original, editor.Proposed, SameEditor, token);
            RequireCurrent(SameEditor, token);
        }
        var rows = await main.ReadArtifactLocationsAsync(editor.Kind, token);
        RequireCurrent(SameEditor, token);
        opened.SetLocationRows(rows);
        RenderSources();
        if (refresh && opened.ChoosingInstructionFolder)
        {
            var folders = await management.ListInstructionDestinations(SameEditor, token);
            RequireCurrent(SameEditor, token);
            opened.ShowInstructionFolders(folders, refreshing: true);
        }
        if (refresh) { liveInventoryPending = true; }
        editor.Present(rows);
    }

    private static void ReportLocationFailure(CustomizationView opened, Exception exception)
    {
        if (opened.LocationEditor is not { } editor) { return; }
        if (exception is ArtifactLocationException validation)
        {
            editor.Fail(validation.Message, invalid: true);
            return;
        }
        editor.Fail(editor.PickingFolder
            ? "Kora couldn’t open the folder picker. Check access to the current folder in Windows, then choose Change."
            : editor.Change is null
                ? "Kora couldn’t read the locations. Check access in Windows, then choose Refresh."
                : "Kora couldn’t confirm the change. Cancel the edit and choose Refresh to inspect the saved list before trying another change.");
    }
}
