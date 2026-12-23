using Kora.Core.Diagnostics;
using Kora.Core.Scripts;
using Kora.Core.Storage;

namespace Kora.Application.Interaction;

public sealed partial class ExactGrantsViewModel
{
    public bool CanReadSavedScript(PermissionGrantRow row) =>
        !HostActivity.HasScope && !Busy && managementView && store is ISavedScriptStore
        && CapturePermissionAccess(row)()
        && row.Grant is ExactOperationPermissionGrant exact
        && SavedScriptInspection.IsCurrent(exact.Inspection, managementSession);

    public async Task<SavedScriptInspection?> ReadSavedScriptAsync(PermissionGrantRow row, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!CanReadSavedScript(row)) { return null; }
        var current = CapturePermissionAccess(row);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, token);
        bool Admitted() => !linked.IsCancellationRequested && !Busy && current();
        var inspection = ((ExactOperationPermissionGrant)row.Grant).Inspection;
        var script = await ((ISavedScriptStore)store).ReadSavedScriptAsync(inspection, managementSession, Admitted, linked.Token);
        linked.Token.ThrowIfCancellationRequested();
        if (script is null || !Admitted()) { return null; }
        script.Validate(inspection.Grant.ApprovedProposal);
        return await IsCurrentComponentAsync(row, linked.Token) && Admitted() ? script : null;
    }
}
