using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : IAuditRetentionSessionStore
{
    public ValueTask<WorkSessionAuthorization> CreateAuditRetentionSessionAsync(
        HostRequest request, Func<bool> admitted, CancellationToken cancellationToken) =>
        CreateHostControlSessionAsync(request, AuditRetentionControlArea, admitted,
            "Audit retention admission changed or identity already exists.", cancellationToken);

    public ValueTask<T> WithAuditRetentionSessionAsync<T>(HostRequest request, HostRevision generation,
        Func<T> operation, CancellationToken cancellationToken) =>
        WithCurrentControlSessionAsync(request, generation, operation, cancellationToken);
}
