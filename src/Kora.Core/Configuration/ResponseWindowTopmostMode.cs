namespace Kora.Core.Configuration;

/// <summary>Specifies when the primary response window stays above other windows.</summary>
public enum ResponseWindowTopmostMode
{
    /// <summary>Never stays on top.</summary>
    Never,
    /// <summary>Stays on top only in compact mode.</summary>
    CompactOnly,
    /// <summary>Stays on top only in expanded mode.</summary>
    ExpandedOnly,
    /// <summary>Stays on top in both modes.</summary>
    Always,
}
