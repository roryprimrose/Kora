using AwesomeAssertions;

using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class SessionPermissionCommandTests
{
    private const string Id = "12345678-abcd-1234-1234-123456789012";

    [Theory]
    [InlineData("Kora, SESSION PERMISSION DEFAULT STATUS", SessionCommandOperation.PermissionStatus, null)]
    [InlineData("session permission default review review-all", SessionCommandOperation.PermissionReview, SessionPermissionLevel.ReviewAll)]
    [InlineData("session permission default review model-review", SessionCommandOperation.PermissionReview, SessionPermissionLevel.ModelReview)]
    [InlineData("session permission default review approve-all", SessionCommandOperation.PermissionReview, SessionPermissionLevel.ApproveAll)]
    [InlineData("session permission default confirm", SessionCommandOperation.PermissionConfirm, null)]
    [InlineData("session permission default cancel", SessionCommandOperation.PermissionCancel, null)]
    public void DefaultPermissionGrammarReservesTheNewSessionPreferenceOnly(
        string input, SessionCommandOperation operation, SessionPermissionLevel? level)
    {
        var command = SessionCommand.Parse(input, "Kora")!;
        command.Operation.Should().Be(operation);
        command.PermissionDefault.Should().BeTrue();
        command.IsPermissionCommand.Should().BeTrue();
        command.SessionId.Should().BeNull();
        command.PermissionLevel.Should().Be(level);
    }

    [Theory]
    [InlineData("session permission default")]
    [InlineData("session permission default review")]
    [InlineData("session permission default review always")]
    [InlineData("session permission default unknown")]
    [InlineData("session permission default confirm approve-all")]
    [InlineData("session permission default review approve-all extra")]
    [InlineData("session permission default review approve-all\n")]
    public void MalformedDefaultPermissionNeverFallsThrough(string input)
    {
        SessionCommand.Parse(input, "Kora")!.Operation.Should().Be(SessionCommandOperation.Invalid);
    }

    [Theory]
    [InlineData("session permission help", SessionCommandOperation.Help)]
    [InlineData("Kora, SESSION PERMISSION STATUS " + Id, SessionCommandOperation.PermissionStatus)]
    [InlineData("session permission confirm " + Id, SessionCommandOperation.PermissionConfirm)]
    [InlineData("session permission cancel " + Id, SessionCommandOperation.PermissionCancel)]
    public void Exact_permission_commands_are_reserved(string input, SessionCommandOperation operation)
    {
        var command = SessionCommand.Parse(input, "Kora")!;
        command.Operation.Should().Be(operation);
        command.IsPermissionCommand.Should().Be(operation != SessionCommandOperation.Help);
        if (operation != SessionCommandOperation.Help) { command.SessionId.Should().Be(Guid.Parse(Id)); }
    }

    [Theory]
    [InlineData("review-all", SessionPermissionLevel.ReviewAll)]
    [InlineData("MODEL-REVIEW", SessionPermissionLevel.ModelReview)]
    [InlineData("approve-all", SessionPermissionLevel.ApproveAll)]
    public void Review_has_one_exact_typed_level(string input, SessionPermissionLevel level)
    {
        var command = SessionCommand.Parse("session permission review " + Id + " " + input, "Kora")!;
        command.Operation.Should().Be(SessionCommandOperation.PermissionReview);
        command.PermissionLevel.Should().Be(level);
        command.IsPermissionCommand.Should().BeTrue();
    }

    [Theory]
    [InlineData("session permission")]
    [InlineData("session permission review " + Id)]
    [InlineData("session permission review " + Id + " 2")]
    [InlineData("session permission review " + Id + " always")]
    [InlineData("session permission status 12345678-ABCD-1234-1234-123456789012")]
    [InlineData("session permission status 00000000-0000-0000-0000-000000000000")]
    [InlineData("session permission status " + Id + " approve-all")]
    [InlineData("session permission confirm " + Id + " approve-all")]
    [InlineData("session permission unknown " + Id)]
    [InlineData("session permission review " + Id + " approve-all extra")]
    [InlineData("session permission review " + Id + " approve-all\n")]
    public void Invalid_permission_input_never_falls_through_to_inference(string input)
    {
        var command = SessionCommand.Parse(input, "Kora")!;
        command.Operation.Should().Be(SessionCommandOperation.Invalid);
        command.Error.Should().Be(SessionCommand.PermissionSyntax);
    }

    [Fact]
    public void Complete_input_bound_includes_activation_and_whitespace()
    {
        var text = "Kora, session permission status " + Id;
        var exact = text + new string(' ', SessionCommand.MaximumInputBytes - text.Length);
        SessionCommand.Parse(exact, "Kora")!.Operation.Should().Be(SessionCommandOperation.PermissionStatus);
        SessionCommand.Parse(exact + " ", "Kora")!.Operation.Should().Be(SessionCommandOperation.Invalid);
        SessionCommand.Syntax.Should().Contain(SessionCommand.PermissionSyntax);
    }

    [Theory]
    [InlineData("status selected", SessionCommandOperation.PermissionStatus, null)]
    [InlineData("confirm selected", SessionCommandOperation.PermissionConfirm, null)]
    [InlineData("cancel selected", SessionCommandOperation.PermissionCancel, null)]
    [InlineData("review review-all selected", SessionCommandOperation.PermissionReview, SessionPermissionLevel.ReviewAll)]
    [InlineData("review model-review selected", SessionCommandOperation.PermissionReview, SessionPermissionLevel.ModelReview)]
    [InlineData("review approve-all selected", SessionCommandOperation.PermissionReview, SessionPermissionLevel.ApproveAll)]
    public void SelectedPermissionFormsReserveOneHostSelectedConversation(
        string suffix, SessionCommandOperation operation, SessionPermissionLevel? level)
    {
        var command = SessionCommand.Parse("Kora, session permission " + suffix, "Kora")!;
        command.Operation.Should().Be(operation);
        command.PermissionLevel.Should().Be(level);
        command.UseSelectedTarget.Should().BeTrue();
        command.PermissionDefault.Should().BeFalse();
        command.SessionId.Should().BeNull();
    }
}
