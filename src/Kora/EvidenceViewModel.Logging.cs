using Kora.Core.Diagnostics;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class EvidenceViewModel
{
    [LoggerMessage(312, LogLevel.Error, "Native evidence inspection failed; exception type {ExceptionType}.")]
    private static partial void Failure(ILogger logger, string exceptionType);

    [LoggerMessage(314, LogLevel.Error, "Activity history failed during {Stage} for {Source}; continuation {Continuation}; exception type {ExceptionType}.")]
    private static partial void SearchFailure(ILogger logger, SearchStage stage, EvidenceSource source, bool continuation, string exceptionType);

    [LoggerMessage(315, LogLevel.Warning, "Search animation unavailable; motion preference failure {ExceptionType}.")]
    private static partial void MotionFailure(ILogger logger, string exceptionType);

    internal void ReportRecordActionFailure(Exception exception) => Kora.Application.Hosting.HostRequestRunner.Run(
        Kora.Core.Hosting.RequestOrigin.LocalUi, () => Failure(logger, exception.GetType().Name),
        HostActivityLayer.Desktop, HostOperation.Evidence);

    internal void ReportMotionFailure(Exception exception) => Kora.Application.Hosting.HostRequestRunner.Run(
        Kora.Core.Hosting.RequestOrigin.HostSystem, () => MotionFailure(logger, exception.GetType().Name),
        HostActivityLayer.Desktop, HostOperation.Presentation);
}
