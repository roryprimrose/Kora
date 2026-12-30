using Kora.Core.Commands;
using Kora.Core.Tools;

namespace Kora.Tools.Presentation;

public static class SetVisibility
{
    public static async Task<CapabilityReply> ExecuteAsync(SurfaceVisibility action, Func<bool> admitted,
        Func<SurfaceVisibility, Func<bool>, CancellationToken, Task<bool>> present, CancellationToken token)
    {
        var name = SurfaceVisibilityTool.Name(action);
        token.ThrowIfCancellationRequested();
        if (!admitted()) { return new(CapabilityOutcome.Denied, "visibility-request-retired"); }
        var completed = await present(action, admitted, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return completed
            ? new(CapabilityOutcome.Succeeded, name, Descriptor: SurfaceVisibilityTool.Descriptor)
            : new(CapabilityOutcome.Unavailable, "visibility-not-confirmed");
    }
}
