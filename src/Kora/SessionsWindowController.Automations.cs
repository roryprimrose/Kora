using Avalonia.Controls;

using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsWindowController
{
    internal async Task OpenAutomationRun(HostId<SessionIdentity> session, Func<bool> admitted, CancellationToken token)
    {
        if (disposed || !admitted() || CreateInteraction is null)
        { throw new OperationCanceledException("The automation history view is no longer current."); }
        EnsurePresentation();
        var state = model!;
        var owner = EnsureInteraction();
        var selection = state.CaptureNavigationEligibility();
        bool Current() => !disposed && admitted() && ReferenceEquals(state, model) && ReferenceEquals(owner, interaction);
        bool Original() => Current() && selection();
        var target = await service.ReadExactMetadataAsync(session, token);
        if (!Original() || target.Authority.SessionId != session || target.Metadata is null
            || !await state.ProtectComposerAsync(Original))
        { throw new OperationCanceledException("The exact run session is no longer available."); }
        await state.PresentNamedConversationAsync(target, Original, RequestOrigin.LocalUi, token);
        if (!Current() || state.SelectedSessionRecord != target)
        { throw new OperationCanceledException("The run session changed while opening."); }

        // Switch only after the exact retained page has loaded. Never open or create a fallback chat.
        owner.ShowSessionReview(activity: false);
        var tabs = owner.SessionView.FindControl<TabControl>("ConversationTabs")!;
        tabs.Focusable = true;
        tabs.Focus();
    }
}
