using Kora.Core.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.KnowledgeSources;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionWorkspaceService
{
    private ISessionKnowledgeSourceBindingStore SourceBindings => store as ISessionKnowledgeSourceBindingStore
        ?? throw new InvalidOperationException("The private source association store is unavailable.");

    public Task<SessionKnowledgeSourceBinding?> ReadKnowledgeSourceBindingAsync(HostId<SessionIdentity> session,
        CancellationToken token) => ReadAsync(() => SourceBindings.ReadBinding(session, token), token);

    public Task<SessionWorkspaceEntry> ReadKnowledgeSourceTargetAsync(HostId<SessionIdentity> session,
        CancellationToken token) => ReadAsync(() => store.ReadMetadataAsync(session, token), token);

    internal Task<SessionKnowledgeSourceBinding> BindKnowledgeSourceAsync(SessionWorkspaceEntry target,
        KnowledgeSourceReference source, long version, Func<bool> admitted, CancellationToken token)
    {
        var origin = RequireKnowledgeSourceBindingInput();
        return ControlAsync(target.Authority.SessionId, origin,
            (request, eligible) => SourceBindings.Bind(request, target.Authority.Generation, source, version, eligible, token),
            token, admitted, existingSubject: true, resolveTerminalReceipt: true);
    }

    internal Task<bool> DetachKnowledgeSourceAsync(SessionKnowledgeSourceBinding exact, Func<bool> admitted,
        CancellationToken token)
    {
        var origin = RequireKnowledgeSourceBindingInput();
        return ControlAsync(exact.Session, origin, async (request, eligible) =>
        {
            await SourceBindings.Detach(request, exact, eligible, token).ConfigureAwait(false);
            return true;
        }, token, admitted, existingSubject: true, resolveTerminalReceipt: true);
    }

    private static RequestOrigin RequireKnowledgeSourceBindingInput()
    {
        var current = HostActivity.RequireCurrent();
        if (current.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || current.Outcome != HostOperationOutcome.Unknown || current.Request.InvocationId is not null)
        { throw new InvalidOperationException("Fresh original-user source link confirmation is required."); }
        return current.Request.Origin;
    }
}
