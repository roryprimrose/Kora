namespace Kora.Core.Tools;

public enum CapabilityEffect
{
    ReadOnlyObservation,
    BoundedNetworkRead,
    HostInstallerLaunch,
    NativePresentation,
    SensitiveLocalRead,
    /// <summary>Runs a script only after the user reviews it; each program and website is asked separately.</summary>
    ReviewedScriptRun,
}
