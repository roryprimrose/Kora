using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora;

internal sealed partial class NativeQuestionHost
{
    internal async Task<RequestOrigin?> AskAgentSaveAsync(HostRequest request, QuestionSpec spec, DateTimeOffset expiresAt,
        Func<bool> admitted, Func<NativeQuestionViewModel, CancellationToken, Task> present, CancellationToken token)
    {
        var remaining = expiresAt - time.GetUtcNow();
        using var deadline = new CancellationTokenSource(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, time);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        return await AskOwnedSaveAsync(request, spec, "owned-agent-save", "host-owned-agent-editor", expiresAt, admitted,
            model => present(model, lifetime.Token), lifetime.Token);
    }
}
