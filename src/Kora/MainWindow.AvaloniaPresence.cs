using Kora.Controls;

namespace Kora;

public sealed partial class MainWindow
{
    private AvaloniaPresencePresenter? avaloniaPresence;
    private bool avaloniaPresenceFailed;
    internal nint PresenceDrawingHandle => nativePresence?.NativeHandle ?? avaloniaPresence?.Handle ?? 0;

    private void InitializeAvaloniaPresence()
    {
        if (useNativePresence) { return; }
        avaloniaPresence = new(this, presence,
            () => !retiring && !resourcesDisposed && viewModel.CanRevealPrivatePresentation
                && viewModel.IsPresenceDisplayEnabled,
            ReportAvaloniaPresenceFailure, createBitmapTarget);
        viewModel.PrivacyClosureRequested += OnAvaloniaPrivacyClosure;
    }

    private void OnAvaloniaPrivacyClosure(object? sender, EventArgs args)
    {
        avaloniaPresence?.Suspend();
        RefreshPresenceInput();
    }

    private void ReportAvaloniaPresenceFailure(Exception exception)
    {
        avaloniaPresenceFailed = true;
        DesktopLog.Error(logger, exception, "Presenting the standard presence");
        HidePresenceWindow();
        viewModel.ReportPresenceRendererStatus(
            $"Standard animation mode is unavailable. Choose Experimental in Animation mode or exit normally; {AssistantNameDisplay.Current.Name} did not switch automatically.");
        viewModel.ReportHostInteractionFailure(
            "The standard animation stopped working, so it's hidden. Everything else keeps working. "
            + $"Choose Experimental animation in Settings, or exit {AssistantNameDisplay.Current.Name} normally.");
    }

    private void CloseAvaloniaPresence()
    {
        viewModel.PrivacyClosureRequested -= OnAvaloniaPrivacyClosure;
        avaloniaPresence?.Dispose();
    }
}
