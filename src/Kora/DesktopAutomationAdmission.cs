using Kora.Core.Automations;
using Kora.Core.Platform;

namespace Kora;

internal sealed class DesktopAutomationAdmission(DesktopInstanceOwnershipBridge owner,
    IWindowsPrivacyObservationService privacy, ISessionController session) : IAutomationAdmission
{
    private bool OwnsDesktop => owner.IsCapabilityAdmissionOpen && !owner.IsHandoffRecoveryRequired;

    public long OwnerRevision => owner.AdmissionRevision;

    public bool CanDispatch => OwnsDesktop && (privacy.Current.SessionState switch
    {
        WindowsSessionState.Locked => true,
        WindowsSessionState.Unlocked => session.IsCurrentSessionUnlocked(),
        _ => false,
    });

    public bool CanManage => OwnsDesktop
        && privacy.Current.SessionState == WindowsSessionState.Unlocked && session.IsCurrentSessionUnlocked();

    public async Task<bool> WaitForManagementAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var revision = owner.AdmissionRevision;
        var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Observe(object? sender, EventArgs args)
        {
            if (revision != owner.AdmissionRevision || !CanDispatch) { ready.TrySetResult(false); }
            else if (privacy.Current.SessionState != WindowsSessionState.Locked) { ready.TrySetResult(CanManage); }
        }
        owner.AdmissionChanged += Observe;
        privacy.Changed += Observe;
        try
        {
            Observe(null, EventArgs.Empty);
            return await ready.Task.WaitAsync(token).ConfigureAwait(false) && revision == owner.AdmissionRevision && CanManage;
        }
        finally
        {
            privacy.Changed -= Observe;
            owner.AdmissionChanged -= Observe;
        }
    }
}
