namespace Kora;

/// <summary>
/// Marks a workbench-hosted view that stays attached while hidden, so returning to it avoids restyling and
/// re-measuring its whole tree.
/// </summary>
/// <remarks>
/// Only implement this for views whose presentation authority follows their own <c>IsVisible</c> state and that do
/// not rely on visual-tree detachment to retire work or reviews.
/// </remarks>
internal interface IRetainedWorkbenchView;
