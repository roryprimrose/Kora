using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Core.Authorization;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Interaction.ConversationNotices;
using Kora.Core.Presentation;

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
