using AwesomeAssertions;

using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class SessionQueueCommandTests
{
    private const string Session = "11111111-1111-1111-1111-111111111111";
    private const string TaskId = "22222222-2222-2222-2222-222222222222";
    private const string Request = "33333333-3333-3333-3333-333333333333";

    [Theory]
    [InlineData("queue list selected", SessionCommandOperation.QueueList, null)]
    [InlineData("Nova, queue status 1", SessionCommandOperation.QueueStatus, 1)]
    [InlineData("queue cancel 10", SessionCommandOperation.QueueCancel, 10)]
    [InlineData("queue remove 2", SessionCommandOperation.QueueRemove, 2)]
    public void NumberedQueueFormsRequireHostHeldIdentity(string text, SessionCommandOperation operation, int? number)
    {
        var command = SessionCommand.Parse(text, "Nova")!;
        command.Operation.Should().Be(operation);
        command.QueueNumber.Should().Be(number);
        command.UseSelectedTarget.Should().Be(number is null);
        command.SessionId.Should().BeNull();
        command.TaskId.Should().BeNull();
    }

    [Theory]
    [InlineData("confirm queue choice", true)]
    [InlineData("Nova, cancel queue choice", false)]
    public void QueueChoiceRequiresAnExactSeparateDecision(string text, bool decision) =>
        SessionCommand.Parse(text, "Nova")!.QueueChoiceDecision.Should().Be(decision);

    [Theory]
    [InlineData("queue status 0")]
    [InlineData("queue cancel 11")]
    [InlineData("queue remove 01")]
    [InlineData("queue status +1")]
    [InlineData("queue status 9223372036854775808")]
    [InlineData("queue list 1")]
    [InlineData("queue status selected")]
    [InlineData("queue cancel 1 confirm")]
    [InlineData("queue remove 1 extra")]
    [InlineData("confirm queue choice\n")]
    [InlineData("cancel queue choice\t")]
    public void MalformedNumberedQueueFormsRefuse(string text) =>
        SessionCommand.Parse(text, "Nova")!.Operation.Should().Be(SessionCommandOperation.Invalid);

    [Theory]
    [InlineData("queue help", SessionCommandOperation.Help)]
    [InlineData("queue list " + Session, SessionCommandOperation.QueueList)]
    [InlineData("queue status " + Session + " " + TaskId, SessionCommandOperation.QueueStatus)]
    [InlineData("queue cancel " + Session + " 1 5 " + TaskId + " 1", SessionCommandOperation.QueueCancel)]
    [InlineData("queue remove " + Session + " 1 5 " + TaskId + " 1", SessionCommandOperation.QueueRemove)]
    [InlineData("queue clear " + Session + " 1 5 confirm", SessionCommandOperation.QueueClear)]
    [InlineData("queue pause-status " + Session, SessionCommandOperation.QueuePauseStatus)]
    public void Exact_queue_grammar_is_deterministic_without_inference(string input, SessionCommandOperation operation)
    {
        var command = SessionCommand.Parse(input, "Kora")!;
        command.Operation.Should().Be(operation);
    }

    [Theory]
    [InlineData("queue")]
    [InlineData("queue list")]
    [InlineData("queue list friendly-name")]
    [InlineData("queue status " + Session + " unknown")]
    [InlineData("queue dispatch " + Session + " 0 0")]
    [InlineData("queue dispatch " + Session + " 1 -1")]
    [InlineData("queue clear " + Session + " 1 0")]
    [InlineData("queue clear " + Session + " 1 0 yes")]
    [InlineData("queue cancel " + Session + " 1 0 unknown 1")]
    [InlineData("queue remove " + Session + " 1 0 " + TaskId + " 0")]
    [InlineData("queue enqueue " + Session + " 1 0 unknown " + TaskId + " version")]
    [InlineData("queue enqueue " + Session + " 1 0 " + Request + " unknown version")]
    [InlineData("queue enqueue " + Session + " 1 0 " + Request + " " + TaskId + " shell")]
    [InlineData("queue enqueue " + Session + " 1 0 " + Request + " " + TaskId + " version before " + Request)]
    [InlineData("queue enqueue " + Session + " 1 0 " + Request + " " + TaskId + " version after unknown")]
    [InlineData("queue enqueue " + Session + " 1 0 " + Request + " " + TaskId + " version extra")]
    [InlineData("queue list " + Session + "\n")]
    [InlineData("queue replace " + Session + " 1 0")]
    [InlineData("queue pause " + Session + " 1 0")]
    [InlineData("queue pause " + Session + " 1 0 " + Request + " -1")]
    [InlineData("queue pause " + Session + " 1 0 " + Request + " 9223372036854775808")]
    [InlineData("queue resume " + Session + " 1 0 unknown 0")]
    [InlineData("queue resume " + Session + " 1 0 00000000-0000-0000-0000-000000000000 0")]
    [InlineData("queue pause " + Session + " 1 0 " + Request + " 0 extra")]
    [InlineData("queue pause-status " + Session + " extra")]
    [InlineData("queue enqueue " + Session + " 1 0 " + Request + " " + TaskId + " version")]
    [InlineData("Kora, queue enqueue " + Session + " 1 0 " + Request + " " + TaskId + " version after " + Request)]
    [InlineData("queue dispatch " + Session + " 1 5")]
    [InlineData("queue pause " + Session + " 1 5 " + Request + " 0")]
    [InlineData("Kora, queue resume " + Session + " 1 5 " + Request + " 2")]
    public void Unavailable_effects_names_stale_revisions_and_ambiguous_confirmation_are_rejected(string input) =>
        SessionCommand.Parse(input, "Kora")!.Operation.Should().Be(SessionCommandOperation.Invalid);

    [Fact]
    public void Oversized_queue_input_is_not_truncated_into_a_committed_request() =>
        SessionCommand.Parse("queue " + new string('x', SessionCommand.MaximumInputBytes), "Kora")!.Operation
            .Should().Be(SessionCommandOperation.Invalid);

    [Fact]
    public void Assistant_prefix_requires_a_complete_current_name_and_explicit_boundary()
    {
        SessionCommand.Parse("Kora", "Kora").Should().BeNull();
        SessionCommand.Parse("KoraX", "Kora").Should().BeNull();
        SessionCommand.Parse("Kora queue help", "Kora")!.Operation.Should().Be(SessionCommandOperation.Help);
    }
}
