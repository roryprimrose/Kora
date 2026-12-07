using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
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
            var detail = $"{AssistantNameDisplay.Current.Name} couldn't read the Windows animation setting, so the animation is hidden. Choose another mode in Animation mode.";
            viewModel.ReportPresenceRendererStatus(detail);
            viewModel.ReportHostInteractionFailure(
                "Window animation", detail,
                [new(ResponseActionKind.OpenSettings, "Change Animation mode",
                    "settings.appearance.presence.native-presence-renderer")],
                () => windowActionFailed && viewModel.CanRevealPrivatePresentation);
        }, HostActivityLayer.Desktop, HostOperation.Presentation);
}
