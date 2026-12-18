namespace Kora.Windows.Coordination;

internal sealed class InstanceExitRefusedException(InstanceExitRefusal reason)
    : InvalidOperationException(Describe(reason))
{
    internal InstanceExitRefusal Reason { get; } = reason;

    internal static string Describe(InstanceExitRefusal reason) => reason switch
    {
        InstanceExitRefusal.DifferentDeployment =>
            "The running Kora was started from a different folder or configuration. Run --exit from the checkout and configuration that started it, or exit Kora from its tray icon.",
        InstanceExitRefusal.NotReady =>
            "Kora is still starting or is already shutting down. Wait until its window has finished opening, then run --exit again.",
        InstanceExitRefusal.LifecycleBusy =>
            "Kora is already handling another exit, restart, setup or build switch. Wait for that to finish, then run --exit again.",
        InstanceExitRefusal.SessionIneligible =>
            "Windows is locked or another desktop has input. Unlock Windows, then run --exit again.",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "The exit refusal is unknown."),
    };
}
