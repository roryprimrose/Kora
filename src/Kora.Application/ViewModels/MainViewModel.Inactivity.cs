using Kora.Application.Visuals;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public bool CanAutoHidePresence => !IsPresenceAlwaysVisible && PresenceVisibilityPolicy.CanAutoHide(
        PresenceState,
        IsBusy || IsLocalTaskCancellable || IsLocalModelSetupActive || IsPowerShellSetupActive || IsCopilotCliSetupActive,
        IsSpeaking,
        IsResponseInteractionPending,
        HasResponseActions);
}
