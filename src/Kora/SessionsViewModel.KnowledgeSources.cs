using Avalonia.Controls;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    internal const string KnowledgeSourceSurfaceHidden =
        "The knowledge source window can only open from a visible Sessions window. Show Sessions, then choose Knowledge source again.";

    // The presenter is the visible Sessions surface that asked; the source window is owned by it so it can show
    // while the presence window is hidden.
    public Task OpenKnowledgeSourceAsync(Func<bool> native, Window? presenter, RequestOrigin origin = RequestOrigin.LocalUi,
        Action? presented = null)
    {
        if (presenter?.IsVisible != true)
        {
            if (!closed && access.CanInspect) { ReportNavigationStatus(KnowledgeSourceSurfaceHidden); }
            return Task.CompletedTask;
        }
        return OpenKnowledgeSourceCoreAsync(native, presenter, origin, presented);
    }

    private Task OpenKnowledgeSourceCoreAsync(Func<bool> native, Window presenter, RequestOrigin origin,
        Action? presented) => RunAsync(async () =>
    {
        var target = RequireSelected();
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        await (knowledgeSources ?? throw new InvalidOperationException("Conversation source management is unavailable."))
            .OpenAsync(target, () => !closed && access.CanInspect && access.CanControl
                && access.ControlRevision == control && selectionEpoch == epoch && selected == target && native(),
                lifetime.Token, origin, presented, presenter);
        status = string.Empty;
    }, origin: origin);
}
