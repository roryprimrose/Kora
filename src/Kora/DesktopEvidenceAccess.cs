using Kora.Application.ViewModels;
using Kora.Core.Diagnostics;

namespace Kora;

internal sealed class DesktopEvidenceAccess(
    DesktopInstanceOwnershipBridge ownership, MainViewModel main) : IEvidenceQueryAccess
{
    public bool CanInspect => ownership.IsReady && !ownership.IsHandoffRecoveryRequired
        && main.CanRevealPrivatePresentation;

    internal string OpenFailure() => ownership.IsHandoffRecoveryRequired
        ? "Activity history can't open because the app couldn't regain control. Follow the app recovery instructions before opening Activity history."
        : !ownership.IsReady
            ? $"{main.AssistantName} isn't ready to show Activity history. When the workbench is ready, choose Activity history in the sidebar."
            : main.ActivityHistoryAccessFailure();
}
