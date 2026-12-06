using Kora.Core.Dependencies;

namespace Kora.Windows.Dependencies;

internal interface ICopilotSdkSession
{
    string SessionId { get; }
    Task<string?> SendAsync(string prompt, TimeSpan timeout, CancellationToken token);
    Task<string?> SendWithAnswerAsync(string prompt, TimeSpan timeout,
        Func<int, string, CancellationToken, ValueTask> publish, CancellationToken token);
    ModelTokenUsage? GetTokenUsage(int modelCalls) => null;

    /// <summary>The runtime's authoritative model snapshot for this session.</summary>
    Task<CopilotSessionModel> CurrentModelAsync(CancellationToken token);
}
