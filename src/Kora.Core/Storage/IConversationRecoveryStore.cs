using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora.Core.Storage;

/// <summary>Records possible consequences before an admitted conversation effect, never permission to execute it.</summary>
public interface IConversationRecoveryStore
{
    ValueTask DisqualifyRecoveryAsync(ModelTurnProvenance execution, HostRevision generation,
        Func<bool> admitted, CancellationToken token);
}
