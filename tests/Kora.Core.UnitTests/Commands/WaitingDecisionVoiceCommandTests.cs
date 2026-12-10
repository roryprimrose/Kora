using AwesomeAssertions;

using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class WaitingDecisionVoiceCommandTests
{
    [Theory]
    [InlineData("Kora, waiting decisions", null)]
    [InlineData("waiting decisions!", null)]
    [InlineData("Aria choose waiting decision 2.", 2)]
    public void Exact_list_and_number_commands_keep_the_number(string input, int? number)
    {
        var result = WaitingDecisionVoiceCommand.Parse(input, input.StartsWith("Aria", StringComparison.Ordinal) ? "Aria" : "Kora");
        result.Should().Be(new WaitingDecisionVoiceCommand(number, true));
    }

    [Theory]
    [InlineData("waiting decisions extra")]
    [InlineData("choose waiting decision")]
    [InlineData("choose waiting decision 0")]
    [InlineData("choose waiting decision -1")]
    [InlineData("choose waiting decision 2147483648")]
    [InlineData("choose waiting decision 1 extra")]
    [InlineData("choose waiting decision 1\n")]
    public void Reserved_invalid_input_never_selects(string input) =>
        WaitingDecisionVoiceCommand.Parse(input, "Kora").Should().Be(new WaitingDecisionVoiceCommand(null, false));

    [Fact]
    public void Unrelated_and_named_message_routes_are_not_claimed()
    {
        WaitingDecisionVoiceCommand.Parse("Kora, in Budget review, approve once", "Kora").Should().BeNull();
        WaitingDecisionVoiceCommand.Parse("choose waiting decision " + new string('1', 1024), "Kora")
            .Should().Be(new WaitingDecisionVoiceCommand(null, false));
    }
}
