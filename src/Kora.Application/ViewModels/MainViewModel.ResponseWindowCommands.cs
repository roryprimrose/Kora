using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Diagnostics;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private bool responseWindowPreferencesUnconfirmed = true;

    private ResponseWindowSettings? ReadConfirmedResponseWindowSettings()
    {
        if (responseWindowPreferencesUnconfirmed)
        {
            throw new InvalidOperationException("Response-window preferences are unconfirmed. Inspect saved state and audit receipts before restarting.");
        }
        var saved = appearancePreferences.LoadResponseWindowSettings();
        if ((saved ?? ResponseWindowSettings.Default) != responseWindowSettings)
        {
            throw new InvalidDataException("Saved response-window preferences changed or a previous write is uncertain. Inspect saved state and audit receipts before restarting.");
        }
        return saved;
    }

    internal async Task ExecuteResponseWindowCommandAsync(ResponseWindowCommand command,
        SecurityAuditInitiator initiator, CancellationToken cancellationToken = default)
    {
        if (!IsCallMutationHostEligible)
        {
            Transcript = "Response-window control requires the current owning unlocked host. Initiate a fresh request.";
            return;
        }
        if (command.Operation == AppearanceCommandOperation.Clarify)
        {
            Transcript = "Clarify the response-window setting. " + ResponseWindowCommand.Syntax;
            return;
        }
        if (command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset
            && (IsResponseInteractionPending || preferenceWriteActive))
        {
            Transcript = "Response-window change unavailable. Resolve pending questions/approvals or wait for the current preference result, then explicitly retry.";
            return;
        }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var saved = ReadConfirmedResponseWindowSettings();
            var source = saved is null ? "declared defaults; no saved preference" : "saved device-local preference";
            if (command.Operation == AppearanceCommandOperation.List)
            {
                Transcript = $"{ResponseWindowCommand.AlwaysShowId} = {FormatResponseWindowBoolean(IsResponseAlwaysVisible)} (default false); "
                    + $"{ResponseWindowCommand.TopmostId} = {ResponseWindowTopmostMode} (default CompactOnly); {source}. "
                    + $"{ResponseWindowCommand.EscapeHidesId} = {EscapeHidesKora} (default Never); "
                    + ResponseWindowCommand.Syntax;
                return;
            }
            var alwaysShow = command.Option == ResponseWindowOption.AlwaysShow;
            var escapeHides = command.Option == ResponseWindowOption.EscapeHides;
            var id = escapeHides ? ResponseWindowCommand.EscapeHidesId
                : alwaysShow ? ResponseWindowCommand.AlwaysShowId : ResponseWindowCommand.TopmostId;
            var current = escapeHides ? EscapeHidesKora.ToString()
                : alwaysShow ? FormatResponseWindowBoolean(IsResponseAlwaysVisible) : ResponseWindowTopmostMode.ToString();
            if (command.Operation == AppearanceCommandOperation.Get)
            {
                Transcript = $"{id} = {current}; {source}. "
                    + "Preference only: existing private/source/visibility and dismissal rules still apply; no response is opened.";
                return;
            }
            var reset = command.Operation == AppearanceCommandOperation.Reset;
            if (!reset && escapeHides && command.EscapeHides is null)
            {
                ReportTranscriptFeedback("Response-window preference not confirmed. An Escape hiding change requires an exact mode. "
                    + "Choose never, chat-window, workbench or both.",
                    actions: [new(ResponseActionKind.OpenSettings, "Open Escape hiding settings", ResponseWindowCommand.EscapeHidesId)]);
                return;
            }
            var alwaysShowValue = reset ? ResponseWindowSettings.Default.AlwaysShow : command.Value.GetValueOrDefault();
            var topmostValue = reset ? ResponseWindowSettings.Default.TopmostMode
                : command.TopmostMode ?? (command.Value == true ? ResponseWindowTopmostMode.Always : ResponseWindowTopmostMode.Never);
            var escapeValue = reset || !escapeHides ? ResponseWindowSettings.Default.EscapeHides
                : command.EscapeHides.GetValueOrDefault();
            var value = escapeHides ? escapeValue.ToString()
                : alwaysShow ? FormatResponseWindowBoolean(alwaysShowValue) : topmostValue.ToString();
            if (string.Equals(current, value, StringComparison.Ordinal))
            {
                Transcript = $"{id} = {current}; unchanged; no write or effect.";
                return;
            }
            using var activity = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Storage,
                OriginalOrigin(initiator));
            var confirmed = escapeHides
                ? await SetEscapeHidesKoraAsync(escapeValue, initiator, ReportResponseWindowCommandFailure)
                : alwaysShow
                ? await SetResponseAlwaysVisibleAsync(alwaysShowValue, initiator, ReportResponseWindowCommandFailure)
                : await SetResponseWindowTopmostModeAsync(topmostValue, initiator, ReportResponseWindowCommandFailure);
            activity.Complete(confirmed ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            if (!confirmed)
            {
                Transcript = "Response-window preference not confirmed. " + Transcript
                    + " Inspect saved state/audit receipts before a fresh change.";
                return;
            }
            Transcript = $"{id} = {value}; saved device-local preference only. No response was opened or restored.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or OperationCanceledException)
        {
            ApplicationLog.Error(logger, exception, "Inspecting or changing response-window preferences");
            ReportTranscriptFeedback("Response-window preference not confirmed. The current saved values are unconfirmed, "
                + "and a previous write may be uncertain. Check the saved values and audit records before making another change.",
                actions: [new(ResponseActionKind.OpenSettings, "Open chat window settings", "settings.appearance.response-window")]);
        }
    }

    private static string FormatResponseWindowBoolean(bool value) => value ? "true" : "false";

    private void ReportResponseWindowCommandFailure(string title, string body) => Transcript = title + " " + body;
}
