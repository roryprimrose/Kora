using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Core.Authorization;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Interaction.ConversationNotices;
using Kora.Core.Presentation;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Presentation;

public sealed class SessionCommandTextTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
    private static readonly HostRequest Request = new(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()), RequestOrigin.LocalUi);

    [Fact]
    public void Text_and_form_answers_render_labels_channel_offer_and_waiting_notice_without_internal_ids()
    {
        var form = new QuestionSpec("Where should it go?", QuestionKind.Form, [], fields:
            [new("folder", "Folder", QuestionKind.Text, [], 40, 160),
             new("mode", "Mode", QuestionKind.SingleChoice, [new("copy", "Copy"), new("move", "Move")]),
             new("size", "Size", QuestionKind.SingleChoice, [new("s", "Small"), new("l", "Large")])]);
        var offer = new DetailsOfferBinding(Request, new(1), 0, 1, 3, Guid.NewGuid(), new string('a', 64), Guid.NewGuid(),
            Now, Now.AddSeconds(30), Guid.NewGuid());
        var question = Question(form, QuestionStatus.Answered,
            new([], "Use notes", [new("folder", Text: "Notes"), new("mode", Choice: "copy"), new("size"), new("ghost", Choice: "x")]),
            RequestOrigin.LocalUi) with { DetailsOffer = offer };
        var waiting = new HostQuestionKey(Request, new(Guid.NewGuid()), new(2));
        var notice = new ConversationNoticeAuthority(Request, new(1), 2, new(Guid.NewGuid()), Now, null, null, waiting, Now.AddMinutes(1));

        var text = Format(question, notice);

        text.Should().ContainAll("Answer type: Form", "Where should it go?", "Field: Folder\nField: Mode\nField: Size",
            "Answered on screen:\nUse notes\nFolder: Notes\nMode: Copy\nSize: not chosen yet\nghost: x",
            $"More details were offered until {LocalTimeDisplay.Format(offer.ExpiresAt)}.",
            $"Conversation reply waiting for your answer until {LocalTimeDisplay.Format(Now.AddMinutes(1))}.")
            .And.NotContain("Chosen:").And.NotContain("Approval").And.NotContain(offer.Item.ToString("D"))
            .And.NotContain(waiting.QuestionId.Value.ToString("D")).And.NotContain(notice.Turn.Value.ToString("D"))
            .And.NotContain(new string('a', 64)).And.NotContain("LocalUi\nAnswer");
    }

    [Fact]
    public void Pending_draft_and_approval_show_effect_target_and_expiry_without_binding_digests_or_proposal_ids()
    {
        var spec = new QuestionSpec("Pick sizes", QuestionKind.MultipleChoice, [new("s", "Small"), new("l", "Large")], maximum: 2);
        var invocation = new HostRequest(Request.RequestId, Request.SessionId, Request.TaskId, Request.Origin, new(Guid.NewGuid()));
        var binding = new ExactOperationBinding("tool.read", "mcp", "reader", new('1', 64), new('2', 64), new('3', 64),
            new('4', 64), new('5', 64), new('6', 64), new('7', 64), new('8', 64), new('9', 64), new(1),
            new PermissionGrantTarget(PermissionGrantArtifactKind.Tool, null, null));
        var proposal = new HostOperationProposal(invocation, new(Guid.NewGuid()), new(1), binding, HostOperationEffect.BoundedRead, Now);
        var notice = new ConversationNoticeAuthority(Request, new(1), 2, new(Guid.NewGuid()), Now,
            ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome, null, null);

        var text = Format(Question(spec, QuestionStatus.Pending, new(["s", "m"]), null) with { Proposal = proposal }, notice);

        text.Should().ContainAll("Answer type: Choose one or more", "s: Small", "Unsent draft answer:\nChosen: Small, m\n",
            $"Approval: Limited read using tool.read | approval expires {LocalTimeDisplay.Format(Now)}\nTarget: Tool\n",
            "Conversation reply: Finished.")
            .And.NotContain("Answered").And.NotContain(" scope").And.NotContain(new string('1', 64))
            .And.NotContain(new string('9', 64)).And.NotContain(proposal.ProposalId.Value.ToString("D"))
            .And.NotContain(invocation.InvocationId.GetValueOrDefault().Value.ToString("D")).And.NotContain("ProviderOutcome");
    }

    [Fact]
    public void Missing_question_draft_and_notice_are_stated_without_answer_lines()
    {
        var unanswered = Format(Question(new("Name?", QuestionKind.Text, [], maximumTextLength: 20), QuestionStatus.Pending, null, null), null);
        unanswered.Should().Contain("Answer type: Text answer\nName?").And.NotContain("answer:").And.NotContain("Answered")
            .And.NotContain("Conversation reply");
        Format(Question(new("Name?", QuestionKind.Text, [], maximumTextLength: 20), QuestionStatus.Answered, null, RequestOrigin.ActivatedVoice), null)
            .Should().Contain("Name?\nAnswered by voice.");

        var result = new SessionCommandResult("observed", "Task found.")
        { TaskDetails = [new(new(Request, new(1), HostTaskState.IntentRecorded), new(1), "source", false, null)] };
        SessionCommandText.Format(Command(), result).Should().Contain("Source: source (not current)\nNo question recorded for this task.");
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, "on screen")]
    [InlineData(RequestOrigin.ActivatedVoice, "by voice")]
    [InlineData(RequestOrigin.HostSystem, "HostSystem")]
    public void Answer_channels_have_readable_names(RequestOrigin channel, string expected) =>
        SessionCommandText.Channel(channel).Should().Be(expected);

    [Theory]
    [InlineData(PermissionGrantArtifactKind.McpServer, "MCP server")]
    [InlineData(PermissionGrantArtifactKind.Uri, "Web address")]
    [InlineData(PermissionGrantArtifactKind.FileAccess, "File access")]
    [InlineData(PermissionGrantArtifactKind.Program, "Program")]
    public void Approval_targets_have_readable_names(PermissionGrantArtifactKind kind, string expected) =>
        SessionCommandText.Target(kind).Should().Be(expected);

    [Theory]
    [InlineData(ModelTurnOutcome.Succeeded, "Finished")]
    [InlineData(ModelTurnOutcome.Unavailable, "The answer service was unavailable")]
    [InlineData(ModelTurnOutcome.AuthenticationRequired, "Sign-in was needed")]
    [InlineData(ModelTurnOutcome.QuotaExceeded, "A usage limit was reached")]
    [InlineData(ModelTurnOutcome.TimedOut, "Timed out before a result was recorded")]
    [InlineData(ModelTurnOutcome.Cancelled, "Stopped before a result was recorded")]
    [InlineData(ModelTurnOutcome.DeniedEgress, "Blocked")]
    [InlineData(ModelTurnOutcome.Denied, "Blocked")]
    [InlineData(ModelTurnOutcome.Unknown, "Result unknown")]
    public void Conversation_reply_outcomes_have_readable_names(ModelTurnOutcome outcome, string expected) =>
        SessionCommandText.Outcome(outcome).Should().Be(expected);

    [Theory]
    [InlineData(QuestionKind.SingleChoice, "Choose one")]
    [InlineData(QuestionKind.MultipleChoice, "Choose one or more")]
    [InlineData(QuestionKind.Text, "Text answer")]
    [InlineData(QuestionKind.Form, "Form")]
    [InlineData((QuestionKind)99, "99")]
    public void Question_kinds_have_readable_names(QuestionKind kind, string expected) =>
        SessionCommandText.Kind(kind).Should().Be(expected);

    [Theory]
    [InlineData(HostOperationEffect.BoundedRead, "Limited read")]
    [InlineData(HostOperationEffect.BoundedWrite, "Limited write")]
    [InlineData(HostOperationEffect.VoiceOrCallSettings, "Voice or call settings")]
    [InlineData(HostOperationEffect.Prohibited, "Not allowed")]
    [InlineData(HostOperationEffect.Unknown, "Unknown effect")]
    public void Operation_effects_have_readable_names(HostOperationEffect effect, string expected) =>
        SessionCommandText.Effect(effect).Should().Be(expected);

    [Fact]
    public void Empty_list_page_explains_how_to_start_again_without_a_result_message()
    {
        var text = SessionCommandText.Format(new(SessionCommandOperation.List), new("observed", "Sessions found."));

        text.Should().Be("No conversations on this page. Use session list to start again or session create \"Travel plans\" to start a conversation.");
    }

    [Fact]
    public void List_page_shows_named_unnamed_and_unrevised_conversations_and_the_exact_next_page_command()
    {
        var named = new SessionCommandSession(Guid.NewGuid(), true, 2, 3, "Travel plans");
        var unnamed = new SessionCommandSession(Guid.NewGuid(), false, 4, 1, null);
        var bare = new SessionCommandSession(Guid.NewGuid(), true, 1, null, null);
        var next = Guid.NewGuid();

        var text = SessionCommandText.Format(new(SessionCommandOperation.List, Limit: 3),
            new("observed", "Sessions found.") { Sessions = [named, unnamed, bare], Next = next });

        text.Should().Be(string.Join('\n', "Sessions found.",
            $"Travel plans - Active | ID: {named.Id:D} | generation 2 | metadata revision 3",
            $"Unnamed conversation - Done | ID: {unnamed.Id:D} | generation 4 | metadata revision 1",
            $"Active | ID: {bare.Id:D} | generation 1",
            $"Next page: session list after {next:D} limit 3"));
    }

    [Fact]
    public void Inspect_pages_state_empty_pages_and_list_rows_with_the_exact_next_page_command()
    {
        var session = Guid.NewGuid();
        var next = Guid.NewGuid();
        var questions = new SessionCommand(SessionCommandOperation.Inspect, session, Limit: 2) { PageKind = "questions" };
        var tasks = new SessionCommand(SessionCommandOperation.Inspect, session);
        var question = new SessionCommandQuestion(Guid.NewGuid(), 4, "Pending");
        var task = new SessionCommandTask(Guid.NewGuid(), Guid.NewGuid(), HostTaskState.DispatchRecorded, 2, RequestOrigin.LocalUi);

        SessionCommandText.Format(questions, new("observed", "Session found.") { Next = next }).Should().Be(
            $"Session found.\nNo questions on this page.\nNext page: session inspect {session:D} questions after {next:D} limit 2");
        SessionCommandText.Format(questions, new("observed", "Session found.") { Questions = [question] })
            .Should().Be($"Session found.\nQuestion {question.Id:D}: Pending | revision 4");
        SessionCommandText.Format(tasks, new("observed", "Session found.")).Should().Be("Session found.\nNo tasks on this page.");
        SessionCommandText.Format(tasks, new("observed", "Session found.") { Tasks = [task] }).Should().Be(
            $"Session found.\nTask {task.Id:D}: Request sent. No final result recorded yet | revision 2 | LocalUi | request {task.RequestId:D}");
    }

    [Theory]
    [InlineData(HostTaskState.IntentRecorded, "Request received. No start recorded yet")]
    [InlineData(HostTaskState.DispatchRecorded, "Request sent. No final result recorded yet")]
    [InlineData(HostTaskState.Unknown, "Outcome uncertain. Check the conversation before sending again")]
    [InlineData(HostTaskState.Succeeded, "Succeeded")]
    [InlineData(HostTaskState.Interrupted, "Interrupted")]
    public void Task_states_have_readable_names(HostTaskState state, string expected) =>
        SessionCommandText.State(state).Should().Be(expected);

    [Fact]
    public void Approval_without_a_target_omits_the_target_line()
    {
        var spec = new QuestionSpec("Read it?", QuestionKind.SingleChoice, [new("yes", "Yes"), new("no", "No")]);
        var binding = new ExactOperationBinding("tool.read", "mcp", "reader", new('1', 64), new('2', 64), new('3', 64),
            new('4', 64), new('5', 64), new('6', 64), new('7', 64), new('8', 64), new('9', 64), new(1));
        var invocation = new HostRequest(Request.RequestId, Request.SessionId, Request.TaskId, Request.Origin, new(Guid.NewGuid()));
        var proposal = new HostOperationProposal(invocation, new(Guid.NewGuid()), new(1), binding, HostOperationEffect.BoundedWrite, Now);

        var text = Format(Question(spec, QuestionStatus.Pending, null, null) with { Proposal = proposal }, null);

        text.Should().EndWith($"Approval: Limited write using tool.read | approval expires {LocalTimeDisplay.Format(Now)}")
            .And.NotContain("Target:");
    }

    [Theory]
    [InlineData(true, true, false, false, "Retention: Keep. Work hold: observed.\n")]
    [InlineData(false, false, true, true, "Retention: Ordinary. Work hold: not observed. Removed. Purged.\n")]
    public void Retention_status_shows_hold_work_hold_removal_and_purge_without_claiming_cleanup(
        bool perpetual, bool workHold, bool removed, bool purged, string expected)
    {
        var session = Guid.NewGuid();
        var state = new SessionRetentionState(new(session), Now, Now.AddDays(30), Now.AddDays(60), perpetual, purged);
        var observed = new SessionRetentionObservation(state, new(3), 5, workHold) { Removed = removed };

        var text = SessionCommandText.Format(new(SessionCommandOperation.RetentionStatus, session),
            new("observed", "Exact passive retention metadata only.") { Retention = observed });

        text.Should().Be("Checking retention doesn't change the dates or tell you whether cleanup can run.\n"
            + $"Session {session:D} | generation 3 | hold revision 5\n" + expected
            + $"Last activity: {LocalTimeDisplay.Format(Now)}\n"
            + $"Recorded archive date: {LocalTimeDisplay.Format(Now.AddDays(30))} | deletion date: {LocalTimeDisplay.Format(Now.AddDays(60))}");
    }

    [Fact]
    public void Removed_history_page_lists_every_recorded_field_and_the_exact_next_page_command()
    {
        var session = new HostId<SessionIdentity>(Guid.NewGuid());
        var full = Event(session, SessionHistoryKind.Answer, SessionHistoryAvailability.Available) with
        {
            RequestId = Guid.NewGuid(), TaskId = Guid.NewGuid(), SourceId = Guid.NewGuid(), SourceRevision = 4, AuditSequence = 7,
            Baseline = true, Question = "Which size?", Options = [new("s", "Small"), new("l", "Large")], Answer = "Small please",
            Choices = ["s"], TaskState = HostTaskState.Succeeded, Decision = HostInteractionOutcome.Answered,
            QuestionStatus = QuestionStatus.Answered, AnswerChannel = RequestOrigin.ActivatedVoice,
        };
        var gap = Event(session, SessionHistoryKind.Gap, SessionHistoryAvailability.Redacted) with { Sequence = 3 };
        var page = new SessionHistoryPage(session, new(2), true, 9, [full, gap], new(session, new(2), 9, 3));

        var text = SessionCommandText.History(new("observed", "History found.") { History = page }, limit: 10);

        text.Should().Be(string.Join('\n', $"Session {session.Value:D} | recorded events, not proof of external changes.",
            "Removed conversation. Only redacted records remain.",
            $"Answer {full.Id:D} | sequence 1 | generation 2 | Available (earlier history unavailable)",
            $"Request {full.RequestId:D}", $"Task {full.TaskId:D}", $"Source {full.SourceId:D} | revision 4", "Audit record 7",
            "Succeeded", "Decision: Answered", "Question: Answered", "Which size?", "s: Small", "l: Large",
            "Answer channel: ActivatedVoice", "Small please", "s",
            $"Gap {gap.Id:D} | sequence 3 | generation 2 | Redacted",
            $"Next page: session history {session.Value:D} after 2:9:3 limit 10"));
    }

    [Fact]
    public void Numbered_search_pages_report_scan_gaps_and_next_page_guidance_including_removed_empty_pages()
    {
        var session = new HostId<SessionIdentity>(Guid.NewGuid());
        var row = Event(session, SessionHistoryKind.Question, SessionHistoryAvailability.MetadataOnly);
        var live = new SessionHistorySearchPage(session, new(2), false, 9, [row], 12, 1, 2,
            new(new(session, new(2), 9, 1), new string('d', 64)));
        var removed = new SessionHistorySearchPage(session, new(2), true, 9, [], 4, 4, 0, null);

        SessionCommandText.History(new("observed", "Search done.") { HistorySearch = live }, numbered: true).Should().Be(string.Join('\n',
            $"Session {session.Value:D} | recorded events, not proof of external changes.",
            "Searched 12 records. Gaps: 1. Matching records too large to show: 2.",
            $"1: Question {row.Id:D} | sequence 1 | generation 2 | MetadataOnly",
            "Use session get <number> for one event from this unchanged page.",
            "A next page is available. Repeat the same search with next after the closing quote."));
        SessionCommandText.History(new("observed", "Search done.") { HistorySearch = removed }, numbered: true).Should().Be(string.Join('\n',
            $"Session {session.Value:D} | recorded events, not proof of external changes.",
            "Removed conversation. Only redacted records remain.",
            "Searched 4 records. Gaps: 4. Matching records too large to show: 0.",
            "No events on this page.", "No next page."));
    }

    [Fact]
    public void Numbered_history_page_numbers_events_and_points_to_selected_next()
    {
        var session = new HostId<SessionIdentity>(Guid.NewGuid());
        var row = Event(session, SessionHistoryKind.Task, SessionHistoryAvailability.Available) with { TaskState = HostTaskState.Unknown };
        var page = new SessionHistoryPage(session, new(2), false, 5, [row], new(session, new(2), 5, 1));

        SessionCommandText.History(new("observed", "History found.") { History = page }, numbered: true).Should().Be(string.Join('\n',
            $"Session {session.Value:D} | recorded events, not proof of external changes.",
            $"1: Task {row.Id:D} | sequence 1 | generation 2 | Available",
            "Outcome uncertain. Check the conversation before sending again",
            "Use session get <number> for one event from this unchanged page.",
            "A next page is available. Use session history selected next."));
    }

    [Fact]
    public void Single_numbered_event_has_no_number_or_paging_guidance()
    {
        var session = new HostId<SessionIdentity>(Guid.NewGuid());
        var row = Event(session, SessionHistoryKind.Decision, SessionHistoryAvailability.Available) with { Decision = HostInteractionOutcome.Cancelled };

        SessionCommandText.History(new("observed", "Event found.") { HistoryEvent = row }, numbered: true).Should().Be(string.Join('\n',
            $"Session {session.Value:D} | recorded events, not proof of external changes.",
            $"Decision {row.Id:D} | sequence 1 | generation 2 | Available", "Decision: Cancelled"));
    }

    private static SessionHistoryEvent Event(HostId<SessionIdentity> session, SessionHistoryKind kind, SessionHistoryAvailability availability) =>
        new(Guid.NewGuid(), session, 1, new(2), kind, availability, null, null, null, 0, new string('a', 64), null, false,
            null, [], null, [], null, null, null, null);

    private static HostQuestionRecord Question(QuestionSpec spec, QuestionStatus status, QuestionAnswer? draft, RequestOrigin? channel) =>
        new(new(Request, new(Guid.NewGuid()), new(1)), spec, new(1), Now.AddMinutes(1), status, draft, channel);

    private static SessionCommand Command() => new(SessionCommandOperation.TaskInspect, Request.SessionId.Value) { TaskId = Request.TaskId.Value };

    private static string Format(HostQuestionRecord question, ConversationNoticeAuthority? notice)
    {
        var result = new SessionCommandResult("observed", "Task found.")
        {
            TaskDetails = [new(new(Request, new(2), HostTaskState.DispatchRecorded), new(1), "source", true, question)
                { ConversationNotice = notice }],
        };
        return SessionCommandText.Format(Command(), result);
    }
}
