using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : IBundledControlSessionStore
{
    private const string BundledControlAdmissionAction = "session.bundled.fixed.admit";
    private const string BundledControlSource = "bundled-fixed-action";

    public ValueTask<HostTaskRecord> AdmitBundledControlDispatchAsync(HostRequest request, HostRevision generation,
        Func<bool> admitted, CancellationToken cancellationToken)
    {
        if (request.InvocationId is not null)
        { throw new InvalidOperationException("Bundled control admission requires original input, not a tool invocation."); }
        return AdmitOriginalControlDispatchAsync(request, generation, admitted,
            BundledControlAdmissionAction, OriginalControlSource.BundledControl, cancellationToken);
    }

    public ValueTask<WorkSessionAuthorization> CreateBundledControlSessionAsync(
        HostRequest request, Func<bool> admitted, CancellationToken cancellationToken) =>
        CreateHostControlSessionAsync(request, BundledControlArea, admitted,
            "Bundled control admission changed or its identity already exists.", cancellationToken);
}