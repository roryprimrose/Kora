namespace Kora.Core.Hosting;

public enum RequestOrigin
{
    LocalUi,
    ActivatedVoice,
    HostSystem,
    /// <summary>A claimed automation, never fresh interactive input.</summary>
    Scheduled,
}
