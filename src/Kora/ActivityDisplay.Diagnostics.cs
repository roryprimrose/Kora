using Kora.Core.Diagnostics;

namespace Kora;

internal static partial class ActivityDisplay
{
    private static string DiagnosticArea(string? category) => category switch
    {
        "Kora.Windows.Session.WindowsPrivacyObservationService" => "Windows privacy",
        "Kora.Windows.Audio.WindowsVoiceRecognitionService" => "Microphone",
        "Kora.SessionsViewModel" => "Conversations",
        "Kora.EvidenceViewModel" => "Audit and Logs",
        "Kora.Application.Diagnostics.DurableEvidenceQuery" => "Activity search",
        "Kora.Windows.Storage.WindowsSegmentedEvidenceReader" => "Activity storage",
        _ => category?.Split('.').LastOrDefault() ?? "Application",
    };

    private static bool IsDiagnostic(EvidenceRecord record, string category, int eventId) =>
        record.Audit is null && record.Reference.Source is EvidenceSource.Log or EvidenceSource.DailyLog
        && record.EventId == eventId && string.Equals(record.Category, category, StringComparison.Ordinal);

    private static string? Value(EvidenceRecord record, string name, EvidenceValueKind kind = EvidenceValueKind.Text) =>
        record.Properties.TryGetValue(name, out var value) && value.Kind == kind ? value.CanonicalValue : null;

    private static bool? Flag(EvidenceRecord record, string name) => Value(record, name, EvidenceValueKind.Boolean) switch
    { "true" => true, "false" => false, _ => null };

    private static string? KnownDiagnostic(EvidenceRecord record)
    {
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
            return session + "; " + microphone + ". This observation does not start recording.";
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
                "Polling" => "during a scheduled check",
                _ => "for a reason not included in this record",
            };
            return "Kora finished checking Windows session access and microphone permission " + reason
                + ". This timing record does not include the result.";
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
                _ => null,
            };
            var stage = Value(record, "Stage") switch
            {
                "Admission" => "while checking access",
                "Operation" => "while carrying out the operation",
                "Presentation" => "while checking access before showing the result",
                _ => "at an unspecified stage",
            };
            var reason = Value(record, "Reason") is "PrivateAccessUnavailable"
                ? " Private access was unavailable." : " This record does not establish the cause.";
            return (operation is null ? "A conversation operation failed" : "Kora couldn't " + operation) + " " + stage + "." + reason;
        }
        if (IsDiagnostic(record, "Kora.Windows.Storage.WindowsSegmentedEvidenceReader", 218))
        {
            var retry = Value(record, "RetryState") switch
            {
                "NotEligible" => " An automatic retry was not eligible.",
                _ => string.Empty,
            };
            return "Reading saved activity stopped during its validation check." + retry
                + " This does not establish corruption or a timeout.";
        }
        if (IsDiagnostic(record, "Kora.Application.Diagnostics.DurableEvidenceQuery", 181)
            && Value(record, "ExceptionType") is "EvidenceValidationInterruptedException")
        { return "The saved-activity search stopped because its validation check was interrupted. A complete result was not confirmed."; }
        if (IsDiagnostic(record, "Kora.EvidenceViewModel", 314))
        {
            var stage = Value(record, "Stage") switch
            {
                "Admission" => "checking access to saved activity",
                "Filters" => "checking the activity filters",
                "Display" => "preparing activity results",
                "Read" => "reading saved activity",
                _ => "an unspecified stage",
            };
            var interruption = Value(record, "ExceptionType") is "EvidenceValidationInterruptedException"
                ? " Its validation check was interrupted; this does not establish corruption or a timeout."
                : " This record does not establish the cause.";
            return "Audit and Logs could not finish " + stage + "." + interruption + " A complete result was not confirmed.";
        }
        return null;
    }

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
