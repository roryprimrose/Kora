namespace Kora.Windows.Coordination;

/// <summary>What startup proved about the previous assistant owner before replacing its dirty marker.</summary>
public enum PreviousOwnerRecovery
{
    /// <summary>The previous owner exited cleanly; nothing was recovered.</summary>
    None,

    /// <summary>The previous owner ended without a clean exit and its tracked external work had already finished.</summary>
    ExternalWorkStopped,

    /// <summary>The previous owner ended without a clean exit and its external work could not be confirmed stopped.</summary>
    ExternalWorkUnverified,
}
