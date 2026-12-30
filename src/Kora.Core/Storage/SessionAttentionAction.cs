namespace Kora.Core.Storage;

/// <summary>Explicit choices on an exact current item.</summary>
public enum SessionAttentionAction
{
    /// <summary>Read once without acknowledging.</summary>
    Listen,
    /// <summary>Mark a retained answer reviewed.</summary>
    Review,
    /// <summary>Dismiss only this notice.</summary>
    Dismiss,
    /// <summary>Hide the notice for fifteen minutes.</summary>
    Snooze,
}
