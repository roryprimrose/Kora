using Kora.Application.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

public sealed partial class MainWindow
{
    private void ReportMotionPreferenceFailure(Exception exception) =>
        HostRequestRunner.Run(RequestOrigin.HostSystem, () =>
        {
            windowActionFailed = true;
            DesktopLog.Error(logger, exception, "Following the Windows animation preference");
            HidePresenceWindow();
            viewModel.ReportPresenceRendererStatus($"Animation preference unavailable. Choose another animation mode in Settings or restart {AssistantNameDisplay.Current.Name}.");
            viewModel.ReportHostInteractionFailure(
                $"{AssistantNameDisplay.Current.Name} couldn't read the Windows animation setting, so the animation is hidden. "
                + $"Choose another animation mode in Settings or restart {AssistantNameDisplay.Current.Name}.");
        }, HostActivityLayer.Desktop, HostOperation.Presentation);
}
