using AwesomeAssertions;

using Kora.Application.Diagnostics;

namespace Kora.Application.UnitTests.Diagnostics;

public sealed class ExceptionReportVoiceCommandTests
{
    [Theory]
    [InlineData("exception report check", ExceptionReportVoiceCommand.Operation.Check, null)]
    [InlineData("exception report open new issue", ExceptionReportVoiceCommand.Operation.OpenNew, null)]
    [InlineData("exception report open issue 12", ExceptionReportVoiceCommand.Operation.OpenExisting, 12)]
    [InlineData("exception report confirm", ExceptionReportVoiceCommand.Operation.Confirm, null)]
    [InlineData("exception report cancel", ExceptionReportVoiceCommand.Operation.Cancel, null)]
    public void Exact_operations_accept_current_name_and_terminal_punctuation(
        string phrase, ExceptionReportVoiceCommand.Operation operation, int? number)
    {
        foreach (var input in new[] { phrase, "Nova, " + phrase + "!", "Kora " + phrase.ToUpperInvariant() })
        {
            var command = ExceptionReportVoiceCommand.Parse(input, "Nova");
            command.Should().Be(new ExceptionReportVoiceCommand(operation, number));
        }
    }

    [Theory]
    [InlineData("exception report")]
    [InlineData("exception report check now")]
    [InlineData("exception report open issue 0")]
    [InlineData("exception report open issue -1")]
    [InlineData("exception report open issue 2147483648")]
    [InlineData("exception report open issue 12 extra")]
    [InlineData("exception report open issue")]
    [InlineData("exception report\nconfirm")]
    public void Reserved_invalid_input_never_falls_through(string input) =>
        ExceptionReportVoiceCommand.Parse(input, "Kora")!.Action.Should().BeNull();

    [Fact]
    public void Excessive_reserved_input_is_rejected_and_other_commands_are_not_captured()
    {
        ExceptionReportVoiceCommand.Parse("exception report " + new string('x', 1024), "Kora")!.Action.Should().BeNull();
        ExceptionReportVoiceCommand.Parse("Kora, find text exception report", "Kora").Should().BeNull();
        ExceptionReportVoiceCommand.Parse("Koran exception report check", "Kora").Should().BeNull();
        ExceptionReportVoiceCommand.Parse("", "Kora").Should().BeNull();
    }
}
