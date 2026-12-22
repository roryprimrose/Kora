using Avalonia.Threading;

using Kora.Application.Hosting;
using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsWindowController
{
    public ISessionQueueCancellationReviewPresenter.QueueCancellationDecision? CaptureQueueCancellationDecision(RequestOrigin origin)
    {
        var state = model;
        var owner = ReviewOwner;
        var epoch = Volatile.Read(ref dispositionOwnerEpoch);
        if (state is null || owner is null || !state.CanConfirmPendingCancellation) { return null; }
        var decision = state.CaptureQueueCancellationDecision(origin);
        if (decision is null) { return null; }
        bool Current() => !disposed && ReferenceEquals(model, state) && ReferenceEquals(ReviewOwner, owner)
            && Volatile.Read(ref dispositionOwnerOpen) == 1 && Volatile.Read(ref dispositionOwnerEpoch) == epoch
            && main.CanRevealPrivatePresentation && decision.IsCurrent();
        return decision with
        {
            IsCurrent = Current,
            Execute = (confirm, origin, admitted, token) => decision.Execute(confirm, origin, () => admitted() && Current(), token),
        };
    }

    public async Task<bool> PrepareQueueCancellationAsync(SessionQueueCancellationReviewCommand command, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token)
    {
        var source = CaptureCompactNavigationEligibility();
        var input = model?.CaptureQueueCancellationInputEligibility() ?? (static () => true);
        var ownerEpoch = Volatile.Read(ref dispositionOwnerEpoch);
        var revision = access.ControlRevision;
        bool Eligible() => !disposed && access.CanInspect && access.CanControl && main.CanRevealPrivatePresentation
            && revision == access.ControlRevision && admitted() && !token.IsCancellationRequested;
        bool Original() => Eligible() && source() && input() && ownerEpoch == Volatile.Read(ref dispositionOwnerEpoch);
        if (!Eligible()) { throw new OperationCanceledException("Private queue cancellation preparation is unavailable."); }
        var preparation = await service.PrepareQueueCancellationAsync(command, origin, Original, token);
        var prepared = false;
        await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            if (!Original())
            { throw new OperationCanceledException("Original queue preparation navigation or input changed."); }
            EnsurePresentation();
            var state = model ?? throw new InvalidOperationException("The native Sessions presentation is unavailable.");
            var openingSource = state.CaptureQueueCancellationInputEligibility();
            OpenReview(activity: true);
            var owner = ReviewOwner ?? throw new InvalidOperationException("The native Sessions presentation is unavailable.");
            if (!openingSource() || !ReferenceEquals(model, state))
            { throw new OperationCanceledException("Original native source changed while opening Sessions."); }
            var openedEpoch = Volatile.Read(ref dispositionOwnerEpoch);
            // Storage callbacks consume native-event observations, not off-thread Avalonia properties.
            bool NativeAdmission() => Eligible() && ReferenceEquals(ReviewOwner, owner) && ReferenceEquals(model, state)
                && Volatile.Read(ref dispositionOwnerOpen) == 1 && openedEpoch == Volatile.Read(ref dispositionOwnerEpoch);
            prepared = await state.PrepareQueueCancellationAsync(preparation, NativeAdmission, token);
        });
        return prepared;
    }
}
