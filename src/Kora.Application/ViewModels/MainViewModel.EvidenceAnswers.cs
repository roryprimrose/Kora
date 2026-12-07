using Kora.Core.Hosting;
using Kora.Core.Diagnostics;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public Func<bool> CaptureEvidenceAnswerAdmission()
    {
        var revision = CallPolicyRevision;
        var input = HostActivity.Current;
        if (input?.Request.Origin == RequestOrigin.ActivatedVoice)
        {
            var capture = evidenceVoiceActive;
            var originalVoice = input is { Outcome: HostOperationOutcome.Unknown } && !input.Activity!.IsStopped
                && capture is not null && ReferenceEquals(input.Request, capture.Request) && input.Request.InvocationId is null;
            return () => originalVoice && capture!.IsInputCurrent;
        }
        var original = !HostActivity.HasScope || input is { Outcome: Kora.Core.Diagnostics.HostOperationOutcome.Unknown }
            && !input.Activity!.IsStopped && input.Request.Origin == RequestOrigin.LocalUi && input.Request.InvocationId is null;
        return () => original && IsClipboardEligible(RequestOrigin.LocalUi, revision) && CanRevealPrivatePresentation;
    }
}
