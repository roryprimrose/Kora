namespace Kora.Core.Voice;

/// <summary>Live playback exclusion for one capture generation, independent of profile qualification.</summary>
public interface IPlaybackDiscrimination
{
    /// <summary>The original capture generation; availability cannot transfer to another generation.</summary>
    long Generation { get; }

    /// <summary>Whether this capture still excludes the bound playback from wake and command PCM.</summary>
    bool IsAvailable { get; }

    /// <summary>Retires the generation on loss; subsequent recovery cannot renew it.</summary>
    event EventHandler? Lost;
}
