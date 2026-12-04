using AwesomeAssertions;
using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class PromptFormVoiceCommandTests
{
    [Theory]
    [InlineData("prompt form preview", PromptFormVoiceCommand.Operation.Preview, null)]
    [InlineData("Nova, prompt form review!", PromptFormVoiceCommand.Operation.Review, null)]
    [InlineData("Kora prompt form confirm.", PromptFormVoiceCommand.Operation.Confirm, null)]
    [InlineData("PROMPT FORM CANCEL?", PromptFormVoiceCommand.Operation.Cancel, null)]
    [InlineData("prompt form target Exact.Name!", PromptFormVoiceCommand.Operation.Target, "Exact.Name!")]
    public void ExactCommandsPreserveTheLiteralTargetName(string text, PromptFormVoiceCommand.Operation expected, string? name)
    {
        var parsed = PromptFormVoiceCommand.Parse(text, "Nova")!;
        parsed.Action.Should().Be(expected);
        parsed.TargetName.Should().Be(name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Koran prompt form preview")]
    [InlineData("preview prompt")]
    [InlineData("approve once")]
    public void UnrelatedInputIsNotCaptured(string text) => PromptFormVoiceCommand.Parse(text, "Kora").Should().BeNull();

    [Theory]
    [InlineData("prompt form")]
    [InlineData("prompt form preview inline value")]
    [InlineData("prompt form target")]
    [InlineData("prompt form target \u0001")]
    [InlineData("prompt form review\n")]
    public void MalformedCommandsAreReservedAndRefused(string text) =>
        PromptFormVoiceCommand.Parse(text, "Kora")!.Action.Should().BeNull();

    [Fact]
    public void OversizeCommandAndInvalidTargetNameAreRefused()
    {
        PromptFormVoiceCommand.Parse("prompt form " + new string('a', 1024), "Kora")!.Action.Should().BeNull();
        PromptFormVoiceCommand.Parse("prompt form target " + new string('a', 300), "Kora")!.Action.Should().BeNull();
    }
}
