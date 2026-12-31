using Microsoft.Extensions.Logging;

namespace Kora.Application.KnowledgeSources;

internal sealed partial class KnowledgeSourceAutoRefresh
{
    [LoggerMessage(1, LogLevel.Warning, "Knowledge source change tracking could not be reconciled ({FailureType})")]
    private static partial void ReconcileFailed(ILogger logger, string failureType);

    [LoggerMessage(2, LogLevel.Warning, "Automatic knowledge source update was not confirmed ({Issue})")]
    private static partial void SourceRefreshFailed(ILogger logger, KnowledgeSourceRefreshIssue issue);
}
