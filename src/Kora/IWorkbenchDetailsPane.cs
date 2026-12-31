namespace Kora;

/// <summary>
/// A hosted workbench view with a metadata-only Details pane that the caption panel button shows
/// and hides. Session Details doesn't use this: its caption button stays hide-only because
/// reopening private content must check access again through an exact link or command.
/// </summary>
internal interface IWorkbenchDetailsPane
{
    bool HasDetailsPane { get; }

    bool DetailsPaneVisible { get; }

    void SetDetailsPaneVisible(bool visible);

    event EventHandler? DetailsPaneChanged;
}
