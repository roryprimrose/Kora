using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Tools;

namespace Kora.Tools.Sessions;

public static class NotifyUser
{
    public static async ValueTask<CapabilityReply> ExecuteAsync(ISessionAttentionStore store,
        ModelTurnProvenance execution, HostRevision generation, string input, Func<bool> admitted, CancellationToken token)
    {
        var parsed = CapabilityInputPolicy.Read(NotifyUserTool.Descriptor, input);
        if (parsed.Notification is not { } notice)
        { return new(CapabilityOutcome.Denied, parsed.DenialReason!); }
        token.ThrowIfCancellationRequested();
        if (!admitted()) { return new(CapabilityOutcome.Denied, "notice-turn-retired"); }
        var recorded = await store.RecordNoticeAsync(execution, generation, notice, admitted, token).ConfigureAwait(false);
        return recorded
            ? new(CapabilityOutcome.Succeeded, NotifyUserTool.Recorded, Descriptor: NotifyUserTool.Descriptor)
            : new(CapabilityOutcome.Denied, "notice-already-recorded");
    }
}
