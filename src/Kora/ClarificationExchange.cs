using System.Text.Json;

using Kora.Core.Conversation;
using Kora.Core.Interaction;
using Kora.Core.Storage;

namespace Kora;

internal sealed class ClarificationExchange(ConversationMessage message, Func<bool> admitted, Guid[]? questionIds = null)
{
    internal ConversationMessage Message { get; } = message;
    internal bool IsCurrent => admitted();
    internal SessionHistoryPage? Page { get; private set; }
    internal IReadOnlyList<string> Records { get; private set; } = [];
    private const string Reading = "Reading saved questions and answers...";
    internal string Status { get; private set; } = Reading;

    internal void Withdraw()
    {
        Page = null;
        Records = [];
        Status = "The saved exchange is unavailable. Reload the conversation to check this message.";
    }

    internal void BeginRead()
    {
        Page = null;
        Records = [];
        Status = Reading;
    }

    internal void Present(SessionHistoryPage page, SessionHistoryCursor? cursor)
    {
        ValidatePage(page, cursor);
        var matches = page.Records.Where(Matches).ToArray();
        var exact = matches.Where(record => record.QuestionStatus != QuestionStatus.Pending
            || !matches.Any(other => other.SourceId == record.SourceId && other.Sequence > record.Sequence
                && other.Availability == SessionHistoryAvailability.Available)).ToArray();
        Records = exact.Select(Describe).ToArray();
        Page = page;
        Status = (exact.Length == 0 ? "No saved questions or answers on this page." : "Saved questions and answers (read-only).")
            + (page.Next is null ? string.Empty : " Choose More exchange records to check the next page.")
            + (page.Records.Any(record => record.Kind == SessionHistoryKind.Gap
                || record.Availability == SessionHistoryAvailability.Gap) || exact.Any(record => record.Baseline)
                ? " Some history may be missing." : string.Empty);
    }

    internal bool Matches(SessionHistoryEvent record) =>
        record.Kind is SessionHistoryKind.Question or SessionHistoryKind.Answer
        && record.SessionId == Message.Request.SessionId
        && (questionIds is null || record.SourceId is { } id && questionIds.Contains(id))
        && record.RequestId == Message.Request.RequestId.Value && record.TaskId == Message.Request.TaskId.Value;

    internal void ValidatePage(SessionHistoryPage page, SessionHistoryCursor? cursor)
    {
        if (page.SessionId != Message.Request.SessionId || page.Generation.Value <= 0 || page.Snapshot < 0
            || page.Records.IsDefault || page.Records.Length > SessionHistoryPage.MaximumRecords
            || page.Disposed || cursor is not null && (page.Generation != cursor.Generation || page.Snapshot != cursor.Snapshot))
        { throw new InvalidDataException("Clarification history requires the exact admitted bounded session snapshot."); }
        var after = cursor?.After ?? 0;
        var bytes = 0;
        foreach (var record in page.Records)
        {
            record.Validate();
            if (record.SessionId != page.SessionId || record.Generation.Value > page.Generation.Value
                || record.Sequence <= after || record.Sequence > page.Snapshot)
            { throw new InvalidDataException("Clarification history crosses session, generation or sequence bounds."); }
            after = record.Sequence;
            bytes = checked(bytes + JsonSerializer.SerializeToUtf8Bytes(record).Length);
        }
        if (bytes > SessionHistoryPage.MaximumBytes)
        { throw new InvalidDataException("Clarification history exceeds the admitted byte bound."); }
        if (page.Next is { } next)
        {
            next.Validate(page.SessionId);
            if (page.Records.IsEmpty || next.Generation != page.Generation || next.Snapshot != page.Snapshot
                || next.After != after || after >= page.Snapshot)
            { throw new InvalidDataException("Clarification continuation must advance the same bounded snapshot."); }
        }
    }

    private static string Describe(SessionHistoryEvent record)
    {
        if (record.Availability != SessionHistoryAvailability.Available)
        { return "The question and answer aren't available in the saved history."; }
        var question = "Question: " + record.Question
            + string.Concat(record.Options.Select(option => "\nOption: " + option.Label));
        if (record.QuestionStatus != QuestionStatus.Answered)
        {
            return question + (record.QuestionStatus switch
            {
                QuestionStatus.Cancelled => "\nCancelled without an answer.",
                QuestionStatus.Expired => "\nExpired without an answer.",
                _ => "\nNo answer was recorded at this point.",
            });
        }
        var channel = record.AnswerChannel switch
        {
            Kora.Core.Hosting.RequestOrigin.ActivatedVoice => "by voice",
            Kora.Core.Hosting.RequestOrigin.LocalUi => "on screen",
            _ => "input method not saved",
        };
        return question + "\nYour answer (" + channel + "): "
            + (record.Answer is null && record.Choices.IsEmpty ? "Answer not saved." : record.Answer)
            + string.Concat(record.Choices.Select(choice => "\nChosen: "
                + (record.Options.FirstOrDefault(option => string.Equals(option.Id, choice, StringComparison.Ordinal))?.Label ?? choice)));
    }
}
