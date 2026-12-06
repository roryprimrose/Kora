using Kora.Application.Hosting;
using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsWindowController
{
    public async Task<bool> ReviewRetentionApplyAsync(SessionDispositionReviewCommand command, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (disposed || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || !access.CanControl || !main.CanRevealPrivatePresentation || !admitted())
        { throw new OperationCanceledException("The private Sessions review is unavailable. Open Sessions when private access is restored."); }
        Open();
        var owner = ManagementOwner ?? throw new InvalidOperationException("Open Sessions before reviewing retention apply-now.");
        var state = model ?? throw new InvalidOperationException("Open Sessions before reviewing retention apply-now.");
        var epoch = Volatile.Read(ref dispositionOwnerEpoch);
        bool Current() => !disposed && ReferenceEquals(ManagementOwner, owner) && ReferenceEquals(model, state)
            && Volatile.Read(ref dispositionOwnerOpen) == 1 && epoch == Volatile.Read(ref dispositionOwnerEpoch)
            && access.CanInspect && access.CanControl && main.CanRevealPrivatePresentation && admitted();
        return await state.ReviewRetentionApplyCommandAsync(command, origin, Current, token);
    }

    public ISessionDispositionReviewPresenter.SessionReviewDecision? CaptureRetentionApplyConfirmation(
        SessionDispositionReviewCommand command) =>
        CaptureSessionDecision(() => model!.CaptureRetentionApplyConfirmation(command));
}
