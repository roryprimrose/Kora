using System.Globalization;
using Kora.Application.Presentation;
using Kora.Core.Diagnostics;

namespace Kora;

internal static partial class ActivityDisplay
{
    private static string? DiagnosticArea(string? category) => category switch
    {
        "Kora.Windows.Session.WindowsPrivacyObservationService" => "Windows privacy",
        "Kora.Windows.Audio.WindowsVoiceRecognitionService" => "Microphone",
        "Kora.SessionsViewModel" => "Conversations",
        "Kora.EvidenceViewModel" => "Audit and Logs",
        "Kora.Application.Diagnostics.DurableEvidenceQuery" => "Activity search",
        "Kora.Windows.Storage.WindowsSegmentedEvidenceReader" => "Activity storage",
        "Kora.Desktop" or "Kora.App" => "Kora",
        "Kora.Application.Hosting.SessionConversationService" => "Messages",
        "Kora.Application.Hosting.SessionQueueService" => "Pending work",
        "Kora.Application.Hosting.AutomationScheduler" or "Kora.Application.Hosting.AutomationConversationService" => "Automations",
        "Kora.Application.Visuals.PresenceRenderWorker" => "Presence",
        "Kora.Application.Dependencies.ModelTurnHost" or "Kora.Application.Dependencies.BoundedModelTurnAdapter" => "AI requests",
        "Kora.Application.Dependencies.SpeechComponentSetupService" => "Speech downloads",
        "Kora.Core.Dependencies.DependencyBootstrapper" => "Setup",
        "Kora.Core.Dependencies.SqliteDependencyProbe" => "Local storage",
        "Kora.DetailWindowController" or "Kora.NativeDetailRenderer" or "Kora.StaticHtmlDetailRenderer" => "Details",
        "Kora.QuestionWindowController" or "Kora.NativeQuestionViewModel" => "Questions",
        "Kora.Application.ViewModels.MainViewModel" => "Kora",
        "Kora.Application.Configuration.AppearanceConfigurationService" => "Appearance",
        "Kora.Application.Configuration.SpeechInputConfigurationService" or "Kora.Application.Configuration.SpeechConfigurationService"
            or "Kora.Application.Configuration.LocalTextToSpeechPreferences" or "Kora.Application.Configuration.LocalAudioDevicePreferences"
            or "Kora.Application.Configuration.AssistantNameConfigurationService" or "Kora.Application.Configuration.WindowsSpeechRateConfigurationService"
            or "Kora.Application.Configuration.VoiceCaptureTimingConfigurationService" or "Kora.Application.Voice.HandsFreeVoiceRecognitionService"
            or "Kora.Application.Voice.SpeechPreparationCoordinator" or "Kora.Application.Voice.ComposerDictationService"
            or "Kora.Windows.Audio.KokoroTextToSpeechProvider" or "Kora.Windows.Audio.WindowsTextToSpeechService" => "Speech & audio",
        "Kora.Application.Configuration.CommunicationActivityConfigurationService" or "Kora.Application.Configuration.InCallFeedbackConfigurationService"
            or "Kora.Application.Communication.CommunicationActivityCallStateService" or "Kora.Windows.Communication.WindowsCommunicationsActivitySource" => "Calls",
        "Kora.Application.Configuration.PinnedModelService" or "Kora.Application.Configuration.ProviderCatalogueRefreshService"
            or "Kora.Application.Configuration.SessionProviderProfileConfigurationService" or "Kora.Application.Dependencies.ModelProviderHandoffWorkflow"
            or "Kora.Application.Dependencies.LocalContextTurnWorkflow" => "AI services",
        "Kora.Windows.Dependencies.ClaudeAccountBroker" or "Kora.Windows.Dependencies.ClaudeMessagesRuntime" => "Claude",
        "Kora.Windows.Dependencies.CopilotAccountBroker" or "Kora.Windows.Dependencies.CopilotSdkTurnRuntime"
            or "Kora.Windows.Dependencies.CopilotRuntimeLocator" => "GitHub Copilot",
        "Kora.Windows.Dependencies.WindowsOllamaRuntimeResolver" or "Kora.Windows.Dependencies.WindowsOllamaModelSource"
            or "Kora.Windows.Dependencies.WindowsOllamaRuntimeObservation" or "Kora.Windows.Dependencies.WindowsOllamaToolTransport" => "On-device AI",
        "Kora.Windows.Storage.WindowsSqliteDiagnosticRetention" or "Kora.Application.Hosting.SessionRetentionService"
            or "Kora.Application.Hosting.DeferredStartupRetention" or "Kora.Windows.Storage.WindowsSqliteSessionRetentionPlannerReader" => "Retention",
        "Kora.Tools.Files.LocalFilePreview" or "Kora.Tools.Files.LocalFileSearch" or "Kora.Tools.Files.LocalFileAnswer"
            or "Kora.Tools.Files.FolderAnswers.LocalFolderAnswer" or "Kora.Application.Hosting.SessionFileAttachmentService" => "Files",
        "Kora.Application.Hosting.SessionWorkspaceService" or "Kora.Application.Hosting.SessionAttachmentAnswerWorkflow" => "Conversations",
        "Kora.Windows.Skills.WindowsOwnedDeclarativeSkillStore" or "Kora.Windows.Skills.RuntimeSetup.WindowsBundledRuntimeSetup" => "Skills",
        "Kora.Windows.Screen.WindowsScreenCaptureSource" or "Kora.Windows.Screen.WindowsSystemInventorySource" => "Screen and system",
        "Kora.Windows.Scripts.WindowsScriptHost" or "Kora.Application.Interaction.FileAccess.ScriptFileAccessService" => "Scripts",
        _ => null,
    };

    private static bool IsDiagnostic(EvidenceRecord record, string category, int eventId) =>
        record.Audit is null && record.Reference.Source is EvidenceSource.Log or EvidenceSource.DailyLog
        && record.EventId == eventId && string.Equals(record.Category, category, StringComparison.Ordinal);

    private static string? Value(EvidenceRecord record, string name, EvidenceValueKind kind = EvidenceValueKind.Text) =>
        record.Properties.TryGetValue(name, out var value) && value.Kind == kind ? value.CanonicalValue : null;

    private static bool? Flag(EvidenceRecord record, string name) => Value(record, name, EvidenceValueKind.Boolean) switch
    { "true" => true, "false" => false, _ => null };

    private static int? Count(EvidenceRecord record, string name) =>
        int.TryParse(Value(record, name, EvidenceValueKind.WholeNumber), NumberStyles.None,
            CultureInfo.InvariantCulture, out var count) ? count : null;

    private static string Timing(EvidenceRecord record, string name) =>
        double.TryParse(Value(record, name, EvidenceValueKind.Real), NumberStyles.Float, CultureInfo.InvariantCulture,
            out var milliseconds) && milliseconds is >= 0 and <= int.MaxValue
            ? string.Create(CultureInfo.InvariantCulture, $" ({milliseconds:0.##} ms)") : string.Empty;

    private static string? KnownDiagnostic(EvidenceRecord record)
    {
        if (record.Reference.Source is not (EvidenceSource.Log or EvidenceSource.DailyLog) || record.Audit is not null)
        { return null; }
        if (record.Category is "Kora.Application.Configuration.SpeechInputConfigurationService")
        {
            if (record is { EventId: 5801, EventName: "StartupPreferenceUnavailable" or null })
            { return "Kora couldn't read the saved speech input choice at startup. Check Settings > Speech & audio or keep typing."; }
            if (record is { EventId: 5802, EventName: "SelectionCommitted" or null })
            {
                return Flag(record, "Available") switch
                {
                    true => "Kora saved the speech input choice. Speech input was available.",
                    false => "Kora saved the speech input choice, but speech input was unavailable. You can keep typing.",
                    _ => "Kora saved the speech input choice.",
                };
            }
            if (record is { EventId: 5803, EventName: "SelectionFailed" or null })
            { return "The speech input change failed. Check the current choice in Settings > Speech & audio. You can keep typing."; }
            if (record is { EventId: 5804, EventName: "SelectionCancelled" or null })
            { return "The speech input change was cancelled. Kora didn't restart listening."; }
            if (record is { EventId: 5805, EventName: "SelectionRejected" or null })
            { return SpeechInputFailure(record); }
        }
        if (record is { Category: "Kora.Application.Dependencies.ModelTurnHost", EventId: 1780, EventName: "Result" or null })
        { return ModelResult(record); }
        if (record is { Category: "Kora.Windows.Dependencies.CopilotSdkTurnRuntime", EventId: 7, EventName: "RpcFailed" or null })
        {
            var stage = Value(record, "Operation") switch
            {
                "Start" => " while starting the service",
                "Authenticate" => " while checking sign-in",
                "ListModels" => " while listing models",
                "CreateSession" => " while creating a session",
                "ConfirmContext" => " while checking the request context",
                "Send" => " during the send step",
                _ => string.Empty,
            };
            return "A GitHub Copilot request failed" + stage + ". Check the message outcome before sending again.";
        }
        if (record is { Category: "Kora.Application.Diagnostics.DurableEvidenceQuery", EventId: 180, EventName: "Returned" or null })
        {
            var summary = Count(record, "RecordCount") switch
            {
                1 => "Activity search returned 1 record.",
                int number when number <= EvidencePage.MaximumRecords => $"Activity search returned {number} records.",
                _ => null,
            };
            var status = Value(record, "QueryStatus") switch
            {
                "Available" => summary is null ? "Activity search returned results without a record count." : null,
                "MissingOrRemoved" => "The linked activity record was missing or removed.",
                "ScanLimitReached" => "Activity search reached its limit. More matches may exist.",
                "Partial" => "Activity search results were incomplete.",
                "TimedOut" => "Activity search timed out.",
                _ => "The activity search outcome is unknown.",
            };
            return summary is null ? status! : status is null ? summary : summary + " " + status;
        }
        if (IsDiagnostic(record, "Kora.Windows.Session.WindowsPrivacyObservationService", 208))
        {
            var session = Value(record, "SessionState") switch
            {
                "Unlocked" => "Windows session is unlocked",
                "Locked" => "Windows session is locked",
                "Disconnected" => "Windows session is disconnected",
                "SignedOut" => "Windows session is signed out",
                "Suspended" => "Windows session is suspended",
                _ => "Windows session state is unknown",
            };
            var microphone = Value(record, "PermissionState") switch
            {
                "Allowed" => "microphone permission is allowed",
                "Denied" => "microphone permission is denied",
                _ => "microphone permission is unknown",
            };
            return session + "; " + microphone + ".";
        }
        if (IsDiagnostic(record, "Kora.Windows.Session.WindowsPrivacyObservationService", 209))
        {
            var reason = Value(record, "Reason") switch
            {
                "Session" => "after a Windows session change",
                "Power" => "after a power-state change",
                "MicrophonePermission" => "after a microphone permission change",
                "DeviceTopology" or "InputTopology" or "OutputTopology" => "after an audio-device change",
                "DefaultMicrophone" => "after the default microphone changed",
                "DefaultSpeaker" => "after the default speaker changed",
                "Polling" => null,
                _ => "for a reason not included in this record",
            };
            var timing = reason is null ? "Scheduled Windows session and microphone permission check"
                : "Windows session and microphone permission check " + reason;
            if (long.TryParse(Value(record, "QueryStartedTimestamp", EvidenceValueKind.WholeNumber), NumberStyles.None, CultureInfo.InvariantCulture, out var start)
                && long.TryParse(Value(record, "QueryCompletedTimestamp", EvidenceValueKind.WholeNumber), NumberStyles.None, CultureInfo.InvariantCulture, out var end)
                && long.TryParse(Value(record, "TimestampFrequency", EvidenceValueKind.WholeNumber), NumberStyles.None, CultureInfo.InvariantCulture, out var frequency)
                && end >= start && frequency > 0)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{timing} took {(end - start) * 1000d / frequency:0.##} ms.");
            }
            return timing + ". This timing record does not include the result.";
        }
        if (IsDiagnostic(record, "Kora.Windows.Audio.WindowsVoiceRecognitionService", 210))
        {
            var capture = Flag(record, "WasRecording") switch
            {
                true => "Recording was active at the Windows privacy check.",
                false => "Recording was not active at the Windows privacy check.",
                _ => "The Windows privacy check required microphone cleanup; the earlier recording state is unknown.",
            };
            var release = Flag(record, "ReleaseConfirmed") switch
            {
                true => "Microphone resource release was confirmed.",
                false => "Microphone resource release was not confirmed.",
                _ => "This record does not confirm microphone resource release.",
            };
            return capture + " " + release;
        }
        if (IsDiagnostic(record, "Kora.SessionsViewModel", 316))
        {
            var operation = Value(record, "SessionOperation") switch
            {
                "RefreshList" => "refresh the conversation list",
                "NextPage" => "read the next conversation page",
                "SelectConversation" => "open the selected conversation",
                "CreateConversation" => "create a conversation",
                "RenameConversation" => "rename the conversation",
                "ChangeLifecycle" => "change the conversation's Active or Done state",
                "ReadHistory" => "read conversation history",
                "ReadEvidence" => "read conversation activity",
                "ChatCommand" => "finish a chat command",
                _ => null,
            };
            var stage = Value(record, "Stage") switch
            {
                "Admission" => "while checking access",
                "Operation" => string.Empty,
                "Retention" => "while saving or checking the reply",
                "Presentation" => "while checking access before showing the result",
                _ => string.Empty,
            };
            var reason = Value(record, "Reason") is "PrivateAccessUnavailable"
                ? " Private access was unavailable." : string.Empty;
            return (operation is null ? "A conversation operation failed" : "Kora couldn't " + operation)
                + (stage.Length == 0 ? string.Empty : " " + stage) + "." + reason;
        }
        if (IsDiagnostic(record, "Kora.Windows.Storage.WindowsSegmentedEvidenceReader", 218))
        {
            var retry = Value(record, "RetryState") switch
            {
                "NotEligible" => " Kora couldn't retry automatically.",
                _ => string.Empty,
            };
            return "Kora stopped reading saved activity because the validation check was interrupted." + retry;
        }
        if (IsDiagnostic(record, "Kora.Application.Diagnostics.DurableEvidenceQuery", 181)
            && Value(record, "ExceptionType") is "EvidenceValidationInterruptedException")
        { return "The saved-activity search stopped because its validation check was interrupted. Results may be incomplete."; }
        if (IsDiagnostic(record, "Kora.EvidenceViewModel", 314))
        {
            var stage = Value(record, "Stage") switch
            {
                "Admission" => "checking access to saved activity",
                "Filters" => "checking the activity filters",
                "Display" => "preparing activity results",
                "Read" => "reading saved activity",
                _ => "the search",
            };
            var interruption = Value(record, "ExceptionType") is "EvidenceValidationInterruptedException"
                ? " Its validation check was interrupted." : string.Empty;
            return "Audit and Logs could not finish " + stage + "." + interruption + " Results may be incomplete.";
        }
        return DiagnosticSummary(record);
    }

    private static string SpeechInputFailure(EvidenceRecord record)
    {
        var reason = Value(record, "Rejection") switch
        {
            "ConfigurationRevisionChanged" => "The speech input settings changed. Review the current choice in Settings > Speech & audio.",
            "HostAdmissionChanged" => "Kora could no longer confirm permission to change speech input.",
            "SavedPreferenceChanged" => AuditRecordDetails.SpeechInputReason("profile-saved-preference-changed"),
            "AssistantNameChanged" => AuditRecordDetails.SpeechInputReason("profile-assistant-name-changed"),
            "ProfileUnavailable" => AuditRecordDetails.SpeechInputReason("profile-unavailable"),
            "RuntimeGenerationChanged" => AuditRecordDetails.SpeechInputReason("profile-runtime-generation-changed"),
            "PolicyAdmissionChanged" => AuditRecordDetails.SpeechInputReason("profile-policy-admission-changed"),
            "NativeNameUnavailable" => AuditRecordDetails.SpeechInputReason("profile-native-name-unavailable"),
            _ => null,
        };
        var stage = Value(record, "Boundary") switch
        {
            "InitialState" => " during the initial check",
            "SavedPreferenceRead" => " while reading the saved choice",
            "RequestAdmission" => " while checking the request",
            "ReviewAdmission" => " before the review",
            "Availability" => " while checking availability",
            "Review" => " during the review",
            "ReviewRevalidation" => " while rechecking the reviewed choice",
            "NativeProfileAdmission" => " while checking automatic listening requirements",
            "RuntimeRetirement" => " while switching away from the previous input",
            _ => string.Empty,
        };
        return "The speech input change stopped" + stage + ". " + (reason ?? "Check Settings > Speech & audio or keep typing.");
    }

    private static string ModelResult(EvidenceRecord record) => Value(record, "ModelTurnOutcome") switch
    {
        "Unavailable" when Value(record, "ModelTurnReason") is "CopilotSessionUnavailable"
            && Value(record, "ModelProvider") is "Copilot" => ConversationMessageStatus.CopilotSessionUnavailable,
        "Unknown" when Value(record, "ModelTurnReason") is "ProviderOutcome" && Value(record, "ModelProvider") is "Copilot" =>
            ConversationMessageStatus.CopilotReplyUnconfirmed + " Check work before sending another request.",
        "Unknown" when AuditRecordDetails.UnconfirmedModelReason(Value(record, "ModelTurnReason")?.ToLowerInvariant()) is { } unknown =>
            "The AI request outcome is unknown. " + unknown,
        "Denied" or "Unavailable" when AuditRecordDetails.ModelReason(Value(record, "ModelTurnReason")?.ToLowerInvariant()) is { } reason =>
            (Value(record, "ModelTurnOutcome") is "Denied" ? "The AI request was blocked. " : "The AI request couldn't run. ") + reason,
        "DeniedEgress" => "Sending the requested data was blocked.",
        "Denied" => "The AI request was blocked.",
        "Succeeded" => "The AI request succeeded.",
        "Unavailable" => "The selected AI service was unavailable. Check Settings > Models or choose another model.",
        "AuthenticationRequired" => "Sign-in was required. Choose the service in Settings > Models to sign in.",
        "QuotaExceeded" => "The AI service reached its usage limit. Check your allowance with the service.",
        "TimedOut" => "The AI request timed out. Check work before sending another request.",
        "Cancelled" => "The AI request was cancelled. Check work before sending another request.",
        _ => "The AI request outcome is unknown. Check work before sending another request.",
    };

    internal static IReadOnlyList<EvidenceRecord> SupportingFailureReports(EvidenceRecord record, IReadOnlyList<EvidenceRecord> page)
    {
        if (!IsDiagnostic(record, "Kora.EvidenceViewModel", 314) || record.Level is not "Error"
            || Value(record, "Stage") is not "Read" || Value(record, "Source") is not "All"
            || Value(record, "ExceptionType") is not "EvidenceValidationInterruptedException"
            || Flag(record, "Continuation") != false || record.ContentOmitted
            || record.Retention != EvidenceSegmentStatus.Present || record.Host is not { } host
            || record.Trace is not { Source: "Kora.Desktop" } parent
            || !TraceSnapshot.IsValidW3CId(parent.TraceId, 32) || !TraceSnapshot.IsValidW3CId(parent.SpanId, 16)
            || page.Count(other => IsDiagnostic(other, "Kora.EvidenceViewModel", 314)
                && other.Host?.RequestId == host.RequestId
                && string.Equals(other.Trace?.TraceId, parent.TraceId, StringComparison.Ordinal)
                && string.Equals(other.Trace?.SpanId, parent.SpanId, StringComparison.Ordinal)) != 1) { return []; }
        var candidates = page.Where(other => other.Reference.Source == record.Reference.Source && other.Level is "Error"
            && !other.ContentOmitted && other.Retention == EvidenceSegmentStatus.Present
            && other.Host?.RequestId == host.RequestId && other.Host?.SessionId == host.SessionId && other.Host?.TaskId == host.TaskId
            && other.Trace is { Source: "Kora.Application" }
            && string.Equals(other.Trace.TraceId, parent.TraceId, StringComparison.Ordinal)
            && string.Equals(other.Trace.ParentSpanId, parent.SpanId, StringComparison.Ordinal)).ToArray();
        var storage = candidates.Where(other => IsDiagnostic(other, "Kora.Windows.Storage.WindowsSegmentedEvidenceReader", 218)
            && Value(other, "Source") is "All" && Value(other, "RetryState") is "NotEligible").ToArray();
        var query = candidates.Where(other => IsDiagnostic(other, "Kora.Application.Diagnostics.DurableEvidenceQuery", 181)
            && Value(other, "ExceptionType") is "EvidenceValidationInterruptedException").ToArray();
        return storage.Length == 1 && query.Length == 1
            && TraceSnapshot.IsValidW3CId(storage[0].Trace!.SpanId, 16)
            && string.Equals(storage[0].Trace!.SpanId, query[0].Trace!.SpanId, StringComparison.Ordinal)
            && storage[0].Reference != query[0].Reference ? [storage[0], query[0]] : [];
    }
}
