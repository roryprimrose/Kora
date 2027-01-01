using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : ISessionRoutingControlStore
{
    public ValueTask<WorkSessionAuthorization> CreateRoutingControlSessionAsync(
        HostRequest request, Func<bool> admitted, CancellationToken token) =>
        CreateHostControlSessionAsync(request, RoutingControlArea, admitted,
            "Original routing control admission changed or its identity already exists.", token,
            originAdmitted: request.Origin is RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice);

    public ValueTask<T> WithRoutingControlSessionAsync<T>(
        HostRequest request, HostRevision generation, Func<T> operation, CancellationToken token) =>
        WithCurrentControlSessionAsync(request, generation, operation, token);
}
