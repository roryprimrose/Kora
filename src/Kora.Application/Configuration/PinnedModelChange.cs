namespace Kora.Application.Configuration;

/// <summary>The outcome of one pin or unpin request; only Pinned and Unpinned change the saved list.</summary>
public enum PinnedModelChange
{
    Pinned,
    Unpinned,
    AlreadyPinned,
    NotPinned,
    /// <summary>The service already has the maximum number of pins.</summary>
    Full,
    /// <summary>The saved list is unreadable; it needs an explicit reset.</summary>
    Unreadable,
    /// <summary>The new list couldn't be saved; the saved list is unchanged.</summary>
    NotSaved,
}
