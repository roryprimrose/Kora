using Microsoft.Extensions.Logging;
#if DEBUG
using Microsoft.Copilot.Rpc;
#endif

namespace Kora.Windows.Dependencies;

public sealed partial class CopilotAccountBroker
{
    [LoggerMessage(EventId = 0, Level = LogLevel.Warning, Message = "Copilot account operation ended with {FailureType}; late setup output discarded")]
    private static partial void SetupOutputDiscarded(ILogger logger, string failureType);

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "GitHub rejected the saved Copilot sign-in; it was removed and sign-in is required.")]
    private static partial void CredentialRejected(ILogger logger);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning,
        Message = "The Copilot runtime didn't accept the GitHub account: {RejectionReason} (auth type {AuthType}, host {AuthHost})")]
    private static partial void AccountRejected(ILogger logger, string rejectionReason, string authType, string authHost);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning,
        Message = "The Copilot runtime failed during sign-in step {SetupStep} with {FailureType}: {FailureDetail}")]
    private static partial void RuntimeStepFailed(ILogger logger, string setupStep, string failureType, string failureDetail);

    [LoggerMessage(EventId = 4, Level = LogLevel.Warning,
        Message = "Account setup refused a Copilot runtime request: {RequestMethod} {RequestHost} ({RefusalReason})")]
    private static partial void SetupRequestRefused(ILogger logger, string requestMethod, string requestHost, string refusalReason);

    [LoggerMessage(EventId = 5, Level = LogLevel.Warning,
        Message = "GitHub Copilot sign-in renewal was not confirmed ({RefreshFailure}); the saved sign-in was retained.")]
    private static partial void RefreshUnconfirmed(ILogger logger, GitHubDeviceFlowClient.RefreshFailure refreshFailure);

#if DEBUG
    private static int catalogueProbeAttempted;

    private bool TraceCatalogueOnce(IList<Model> models, Model[] enabled)
    {
        if (!logger.IsEnabled(LogLevel.Debug) || AppContext.GetData("Kora.CopilotCatalogueProbe") is not string marker
            || Interlocked.Exchange(ref catalogueProbeAttempted, 1) != 0 || !File.Exists(marker))
        { return false; }

        var sampled = Math.Min(models.Count, 64);
        var unrecognized = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < sampled; i++)
        {
            var model = models[i];
            var (id, label, policy, context) = CopilotCatalogueModels.ComparisonFields(model);
            if (id is null && label is null) { unrecognized++; }
            bool? duplicate = model.Id is { Length: > 0 and <= 128 } ? !seen.Add(model.Id) : null;
            var included = Array.Exists(enabled, candidate => ReferenceEquals(candidate, model));
            CatalogueProbeRow(logger, i, id, label, policy, context, duplicate, included);
        }
        CatalogueProbeSummary(logger, models.Count, sampled, unrecognized, models.Count - sampled, enabled.Length);
        return true;
    }

    [LoggerMessage(EventId = 6, Level = LogLevel.Debug,
        Message = "Copilot catalogue probe row {RowIndex}: id {ApprovedModelId}, label {ApprovedModelLabel}, policy {ModelPolicy}, context {ContextLimit}, repeated ID {RepeatedId}, eligible {ModelEligible}.")]
    private static partial void CatalogueProbeRow(ILogger logger, int rowIndex, string? approvedModelId, string? approvedModelLabel,
        string modelPolicy, long? contextLimit, bool? repeatedId, bool modelEligible);

    [LoggerMessage(EventId = 7, Level = LogLevel.Debug,
        Message = "Copilot catalogue probe summary: returned {ReturnedRows}, sampled {SampledRows}, unrecognized {UnrecognizedRows}, omitted {OmittedRows}, eligible {EligibleRows}.")]
    private static partial void CatalogueProbeSummary(ILogger logger, int returnedRows, int sampledRows, int unrecognizedRows,
        int omittedRows, int eligibleRows);

    [LoggerMessage(EventId = 8, Level = LogLevel.Debug,
        Message = "Copilot catalogue probe published {PublishedRows} models.")]
    private static partial void CatalogueProbePublished(ILogger logger, int publishedRows);
#endif
}
