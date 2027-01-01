using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : IInstructionControlSessionStore
{
    public ValueTask<WorkSessionAuthorization> CreateInstructionSession(
        HostRequest request, Func<bool> admitted, CancellationToken token) =>
        CreateHostControlSessionAsync(request, InstructionControlArea, admitted,
            "Instruction admission changed or its identity already exists.", token);

    public ValueTask<T> WithInstructionSession<T>(HostRequest request, HostRevision generation, Func<T> operation, CancellationToken token) =>
        WithCurrentControlSessionAsync(request, generation, operation, token);
}
