using AwesomeAssertions;
using Kora.Core.Commands;
using Kora.Core.Network.ExternalBrowser;

namespace Kora.Core.UnitTests.Network;

public sealed class ExternalBrowserVoiceCommandTests
{
    [Theory]
    [InlineData("Kora, review external browser", ExternalBrowserVoiceCommand.Operation.Review)]
    [InlineData("Nova confirm external browser.", ExternalBrowserVoiceCommand.Operation.Confirm)]
    [InlineData("cancel external browser!", ExternalBrowserVoiceCommand.Operation.Cancel)]
    [InlineData(" Kora CANCEL EXTERNAL BROWSER? ", ExternalBrowserVoiceCommand.Operation.Cancel)]
    public void ExactCommandsRespectCurrentAndPermanentNames(string text, ExternalBrowserVoiceCommand.Operation expected) =>
        ExternalBrowserVoiceCommand.Parse(text, "Nova")!.Action.Should().Be(expected);

    [Theory]
    [InlineData("open https://example.com/")]
    [InlineData("please review external browser")]
    [InlineData("answer question")]
    [InlineData("hear then answer")]
    [InlineData("cancel question")]
    [InlineData("Kora")]
    public void OtherRequestsCannotOpenAnExternalBrowser(string text) =>
        ExternalBrowserVoiceCommand.Parse(text, "Kora").Should().BeNull();

    [Theory]
    [InlineData("review external browser https://example.com/")]
    [InlineData("confirm external browser twice")]
    [InlineData("cancel external browser\n")]
    public void AdditionalContentIsNotAnExactCommand(string text) =>
        ExternalBrowserVoiceCommand.Parse(text, "Kora")!.Action.Should().BeNull();

    [Fact]
    public void OversizeCommandIsRefusedAndQuestionPhrasesRemainDisjoint()
    {
        ExternalBrowserVoiceCommand.Parse("review external browser " + new string('x', 1024), "Kora")!.Action.Should().BeNull();
        ExternalBrowserVoiceCommand.FixedPhrases.Concat(QuestionVoiceCommand.FixedPhrases).Should().OnlyHaveUniqueItems();
        foreach (var phrase in ExternalBrowserVoiceCommand.FixedPhrases)
        { ExternalBrowserVoiceCommand.Parse(phrase, "Kora")!.Action.Should().NotBeNull(); }
    }
}
