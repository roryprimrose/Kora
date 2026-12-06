using Kora.Core.Skills;

namespace Kora.Windows.Skills.RuntimeSetup;

public sealed record BundledRuntimeInspection(
    BundledRuntimeInstallation? Installation, BundledRuntimeRegistration? Registration, bool InstallationInspected = true,
    BundledRuntimeRegistration? PendingRegistration = null)
{
    internal BundledRuntimeRegistration? EffectiveRegistration => PendingRegistration ?? Registration;
    public BundledRuntimePreparation Preparation => !InstallationInspected ? BundledRuntimePreparation.Uninspected : EffectiveRegistration is null
        ? Installation is null ? BundledRuntimePreparation.Missing : BundledRuntimePreparation.Unprepared
        : Installation is null ? BundledRuntimePreparation.Changed
        : !string.Equals(EffectiveRegistration.DeviceDigest, Installation.DeviceDigest, StringComparison.Ordinal) ? BundledRuntimePreparation.OtherDevice
        : !string.Equals(EffectiveRegistration.InventoryDigest, Installation.InventoryDigest, StringComparison.Ordinal) ? BundledRuntimePreparation.Changed
        : PendingRegistration is null && EffectiveRegistration.Confirmed ? BundledRuntimePreparation.Prepared : BundledRuntimePreparation.Unconfirmed;

    public string Description => Preparation switch
    {
        BundledRuntimePreparation.Prepared => "Prepared. Kora re-read this protected installation and it matches the one you reviewed. ",
        BundledRuntimePreparation.Uninspected => "Not checked. ",
        BundledRuntimePreparation.Missing => "Not found. Kora couldn't find a supported protected PowerShell 7 installation. ",
        BundledRuntimePreparation.Unprepared => "Not prepared. ",
        BundledRuntimePreparation.Unconfirmed => "Not confirmed. Kora couldn't confirm that the last setup finished. ",
        BundledRuntimePreparation.Changed => "Changed. The installation no longer matches the one you prepared. ",
        BundledRuntimePreparation.OtherDevice => "Prepared on another device. ",
        _ => throw new InvalidOperationException("Unknown runtime preparation state."),
    } + (Preparation == BundledRuntimePreparation.Prepared ? string.Empty
        : "To continue, choose a built-in skill setup action from the PowerShell actions menu in Settings > Readiness "
            + "and review the current installation before you approve. ")
        + BundledRuntimeQualification.Requirements;
}
