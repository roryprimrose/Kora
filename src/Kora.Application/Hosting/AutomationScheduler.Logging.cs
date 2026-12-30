using Kora.Core.Automations;
using Microsoft.Extensions.Logging;

namespace Kora.Application.Hosting;

internal sealed partial class AutomationScheduler
{
    [LoggerMessage(1, LogLevel.Error, "Automation reconciliation was not confirmed ({ErrorType}).")]
    private partial void SchedulingFailed(string errorType);

    private void DispatchStopped(string errorType, AutomationRunStatus outcome)
    {
        if (outcome == AutomationRunStatus.NotSubmitted) { DispatchNotSubmitted(errorType); }
        else { DispatchUnconfirmed(errorType); }
    }

    [LoggerMessage(2, LogLevel.Warning, "Scheduled dispatch outcome was not confirmed ({ErrorType}).")]
    private partial void DispatchUnconfirmed(string errorType);

    [LoggerMessage(3, LogLevel.Warning, "Scheduled dispatch stopped before submission ({ErrorType}).")]
    private partial void DispatchNotSubmitted(string errorType);
}
