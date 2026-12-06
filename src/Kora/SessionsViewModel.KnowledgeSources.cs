using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    public Task OpenKnowledgeSourceAsync(Func<bool> native, RequestOrigin origin = RequestOrigin.LocalUi,
        Action? presented = null) => RunAsync(async () =>
    {
        var target = RequireSelected();
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        await (knowledgeSources ?? throw new InvalidOperationException("Conversation source management is unavailable."))
            .OpenAsync(target, () => !closed && access.CanInspect && access.CanControl
                && access.ControlRevision == control && selectionEpoch == epoch && selected == target && native(),
                lifetime.Token, origin, presented);
        status = string.Empty;
    }, origin: origin);
}
