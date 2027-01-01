using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : IDiagnosticRetentionSessionStore
{
    public ValueTask<WorkSessionAuthorization> CreateDiagnosticRetentionSessionAsync(
        HostRequest request, Func<bool> admitted, CancellationToken cancellationToken) =>
        CreateHostControlSessionAsync(request, DiagnosticRetentionControlArea, admitted,
            "Diagnostic retention admission changed or identity already exists.", cancellationToken);

    public ValueTask<T> WithDiagnosticRetentionSessionAsync<T>(HostRequest request, HostRevision generation,
        Func<T> operation, CancellationToken cancellationToken) =>
        WithCurrentControlSessionAsync(request, generation, operation, cancellationToken);
}
