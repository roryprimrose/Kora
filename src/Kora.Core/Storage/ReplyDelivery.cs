namespace Kora.Core.Storage;

/// <summary>Playback is not evidence of receipt.</summary>
public enum ReplyDelivery
{
    /// <summary>Speech was not requested.</summary>
    NotRequested,
    /// <summary>The requested output could not start.</summary>
    Suppressed,
    /// <summary>The host stopped playback.</summary>
    Interrupted,
    /// <summary>The host cannot confirm completion.</summary>
    Uncertain,
    /// <summary>The provider completed playback.</summary>
    Played,
}
