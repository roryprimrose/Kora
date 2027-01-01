using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : ISharedSkillSessionStore
{
    public ValueTask<WorkSessionAuthorization> CreateSharedSkillSessionAsync(
        HostRequest request, Func<bool> admitted, CancellationToken cancellationToken) =>
        CreateHostControlSessionAsync(request, SharedSkillControlArea, admitted,
            "Shared skill admission changed or identity already exists.", cancellationToken);

    public ValueTask<T> WithSharedSkillSessionAsync<T>(HostRequest request, HostRevision generation,
        Func<T> operation, CancellationToken cancellationToken) =>
        WithCurrentControlSessionAsync(request, generation, operation, cancellationToken);
}
