using Kora.Application.ViewModels;

namespace Kora;

internal sealed partial class SessionsWindowController
{
    private async Task<bool> OnMemoryContextVoiceAsync(MainViewModel.MemoryContextVoiceCapture capture)
    {
        var state = model;
        var epoch = Interlocked.Read(ref evidenceSelectionEpoch);
        var selection = state?.CaptureNavigationEligibility();
        bool Current() => !disposed && capture.IsAdmitted && state is not null && ReferenceEquals(model, state)
            && state.SelectedSessionRecord == capture.Target && selection!()
            && epoch == Interlocked.Read(ref evidenceSelectionEpoch)
            && access.CanInspect && main.CanRevealPrivatePresentation;
        if (!Current()) { return false; }
        return await state!.ReviewMemoryContextVoiceAsync(capture, Current);
    }
}
