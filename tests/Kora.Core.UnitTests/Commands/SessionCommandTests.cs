using System.Text;
using System.Text.Json;

using AwesomeAssertions;

using Kora.Core.Hosting;
using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class SessionCommandTests
{
    private const string Id = "12345678-1234-1234-1234-123456789012";

    [Theory]
    [InlineData("session help", SessionCommandOperation.Help)]
    [InlineData("SESSION HELP", SessionCommandOperation.Help)]
    [InlineData("Nova, session list", SessionCommandOperation.List)]
    [InlineData("Nova session status " + Id, SessionCommandOperation.Status)]
    [InlineData("session inspect " + Id, SessionCommandOperation.Inspect)]
    [InlineData("session create \"Private café \U0001F600\"", SessionCommandOperation.Create)]
    [InlineData("session create \"A \"\"quoted\"\" name\"", SessionCommandOperation.Create)]
    [InlineData("session rename " + Id + " 1 0 \"Same name\"", SessionCommandOperation.Rename)]
    [InlineData("session done " + Id + " 9223372036854775807", SessionCommandOperation.Done)]
    [InlineData("session resume " + Id + " 2", SessionCommandOperation.Resume)]
    [InlineData("Nova, session history " + Id, SessionCommandOperation.History)]
    [InlineData("session history " + Id + " after 2:100:25 limit 50", SessionCommandOperation.History)]
    [InlineData("session get " + Id + " " + Id, SessionCommandOperation.HistoryGet)]
    [InlineData("session source open " + Id, SessionCommandOperation.KnowledgeSourceOpen)]
    [InlineData("Nova, SESSION SOURCE OPEN " + Id, SessionCommandOperation.KnowledgeSourceOpen)]
    public void Exact_commands_parse_without_inference(string input, SessionCommandOperation operation)
    {
        SessionCommand.Parse(input, "Nova")!.Operation.Should().Be(operation);
    }

    [Fact]
    public void Help_preserves_both_permission_and_metrics_syntax()
    {
        SessionCommand.Syntax.Should().Contain(SessionCommand.PermissionSyntax);
        SessionCommand.Syntax.Should().Contain(SessionCommand.MetricsSyntax);
        SessionCommand.Parse("session help", "Nova")!.Operation.Should().Be(SessionCommandOperation.Help);
    }

    [Fact]
    public void Every_operation_has_a_unique_numeric_value()
    {
        Enum.GetValues<SessionCommandOperation>().Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData(SessionCommandOperation.HistorySearch, 21)]
    [InlineData(SessionCommandOperation.RemainingWorkCancel, 58)]
    [InlineData(SessionCommandOperation.PermissionStatus, 59)]
    [InlineData(SessionCommandOperation.PermissionReview, 60)]
    [InlineData(SessionCommandOperation.PermissionConfirm, 61)]
    [InlineData(SessionCommandOperation.PermissionCancel, 62)]
    [InlineData(SessionCommandOperation.Metrics, 63)]
    public void Numeric_contract_preserves_production_operations_and_appends_metrics(
        SessionCommandOperation operation, int value)
    {
        ((int)operation).Should().Be(value);
        var command = JsonSerializer.Deserialize<SessionCommand>("{\"Operation\":" + value + "}")!;
        command.Operation.Should().Be(operation);
        JsonSerializer.Deserialize<SessionCommand>(JsonSerializer.Serialize(command)).Should().Be(command);
    }

    [Theory]
    [InlineData("session metrics " + Id, SessionCommandOperation.Metrics, false)]
    [InlineData("Nova, session metrics " + Id, SessionCommandOperation.Metrics, false)]
    [InlineData("session permission status " + Id, SessionCommandOperation.PermissionStatus, true)]
    [InlineData("Nova, session permission review " + Id + " review-all", SessionCommandOperation.PermissionReview, true)]
    [InlineData("session permission confirm " + Id, SessionCommandOperation.PermissionConfirm, true)]
    [InlineData("Nova, session permission cancel " + Id, SessionCommandOperation.PermissionCancel, true)]
    public void Permission_and_metrics_routes_remain_distinct(
        string input, SessionCommandOperation operation, bool permission)
    {
        var command = SessionCommand.Parse(input, "Nova")!;
        command.Operation.Should().Be(operation);
        command.SessionId.Should().Be(Guid.Parse(Id));
        command.IsPermissionCommand.Should().Be(permission);
    }

    [Theory]
    [InlineData("session list after " + Id + " limit 1", SessionCommandOperation.List, "tasks", 1)]
    [InlineData("session list limit 50", SessionCommandOperation.List, "tasks", 50)]
    [InlineData("session inspect " + Id + " tasks after " + Id + " limit 25", SessionCommandOperation.Inspect, "tasks", 25)]
    [InlineData("session inspect " + Id + " questions limit 50", SessionCommandOperation.Inspect, "questions", 50)]
    [InlineData("SESSION INSPECT " + Id + " QUESTIONS LIMIT 50", SessionCommandOperation.Inspect, "questions", 50)]
    public void Pages_have_exact_cursors_and_bounded_typed_shape(string input, SessionCommandOperation operation, string kind, int limit)
    {
        var command = SessionCommand.Parse(input, "Kora")!;
        command.Operation.Should().Be(operation);
        command.PageKind.Should().Be(kind);
        command.Limit.Should().Be(limit);
        command.After.Should().Be(input.Contains("after", StringComparison.Ordinal) ? Guid.Parse(Id) : null);
    }

    [Theory]
    [InlineData("sessions")]
    [InlineData("session.lock")]
    [InlineData("/lock")]
    [InlineData("sessionx help")]
    [InlineData("show status")]
    public void Unrelated_routes_remain_unclaimed(string input) => SessionCommand.Parse(input, "Kora").Should().BeNull();

    [Theory]
    [InlineData("session")]
    [InlineData("session\tlist")]
    [InlineData("session\nlist")]
    [InlineData("session help extra")]
    [InlineData("session help \"name\"")]
    [InlineData("session create")]
    [InlineData("session create \"\"")]
    [InlineData("session create \" leading\"")]
    [InlineData("session create \"e\u0301\"")]
    [InlineData("session create \"a\u200Bb\"")]
    [InlineData("session create \"unterminated")]
    [InlineData("session create \"name\" extra")]
    [InlineData("session create\"name\"")]
    [InlineData("session create \"name\" \"other\"")]
    [InlineData("session delete " + Id)]
    [InlineData("session status 00000000-0000-0000-0000-000000000000")]
    [InlineData("session status {12345678-1234-1234-1234-123456789012}")]
    [InlineData("session status " + Id + " extra")]
    [InlineData("session done " + Id)]
    [InlineData("session done " + Id + " 0")]
    [InlineData("session done " + Id + " -1")]
    [InlineData("session done " + Id + " +1")]
    [InlineData("session done " + Id + " 9223372036854775808")]
    [InlineData("session done " + Id + " 1 \"name\"")]
    [InlineData("session rename " + Id + " 1 -1 \"name\"")]
    [InlineData("session rename " + Id + " 1 1")]
    [InlineData("session rename " + Id + " 1 1 extra \"name\"")]
    [InlineData("session list after")]
    [InlineData("session list after invalid")]
    [InlineData("session list limit")]
    [InlineData("session list limit 0")]
    [InlineData("session list limit 51")]
    [InlineData("session list limit nope")]
    [InlineData("session list limit 5 after " + Id)]
    [InlineData("session list unknown")]
    [InlineData("session list \"name\"")]
    [InlineData("session inspect " + Id + " approvals")]
    [InlineData("session status \"title\"")]
    [InlineData("session history \"title\"")]
    [InlineData("session history " + Id + " limit 51")]
    [InlineData("session history " + Id + " after 2:10:11")]
    [InlineData("session history " + Id + " after")]
    [InlineData("session history " + Id + " after 1:10:1 after " + Id)]
    [InlineData("session history " + Id + " after 2:10:0")]
    [InlineData("session history " + Id + " after " + Id)]
    [InlineData("session history " + Id + " after -1:10:1")]
    [InlineData("session history " + Id + " after 1:9223372036854775808:1")]
    [InlineData("session get " + Id + " name")]
    [InlineData("session create \"multi\nline\"")]
    [InlineData("session source")]
    [InlineData("session source open")]
    [InlineData("session source link " + Id)]
    [InlineData("session source open 00000000-0000-0000-0000-000000000000")]
    [InlineData("session source open ABCDEFAB-1234-1234-1234-123456789012")]
    [InlineData("session source open {12345678-1234-1234-1234-123456789012}")]
    [InlineData("session source open " + Id + " extra")]
    [InlineData("session source open " + Id + " \"name\"")]
    public void Invalid_or_unsupported_session_input_is_claimed_and_fails_closed(string input)
    {
        var command = SessionCommand.Parse(input, "Kora")!;
        command.Operation.Should().Be(SessionCommandOperation.Invalid);
        command.Error.Should().NotBeNullOrWhiteSpace().And.NotContain(SessionCommand.Syntax);
    }

    [Fact]
    public void SourceOpenerPreservesExactIdentityAndExistingOperationNumbers()
    {
        var command = SessionCommand.Parse("session source open abcdefab-1234-1234-1234-123456789012", "Kora")!;
        command.Operation.Should().Be(SessionCommandOperation.KnowledgeSourceOpen);
        command.SessionId.Should().Be(Guid.Parse("abcdefab-1234-1234-1234-123456789012"));
        command.Name.Should().BeNull();
        ((int)command.Operation).Should().Be(64);
        SessionCommand.Syntax.Should().Contain(SessionCommand.KnowledgeSourceSyntax);
    }

    [Theory]
    [InlineData("session inspect selected", SessionCommandOperation.Inspect)]
    [InlineData("session status selected", SessionCommandOperation.Status)]
    [InlineData("session done selected", SessionCommandOperation.Done)]
    [InlineData("Nova, session resume selected", SessionCommandOperation.Resume)]
    [InlineData("session rename selected \"New label\"", SessionCommandOperation.Rename)]
    [InlineData("session history selected", SessionCommandOperation.History)]
    [InlineData("session history selected next", SessionCommandOperation.History)]
    [InlineData("session search selected \"query\"", SessionCommandOperation.HistorySearch)]
    [InlineData("session search selected \"query\" next", SessionCommandOperation.HistorySearch)]
    [InlineData("Nova, session inspect selected tasks", SessionCommandOperation.Inspect)]
    [InlineData("session inspect selected questions", SessionCommandOperation.Inspect)]
    [InlineData("session source open selected", SessionCommandOperation.KnowledgeSourceOpen)]
    [InlineData("Nova, session attachment inspect selected", SessionCommandOperation.AttachmentInspect)]
    [InlineData("session retention status selected", SessionCommandOperation.RetentionStatus)]
    [InlineData("session retention review keep selected", SessionCommandOperation.RetentionReview)]
    [InlineData("session retention review ordinary selected", SessionCommandOperation.RetentionReview)]
    [InlineData("session retention confirm selected", SessionCommandOperation.RetentionConfirm)]
    [InlineData("session retention cancel selected", SessionCommandOperation.RetentionCancel)]
    public void SelectedWorkFormsCarryNoInventedIdentity(string input, SessionCommandOperation operation)
    {
        var command = SessionCommand.Parse(input, "Nova")!;
        command.Operation.Should().Be(operation);
        command.UseSelectedTarget.Should().BeTrue();
        command.SessionId.Should().BeNull();
        command.Generation.Should().Be(0);
    }

    [Theory]
    [InlineData("confirm session lifecycle", true)]
    [InlineData("Nova, cancel session lifecycle", false)]
    public void LifecycleDecisionsRequireHostHeldReview(string text, bool decision)
    {
        var command = SessionCommand.Parse(text, "Nova")!;
        command.LifecycleDecision.Should().Be(decision);
        command.SessionId.Should().BeNull();
    }

    [Theory]
    [InlineData("session get 1", 1)]
    [InlineData("Nova, session get 25", 25)]
    public void HistoryNumbersRequireHostSnapshot(string text, int number)
    {
        var command = SessionCommand.Parse(text, "Nova")!;
        command.HistoryNumber.Should().Be(number);
        command.HistoryEventId.Should().BeNull();
    }

    [Theory]
    [InlineData("session history selected next", null)]
    [InlineData("session search selected \"one \"\"quoted\"\" word\" next", "one \"quoted\" word")]
    public void SelectedHistoryContinuationPreservesQuery(string text, string? query)
    {
        var command = SessionCommand.Parse(text, "Nova")!;
        command.NextSelectedPage.Should().BeTrue();
        command.HistoryQuery.Should().Be(query);
        command.HistoryCursor.Should().BeNull();
        command.HistorySearchCursor.Should().BeNull();
    }

    [Theory]
    [InlineData("task status 1", SessionCommandOperation.TaskStatus, 1, null)]
    [InlineData("task inspect 25", SessionCommandOperation.TaskInspect, 25, null)]
    [InlineData("Nova, task cancel 2", SessionCommandOperation.TaskCancel, 2, null)]
    [InlineData("confirm task cancel", SessionCommandOperation.TaskCancel, null, true)]
    [InlineData("Nova, cancel task cancel", SessionCommandOperation.TaskCancel, null, false)]
    public void NumberedTaskCommandsRequireHostResolution(string input, SessionCommandOperation operation, int? number, bool? decision)
    {
        var command = SessionCommand.Parse(input, "Nova")!;
        command.Operation.Should().Be(operation);
        command.TaskNumber.Should().Be(number);
        command.TaskCancellationDecision.Should().Be(decision);
        command.SessionId.Should().BeNull();
        command.TaskId.Should().BeNull();
    }

    [Theory]
    [InlineData("session inspect selected approvals")]
    [InlineData("session inspect selected tasks limit 2")]
    [InlineData("session retention review selected keep")]
    [InlineData("session retention confirm selected extra")]
    [InlineData("session retention unknown selected")]
    [InlineData("session retention review unknown selected")]
    [InlineData("task cancel 0")]
    [InlineData("task cancel 26")]
    [InlineData("task cancel 01")]
    [InlineData("task cancel -1")]
    [InlineData("task unknown 1")]
    [InlineData("task cancel 1 extra")]
    [InlineData("confirm task cancel\n")]
    [InlineData("confirm session lifecycle\n")]
    [InlineData("session done selected 1")]
    [InlineData("session resume selected \"name\"")]
    [InlineData("session rename selected")]
    [InlineData("session history selected previous")]
    [InlineData("session history selected next extra")]
    [InlineData("session search selected")]
    [InlineData("session search selected \"\"")]
    [InlineData("session search selected \"word\" next extra")]
    [InlineData("session get 0")]
    [InlineData("session get 26")]
    [InlineData("session get 01")]
    public void SelectedAndNumberedMalformedFormsFailClosed(string input) =>
        SessionCommand.Parse(input, "Nova")!.Operation.Should().Be(SessionCommandOperation.Invalid);

    [Theory]
    [InlineData("Inherit")]
    [InlineData("VisualOnly")]
    [InlineData("Hybrid")]
    [InlineData("VoiceOnly")]
    public void SelectedOutputPreservesOriginalBody(string mode)
    {
        var command = SessionCommand.Parse("Nova, session request output selected " + mode + " --  Original body ", "Nova")!;
        command.Operation.Should().Be(SessionCommandOperation.RequestReview);
        command.UseSelectedTarget.Should().BeTrue();
        command.RequestTaskResponseMode!.Value.ToString().Should().Be(mode);
        command.RequestBody.Should().Be(" Original body ");
        command.SessionId.Should().BeNull();
    }

    [Theory]
    [InlineData("session request output selected Unknown -- body")]
    [InlineData("session request output selected 1 -- body")]
    [InlineData("session request output selected Hybrid")]
    [InlineData("session request output selected Hybrid -- ")]
    [InlineData("session request output selected Hybrid -- password=syntheticvalue123")]
    public void SelectedOutputRequiresValidModeAndOriginalBody(string input) =>
        SessionCommand.Parse(input, "Nova")!.Operation.Should().Be(SessionCommandOperation.Invalid);

    [Fact]
    public void Quoting_unicode_and_whole_input_limits_are_exact()
    {
        var name = new string('x', 120);
        var accepted = SessionCommand.Parse("session create \"" + name + "\"", "Kora")!;
        accepted.Name!.Value.Should().Be(name);
        SessionCommand.Parse("session create \"" + name + "x\"", "Kora")!.Operation.Should().Be(SessionCommandOperation.Invalid);
        SessionCommand.Parse("session create \"\uD800\"", "Kora")!.Operation.Should().Be(SessionCommandOperation.Invalid);
        SessionCommand.Parse("session create \"A \"\"quoted\"\" name\"", "Kora")!.Name!.Value.Should().Be("A \"quoted\" name");
        var input = "session help" + new string(' ', SessionCommand.MaximumInputBytes - 12);
        Encoding.UTF8.GetByteCount(input).Should().Be(SessionCommand.MaximumInputBytes);
        SessionCommand.Parse(input, "Kora")!.Operation.Should().Be(SessionCommandOperation.Help);
        SessionCommand.Parse(input + " ", "Kora")!.Operation.Should().Be(SessionCommandOperation.Invalid);
        SessionCommand.DiscoveryPhrases.Should().Equal("session help", "session list", "session remaining", "show session metrics", "session attachment help", "session request help", "ask this conversation", "session retention help", "session queue cancellation help", "task help", "queue help");
    }

    [Fact]
    public void Complete_serialized_result_has_exact_utf8_bounds_and_truthful_typed_fields()
    {
        var empty = new SessionCommandResult("observed", "");
        var overhead = SessionCommandResult.Serialize(empty).Length;
        var exact = empty with { Message = new string('x', SessionCommand.MaximumResultBytes - overhead) };
        SessionCommandResult.Serialize(exact).Length.Should().Be(SessionCommand.MaximumResultBytes);
        var overflow = () => SessionCommandResult.Serialize(exact with { Message = exact.Message + "x" });
        overflow.Should().Throw<InvalidDataException>().WithMessage("*smaller explicit page*");
        var result = new SessionCommandResult("observed", "No execution inferred.")
        {
            Sessions = [new(Guid.Parse(Id), true, 3, 2, "User label")],
            Tasks = [new(Guid.NewGuid(), Guid.NewGuid(), HostTaskState.Unknown, 4, RequestOrigin.ActivatedVoice)],
            Questions = [new(Guid.NewGuid(), 2, "Pending")],
            Next = Guid.Parse(Id),
        };
        Encoding.UTF8.GetString(SessionCommandResult.Serialize(result)).Should().Contain("\"generation\":3")
            .And.Contain("\"metadataRevision\":2").And.Contain("\"next\":\"" + Id + "\"");
    }
}