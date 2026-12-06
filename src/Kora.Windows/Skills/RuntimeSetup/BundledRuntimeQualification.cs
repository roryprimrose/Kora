namespace Kora.Windows.Skills.RuntimeSetup;

internal static class BundledRuntimeQualification
{
    internal const string Requirements =
        "Built-in skills can't run PowerShell scripts yet. Kora still needs to confirm that it can block network and file access "
        + "and record which script tried it, that only registered modules and child processes can run, that each script's effects "
        + "on Windows are checked, and that Kora is installed in a protected location on a confirmed version of Windows. "
        + "Each script will also need prepared PowerShell, permission for its package and your confirmation before it runs. "
        + "Preparing PowerShell doesn't complete these checks, and setup didn't run any scripts.";

    // Release-owned admissions only. User preferences, artifact text and setup observations cannot populate this set.
    private static readonly IReadOnlyList<Admission> Admissions = Array.Empty<Admission>();

    internal static BundledWorkerProfile? Resolve(BundledRuntimeInspection inspection) =>
        inspection.Preparation == BundledRuntimePreparation.Prepared && inspection.Installation is { } installed
            ? Admissions.SingleOrDefault(admission => string.Equals(admission.InventoryDigest, installed.InventoryDigest, StringComparison.Ordinal)
                && string.Equals(admission.DeviceDigest, installed.DeviceDigest, StringComparison.Ordinal))?.Profile
            : null;

    private sealed record Admission(string InventoryDigest, string DeviceDigest, BundledWorkerProfile Profile);
}
