using System.Globalization;

using Avalonia.Data.Converters;

using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;

namespace Kora;

/// <summary>Plain-English Activity row text derived only from the recorded history entry; it never adds dates, outcomes or text that were not recorded.</summary>
internal static class ActivityRowText
{
    public static IValueConverter TitleConverter { get; } = new FuncValueConverter<SessionHistoryEvent?, string>(
        record => record is null ? string.Empty : Title(record));

    public static IValueConverter NoteConverter { get; } = new FuncValueConverter<SessionHistoryEvent?, string>(
        record => record is null ? string.Empty : Note(record));

    public static IValueConverter EntryConverter { get; } = new FuncValueConverter<SessionHistoryEvent?, string>(
        record => record is null ? string.Empty : Entry(record));

    public static IValueConverter NameConverter { get; } = new FuncValueConverter<SessionHistoryEvent?, string>(
        record => record is null ? string.Empty : AccessibleName(record));

    internal static string Entry(SessionHistoryEvent record) =>
        string.Create(CultureInfo.InvariantCulture, $"Entry {record.Sequence}");

    internal static string Title(SessionHistoryEvent record)
    {
        var title = record.Kind switch
        {
            SessionHistoryKind.Task => Request(record.TaskState),
            SessionHistoryKind.Question => Question(record.QuestionStatus),
            SessionHistoryKind.Answer => Answer(record.AnswerChannel),
            SessionHistoryKind.Decision => record.Decision switch
            {
                null => "Decision: outcome not recorded",
                HostInteractionOutcome.Presented => "Shown for review",
                HostInteractionOutcome.Consumed => "Approval used",
                _ => "Decision: " + Decision(record.Decision.Value),
            },
            SessionHistoryKind.Gap => "Missing activity",
            _ => throw new ArgumentOutOfRangeException(nameof(record), record.Kind, "Unknown activity kind."),
        };
        return record.Kind != SessionHistoryKind.Decision && record.Decision is { } extra
            && (record.Kind, record.QuestionStatus, extra) is not
                ((SessionHistoryKind.Answer, _, HostInteractionOutcome.Answered)
                or (SessionHistoryKind.Question, QuestionStatus.Answered, HostInteractionOutcome.Answered)
                or (SessionHistoryKind.Question, QuestionStatus.Cancelled, HostInteractionOutcome.Cancelled)
                or (SessionHistoryKind.Question, QuestionStatus.Expired, HostInteractionOutcome.Expired))
            ? title + "; decision " + Decision(extra)
            : title;
    }

    /// <summary>Explains missing or withheld text. Requests and decisions never record text, so their metadata-only state needs no note.</summary>
    internal static string Note(SessionHistoryEvent record)
    {
        var note = record.Kind == SessionHistoryKind.Gap
            ? string.Empty
            : record.Availability switch
            {
                SessionHistoryAvailability.Available => string.Empty,
                SessionHistoryAvailability.MetadataOnly => record.Kind is SessionHistoryKind.Task or SessionHistoryKind.Decision
                    ? string.Empty : "Text wasn't saved for this entry.",
                SessionHistoryAvailability.Gap => "Part of this entry is missing.",
                SessionHistoryAvailability.Redacted => "Text removed. Only the type and outcome are kept.",
                SessionHistoryAvailability.Unavailable => "Text is too large to show here.",
                _ => throw new ArgumentOutOfRangeException(nameof(record), record.Availability, "Unknown activity availability."),
            };
        return record.Baseline ? Join(note, "Earlier activity isn't available.") : note;
    }

    /// <summary>Short screen-reader summary; recorded question and answer text stay in the row's own text, not the item name.</summary>
    internal static string AccessibleName(SessionHistoryEvent record)
    {
        var note = Note(record);
        return string.IsNullOrEmpty(note)
            ? Title(record) + ". " + Entry(record)
            : Title(record) + ". " + note + " " + Entry(record);
    }

    private static string Request(HostTaskState? state) => state switch
    {
        null => "Request: outcome not recorded",
        HostTaskState.IntentRecorded => "Request recorded before it started",
        // Recorded before Kora verifies and runs the request, so it doesn't prove the request ran.
        HostTaskState.DispatchRecorded => "Kora recorded an attempt to start the request",
        HostTaskState.Succeeded => "Request finished",
        HostTaskState.Failed => "Request failed",
        HostTaskState.Denied => "Request not allowed",
        HostTaskState.Cancelled => "Request cancelled",
        HostTaskState.Interrupted => "Request interrupted",
        HostTaskState.Unknown => "Request outcome unknown",
        HostTaskState.Unavailable => "Request outcome unavailable",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown request state."),
    };

    private static string Question(QuestionStatus? status) => status switch
    {
        null or QuestionStatus.Pending => "Question asked",
        QuestionStatus.Answered => "Question answered",
        QuestionStatus.Cancelled => "Question cancelled",
        QuestionStatus.Expired => "Question expired",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown question status."),
    };

    private static string Answer(RequestOrigin? channel) => channel switch
    {
        RequestOrigin.LocalUi => "Answer given in Kora",
        RequestOrigin.ActivatedVoice => "Answer given by voice",
        _ => "Answer given",
    };

    private static string Decision(HostInteractionOutcome outcome) => outcome switch
    {
        HostInteractionOutcome.Presented => "shown",
        HostInteractionOutcome.Drafted => "drafted",
        HostInteractionOutcome.Answered => "answered",
        HostInteractionOutcome.Cancelled => "cancelled",
        HostInteractionOutcome.Expired => "expired",
        HostInteractionOutcome.Conflict => "conflicted",
        HostInteractionOutcome.Denied => "denied",
        HostInteractionOutcome.Approved => "approved",
        HostInteractionOutcome.Consumed => "approval used",
        HostInteractionOutcome.Revoked => "revoked",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown decision outcome."),
    };

    private static string Join(string first, string second) => string.IsNullOrEmpty(first) ? second : first + " " + second;
}
