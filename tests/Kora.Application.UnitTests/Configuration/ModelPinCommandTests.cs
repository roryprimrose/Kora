using AwesomeAssertions;
using Kora.Application.Configuration;

namespace Kora.Application.UnitTests.Configuration;

public sealed class ModelPinCommandTests
{
    [Theory]
    [InlineData("Kora, pin Sonnet 5.5", true, "sonnet 5.5")]
    [InlineData("pin  gpt 5.", true, "gpt 5")]
    [InlineData("Unpin claude opus 5?", false, "claude opus 5")]
    public void PinPhrasesCarryTheSpokenName(string input, bool pin, string name) =>
        ModelPinCommand.Parse(input, "Kora").Should().Be(new ModelPinCommand(pin, name));

    [Theory]
    [InlineData("pin")]
    [InlineData("unpin")]
    [InlineData("pinned models")]
    [InlineData("spin sonnet")]
    [InlineData("pin sonnet\u0007")]
    public void OtherInputIsLeftForOtherCommands(string input) => ModelPinCommand.Parse(input, "Kora").Should().BeNull();
}
