using System.Globalization;
using System.Text;

using Kora.Core.Configuration;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Core.Commands;

/// <summary>Exact identity grammar. Names are validated content, never selectors.</summary>
public sealed partial record SessionCommand(
    SessionCommandOperation Operation, Guid? SessionId = null, long Generation = 0,
    long MetadataRevision = 0, SessionName? Name = null, Guid? After = null,
    int Limit = SessionCommand.DefaultPageSize, string? Error = null)
{
    public const int DefaultPageSize = 25;
    public const int MaximumInputBytes = 1024;
    public const int MaximumResultBytes = 65536;
    private const string TaskHelp = "Choose a conversation in Sessions and use session inspect selected. "
        + "Then use a listed number, for example task status 1 or task inspect 1. "
        + "Task cancel 1 needs separate confirmation and only applies to a waiting local version check.";
    private const string QueueHelp = "Choose a conversation in Sessions and use queue list selected. "
        + "Then use a listed number, for example queue status 1. "
        + "Queue cancel 1 and queue remove 1 need separate confirmation and don't stop running work.";
    private const string AttachmentHelp = "Choose a conversation in Sessions and use session attachment inspect selected "
        + "to view the saved attachment privately. This doesn't open the original file.";

    [System.Text.Json.Serialization.JsonIgnore]
    public string HelpText { get; private init; } =
        "Use session list to find conversations and their IDs, or session create \"Travel plans\" to start one.\n"
        + "Choose a conversation in Sessions, then use session status selected, session inspect selected or session history selected.\n"
        + "For examples, use task help or queue help. For all commands, open Documentation and choose Commands.";
    public static IReadOnlyList<string> DiscoveryPhrases { get; } = ["session help", "session list", "session remaining", "show session metrics", "session attachment help", "session request help", "ask this conversation", "session retention help", "session queue cancellation help", "task help", "queue help"];
    public const string AttachmentSyntax =
        "session attachment inspect <session-id>|selected | session attachment help. "
        + "Use a complete canonical lowercase D GUID or select one unchanged conversation in Sessions; never a name, path or URI. "
        + "Voice requires the current assistant-name prefix. Opens only the exact retained historical source "
        + "in the private native inert viewer; no capture, replacement, removal, model use or speech.";
    public const string KnowledgeSourceSyntax =
        "session source open <session-id>|selected. Use a complete canonical lowercase D GUID or select one Active conversation in Sessions. "
        + "Show Sessions first. Voice requires the current assistant-name prefix. "
        + "Opens only the conversation documentation source window; no linking, source reading or answer.";
    public const string Syntax =
        "session help | session list [after <exact-id>] [limit <1-50>] | session status <exact-id> | "
        + "session inspect <exact-id> [tasks|questions] [after <exact-id>] [limit <1-50>] | "
        + "session create \"<name>\" | session rename <exact-id> <generation> <metadata-revision> \"<name>\" | "
        + "session done <exact-id> <generation> | session resume <exact-id> <generation>. "
        + "session history <exact-id> [after <generation>:<snapshot>:<sequence>] [limit <1-50>] | "
        + "session get <exact-id> <event-id>. History is passive; no composer, model context or replay. "
        + "session search <exact-id> [after <generation>:<snapshot>:<sequence>:<query-digest>] [limit <1-50>] \"<lexical query>\". "
        + "IDs use canonical D GUIDs; revisions use decimal integers. Names use NFC single-line Unicode, "
        + "at most 120 scalars/480 UTF-8 bytes. Inside quotes, double a quote to include it. "
        + "No name, delete, general executor or approval targeting. Explicit selected forms address one unchanged conversation in Sessions: "
        + "session inspect selected [tasks|questions], session permission status|confirm|cancel selected, session permission review <level> selected, "
        + "session dispatch status|pause|resume selected, session retention status|confirm|cancel selected, session retention review keep|ordinary selected, "
        + "session request output selected <mode> -- <body>, and session source open selected. "
        + "session status|done|resume selected, session rename selected \"<name>\", session history selected [next], "
        + "session get <number>, session search selected \"<query>\" [next]. "
        + "Selected done/resume/rename require a separate confirm session lifecycle or cancel session lifecycle after readback. "
        + "History numbers and next stay bound to the unchanged private snapshot; history/search content is never spoken. "
        + "Selected disposition, stop-and-delete and retention-apply forms remain available. " + AttachmentSyntax + " " + RequestSyntax + " " + RetentionSyntax
        + " " + SessionDispositionReviewCommand.Syntax + ". " + SessionDispositionReviewCommand.Boundary
        + " " + SessionDispositionReviewCommand.StopAndDeleteSyntax + ". Separate exact confirmation required in the app or by policy-admitted voice."
        + " " + SessionDispositionReviewCommand.SelectedSyntax + ". Select one conversation in Sessions; names are labels, never selectors."
        + " " + SessionQueueCancellationReviewCommand.Syntax + ". " + SessionQueueCancellationReviewCommand.Boundary
        + " " + ConversationDispatchSyntax + " " + PendingClearSyntax + " " + PermissionSyntax + " " + MetricsSyntax
        + " " + KnowledgeSourceSyntax;

    public string PageKind { get; init; } = "tasks";
    public Guid? TaskId { get; init; }
    public Guid? HistoryEventId { get; init; }
    public SessionHistoryCursor? HistoryCursor { get; init; }
    public string? HistoryQuery { get; init; }
    public SessionHistorySearchCursor? HistorySearchCursor { get; init; }
    public SessionHistoryMetadataFilter HistoryMetadata { get; init; }
    public SessionHistoryRangeFilter HistoryRange { get; init; }
    public SessionHistoryCorrelationFilter HistoryCorrelation { get; init; }
    public Guid? QuestionId { get; init; }
    public long TaskRevision { get; init; }
    public long QuestionRevision { get; init; }
    public bool UseSelectedTarget { get; init; }
    public int? TaskNumber { get; init; }
    public bool? TaskCancellationDecision { get; init; }
    public bool? LifecycleDecision { get; init; }
    public int? HistoryNumber { get; init; }
    public bool NextSelectedPage { get; init; }
    public const string TaskSyntax =
        "task status <session-id> <task-id> | task inspect <session-id> <task-id> | "
        + "task cancel <session-id> <task-id> <task-revision> <generation> <question-id> <question-revision>. "
        + "After session inspect selected: task status <number> | task inspect <number> | task cancel <number>. "
        + "Numbered cancellation requires a separate confirm task cancel or cancel task cancel after readback. "
        + "Only an admitted current-run local-version wait is cancellable before dispatch; no worker termination or replay.";

    public static SessionCommand? Parse(string input, string assistantName)
    {
        var text = input.TrimStart();
        var prefix = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (!text.StartsWith(prefix + ",", StringComparison.OrdinalIgnoreCase)
            && ParseForegroundRequest(text) is { } foreground)
        { return foreground; }
        var activationPrefixed = false;
        if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && text.Length > prefix.Length
            && (text[prefix.Length] == ',' || char.IsWhiteSpace(text[prefix.Length])))
        {
            text = text[prefix.Length..].TrimStart(' ', ',', '\t');
            activationPrefixed = true;
        }
        if (ParseMetrics(text) is { } metrics) { return metrics; }
        if (ParseRemainingWork(text) is { } remaining) { return remaining; }
        if (ParseConversationDispatch(text, input) is { } dispatch) { return dispatch; }
        if (ParseRetention(text, input) is { } retention) { return retention; }
        if (ParsePermission(text, input) is { } permission) { return permission; }
        if (ParsePendingClear(text) is { } pendingClear) { return pendingClear; }
        if (ParseConversationSearch(text) is { } search) { return search; }
        if (ParseRequest(text, activationPrefixed) is { } request) { return request with { RequestActivationPrefixed = activationPrefixed }; }
        if (ParseInstructionScopes(text, input) is { } scope) { return scope; }
        text = text.TrimEnd();
        if (text.Equals("confirm queue choice", StringComparison.OrdinalIgnoreCase)
            || text.Equals("cancel queue choice", StringComparison.OrdinalIgnoreCase))
        {
            return Encoding.UTF8.GetByteCount(input) > MaximumInputBytes || input.Any(char.IsControl)
                ? new(SessionCommandOperation.Invalid, Error: QueueHelp)
                : new(SessionCommandOperation.QueueCancel)
                { QueueChoiceDecision = text.StartsWith("confirm", StringComparison.OrdinalIgnoreCase) };
        }
        if (text.Equals("confirm session lifecycle", StringComparison.OrdinalIgnoreCase)
            || text.Equals("cancel session lifecycle", StringComparison.OrdinalIgnoreCase))
        {
            return Encoding.UTF8.GetByteCount(input) > MaximumInputBytes || input.Any(char.IsControl)
                ? new(SessionCommandOperation.Invalid, Error: "Use confirm session lifecycle or cancel session lifecycle on one line.")
                : new(SessionCommandOperation.Status)
                { LifecycleDecision = text.StartsWith("confirm", StringComparison.OrdinalIgnoreCase) };
        }
        if (text.Equals("confirm task cancel", StringComparison.OrdinalIgnoreCase)
            || text.Equals("cancel task cancel", StringComparison.OrdinalIgnoreCase))
        {
            return Encoding.UTF8.GetByteCount(input) > MaximumInputBytes || input.Any(char.IsControl)
                ? new(SessionCommandOperation.Invalid, Error: TaskHelp)
                : new(SessionCommandOperation.TaskCancel)
                { TaskCancellationDecision = text.StartsWith("confirm", StringComparison.OrdinalIgnoreCase) };
        }
        if (text.Equals("queue", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("queue ", StringComparison.OrdinalIgnoreCase))
        {
            return ParseQueue(text, input);
        }
        var taskCommand = text.Equals("task", StringComparison.OrdinalIgnoreCase)
            || (text.StartsWith("task", StringComparison.OrdinalIgnoreCase) && text.Length > 4 && char.IsWhiteSpace(text[4]));
        if (!taskCommand && !text.Equals("session", StringComparison.OrdinalIgnoreCase)
            && !(text.StartsWith("session", StringComparison.OrdinalIgnoreCase)
                && char.IsWhiteSpace(text[7])))
        {
            return null;
        }
        static SessionCommand Invalid(string reason) => new(SessionCommandOperation.Invalid, Error: reason);
        if (Encoding.UTF8.GetByteCount(input) > MaximumInputBytes
            || input.Any(char.IsControl))
        {
            return Invalid("Use one line without control characters and no more than 1,024 UTF-8 bytes.");
        }
        if (taskCommand)
        {
            var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 2 && tokens[1].Equals("help", StringComparison.OrdinalIgnoreCase))
            {
                return new(SessionCommandOperation.Help) { HelpText = TaskHelp };
            }
            if (tokens.Length == 3 && Revision(tokens[2], true, out var number)
                && number <= DefaultPageSize && string.Equals(tokens[2], number.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
            {
                var numbered = tokens[1].ToLowerInvariant() switch
                {
                    "status" => SessionCommandOperation.TaskStatus,
                    "inspect" => SessionCommandOperation.TaskInspect,
                    "cancel" => SessionCommandOperation.TaskCancel,
                    _ => SessionCommandOperation.Invalid,
                };
                return numbered == SessionCommandOperation.Invalid ? Invalid(TaskHelp)
                    : new(numbered) { TaskNumber = (int)number };
            }
            if (tokens.Length >= 4 && ExactId(tokens[2], out var session) && ExactId(tokens[3], out var task))
            {
                if (tokens.Length == 4 && tokens[1].ToLowerInvariant() is "status" or "inspect")
                {
                    return new(tokens[1].Equals("status", StringComparison.OrdinalIgnoreCase)
                        ? SessionCommandOperation.TaskStatus : SessionCommandOperation.TaskInspect, session)
                    { TaskId = task };
                }
                if (tokens.Length == 8 && tokens[1].Equals("cancel", StringComparison.OrdinalIgnoreCase)
                    && Revision(tokens[4], true, out var revision) && Revision(tokens[5], true, out var taskGeneration)
                    && ExactId(tokens[6], out var question) && Revision(tokens[7], true, out var questionRevision))
                {
                    return new(SessionCommandOperation.TaskCancel, session, taskGeneration)
                    {
                        TaskId = task,
                        TaskRevision = revision,
                        QuestionId = question,
                        QuestionRevision = questionRevision,
                    };
                }
            }
            return Invalid(TaskHelp);
        }
        var nextSelectedSearch = text.StartsWith("session search selected ", StringComparison.OrdinalIgnoreCase)
            && text.EndsWith("\" next", StringComparison.OrdinalIgnoreCase);
        if (nextSelectedSearch) { text = text[..^5]; }
        var quote = text.IndexOf('"', StringComparison.Ordinal);
        SessionName? name = null;
        string? query = null;
        if (quote >= 0)
        {
            var quoted = text[quote..];
            var value = new StringBuilder();
            var closed = false;
            for (var i = 1; i < quoted.Length; i++)
            {
                if (quoted[i] != '"') { value.Append(quoted[i]); continue; }
                if (i + 1 < quoted.Length && quoted[i + 1] == '"') { value.Append('"'); i++; continue; }
                closed = i == quoted.Length - 1;
                break;
            }
            if (!closed || text[quote - 1] != ' ') { return Invalid("Use one final quoted name or search query."); }
            try
            {
                if (text.StartsWith("session search ", StringComparison.OrdinalIgnoreCase))
                {
                    query = value.ToString();
                    _ = new SessionHistorySearch(query);
                }
                else { name = new(value.ToString()); }
            }
            catch (InvalidDataException)
            {
                return Invalid("Use a nonempty quoted name on one line, without leading or trailing spaces, control or format characters. "
                    + "Use NFC Unicode, up to 120 characters and 480 UTF-8 bytes.");
            }
            catch (ArgumentException)
            {
                return Invalid("Use a quoted search of 1-256 characters (up to 512 UTF-8 bytes) with 1-32 distinct words of up to 64 characters each.");
            }
            text = text[..quote].TrimEnd();
        }
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2) { return Invalid("Use session list to see conversations or session help for examples."); }
        var operation = words[1].ToLowerInvariant();
        if (operation is "attachment")
        {
            if (words.Length == 3 && words[2].Equals("help", StringComparison.OrdinalIgnoreCase) && name is null)
            { return new(SessionCommandOperation.Help) { HelpText = AttachmentHelp }; }
            if (words.Length == 4 && words[2].Equals("inspect", StringComparison.OrdinalIgnoreCase)
                && words[3].Equals("selected", StringComparison.OrdinalIgnoreCase) && name is null)
            { return new(SessionCommandOperation.AttachmentInspect) { UseSelectedTarget = true }; }
            if (words.Length == 4 && words[2].Equals("inspect", StringComparison.OrdinalIgnoreCase)
                && name is null && ExactId(words[3], out var attachmentSession)
                && string.Equals(words[3], attachmentSession.ToString("D"), StringComparison.Ordinal))
            { return new(SessionCommandOperation.AttachmentInspect, attachmentSession); }
            return Invalid(AttachmentHelp);
        }
        if (operation is "source")
        {
            if (words.Length == 4 && words[2].Equals("open", StringComparison.OrdinalIgnoreCase)
                && words[3].Equals("selected", StringComparison.OrdinalIgnoreCase) && name is null)
            { return new(SessionCommandOperation.KnowledgeSourceOpen) { UseSelectedTarget = true }; }
            if (words.Length == 4 && words[2].Equals("open", StringComparison.OrdinalIgnoreCase)
                && name is null && ExactId(words[3], out var sourceSession)
                && string.Equals(words[3], sourceSession.ToString("D"), StringComparison.Ordinal))
            { return new(SessionCommandOperation.KnowledgeSourceOpen, sourceSession); }
            return Invalid("Choose an active conversation in Sessions and use session source open selected.");
        }
        if (operation is "search" && words.Length == 3
            && words[2].Equals("selected", StringComparison.OrdinalIgnoreCase) && query is not null)
        {
            return new(SessionCommandOperation.HistorySearch)
            { UseSelectedTarget = true, HistoryQuery = query, NextSelectedPage = nextSelectedSearch };
        }
        if (string.Equals(operation, "search", StringComparison.Ordinal)) { return ParseHistorySearch(words, query); }
        if (operation is "help" && words.Length == 2 && name is null) { return new(SessionCommandOperation.Help); }
        if (operation is "create" && words.Length == 2 && name is not null) { return new(SessionCommandOperation.Create, Name: name); }
        if (operation is "list" && name is null) { return Page(new(SessionCommandOperation.List), words, 2); }
        if (operation is "get" && words.Length == 3 && name is null
            && Revision(words[2], true, out var historyNumber) && historyNumber <= DefaultPageSize
            && string.Equals(words[2], historyNumber.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        { return new(SessionCommandOperation.HistoryGet) { HistoryNumber = (int)historyNumber }; }
        if (words.Length >= 3 && words[2].Equals("selected", StringComparison.OrdinalIgnoreCase))
        {
            if (words.Length == 3 && name is null && operation is "status" or "done" or "resume")
            {
                return new(operation switch
                {
                    "done" => SessionCommandOperation.Done,
                    "resume" => SessionCommandOperation.Resume,
                    _ => SessionCommandOperation.Status,
                })
                { UseSelectedTarget = true };
            }
            if (operation is "rename" && words.Length == 3 && name is not null)
            { return new(SessionCommandOperation.Rename, Name: name) { UseSelectedTarget = true }; }
            if (operation is "history" && name is null && (words.Length == 3
                || words.Length == 4 && words[3].Equals("next", StringComparison.OrdinalIgnoreCase)))
            { return new(SessionCommandOperation.History) { UseSelectedTarget = true, NextSelectedPage = words.Length == 4 }; }
        }
        if (operation is "inspect" && name is null && words.Length is 3 or 4
            && words[2].Equals("selected", StringComparison.OrdinalIgnoreCase))
        {
            if (words.Length == 4 && words[3].ToLowerInvariant() is not ("tasks" or "questions"))
            { return Invalid("Choose tasks or questions for the selected conversation."); }
            return new(SessionCommandOperation.Inspect)
            { UseSelectedTarget = true, PageKind = words.Length == 4 ? words[3].ToLowerInvariant() : "tasks" };
        }
        if (operation is "create") { return Invalid("Put the name in quotes, for example session create \"Travel plans\"."); }
        if (operation is not ("status" or "get" or "history" or "inspect" or "done" or "resume" or "rename"))
        { return Invalid("That session command isn't supported. Use session help for examples."); }
        if (words.Length < 3 || !ExactId(words[2], out var id))
        { return Invalid("Copy the full session ID from session list, including the hyphens. A name won't work here."); }
        if (operation is "status" && words.Length == 3 && name is null) { return new(SessionCommandOperation.Status, id); }
        if (operation is "get" && words.Length == 4 && name is null && ExactId(words[3], out var eventId))
        {
            return new(SessionCommandOperation.HistoryGet, id) { HistoryEventId = eventId };
        }
        if (operation is "history" && name is null)
        {
            var start = 3;
            SessionHistoryCursor? cursor = null;
            if (words.Length > start && words[start].Equals("after", StringComparison.OrdinalIgnoreCase))
            {
                if (words.Length <= start + 1) { return Invalid("Specify generation:snapshot:sequence."); }
                var segments = words[start + 1].Split(':');
                if (segments.Length != 3 || !Revision(segments[0], true, out var revision)
                    || !Revision(segments[1], true, out var snapshot) || !Revision(segments[2], true, out var sequence)
                    || sequence > snapshot)
                {
                    return Invalid("Use the exact returned generation:snapshot:sequence cursor.");
                }
                cursor = new(new(id), new(revision), snapshot, sequence);
                start += 2;
            }
            var page = Page(new(SessionCommandOperation.History, id) { HistoryCursor = cursor }, words, start);
            return page.After is null ? page : Invalid("History requires a generation:snapshot:sequence cursor.");
        }
        if (operation is "inspect" && name is null)
        {
            var start = 3;
            var kind = "tasks";
            if (words.Length > start && words[start].ToLowerInvariant() is "tasks" or "questions")
            {
                kind = words[start++].ToLowerInvariant();
            }
            return Page(new(SessionCommandOperation.Inspect, id) { PageKind = kind }, words, start);
        }
        if (words.Length >= 4 && Revision(words[3], positive: true, out var generation))
        {
            if (operation is "done" or "resume" && words.Length == 4 && name is null)
            {
                return new(operation is "done" ? SessionCommandOperation.Done : SessionCommandOperation.Resume, id, generation);
            }
            if (operation is "rename" && words.Length == 5 && name is not null
                && Revision(words[4], positive: false, out var metadata))
            {
                return new(SessionCommandOperation.Rename, id, generation, metadata, name);
            }
        }
        return Invalid(operation switch
        {
            "rename" => "Use session rename <session-id> <generation> <metadata-revision> \"New name\". Copy the numbers from session list.",
            "done" or "resume" => $"Use session {operation} <session-id> <generation>. Copy both values from session list.",
            "get" => "Use session get <session-id> <event-id>. Copy both IDs from session history.",
            _ => "Use session status selected to check a conversation, or session help for more examples.",
        });

        static SessionCommand Page(SessionCommand command, string[] tokens, int start)
        {
            Guid? after = null;
            var limit = DefaultPageSize;
            if (tokens.Length > start && tokens[start].Equals("after", StringComparison.OrdinalIgnoreCase))
            {
                if (tokens.Length <= start + 1 || !ExactId(tokens[start + 1], out var cursor)) { return Invalid("After 'after', copy the full ID from the previous page."); }
                after = cursor;
                start += 2;
            }
            if (tokens.Length > start && tokens[start].Equals("limit", StringComparison.OrdinalIgnoreCase))
            {
                if (tokens.Length <= start + 1 || !Revision(tokens[start + 1], true, out var count)
                    || count > SessionPage<SessionWorkspaceEntry>.MaximumRecords) { return Invalid("Page size must be 1-50."); }
                limit = (int)count;
                start += 2;
            }
            return tokens.Length == start ? command with { After = after, Limit = limit } : Invalid("Use the next-page command shown in the previous result. Put limit 10 at the end for a smaller page.");
        }
    }

    internal static bool ExactId(string text, out Guid id) =>
        Guid.TryParseExact(text, "D", out id) && id != Guid.Empty;

    private static bool Revision(string text, bool positive, out long value) =>
        long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= (positive ? 1 : 0);
}