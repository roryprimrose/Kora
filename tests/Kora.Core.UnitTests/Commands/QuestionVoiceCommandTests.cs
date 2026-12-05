using AwesomeAssertions;
using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class QuestionVoiceCommandTests
{
    [Theory]
    [InlineData("Kora, answer question", QuestionVoiceCommand.Operation.Answer)]
    [InlineData("Nova hear then answer.", QuestionVoiceCommand.Operation.HearThenAnswer)]
    [InlineData("cancel question!", QuestionVoiceCommand.Operation.Cancel)]
    [InlineData("  Kora CANCEL QUESTION?  ", QuestionVoiceCommand.Operation.Cancel)]
    [InlineData("Kora, submit answer", QuestionVoiceCommand.Operation.SubmitAnswer)]
    public void ExactQuestionCommandsRespectActivationNames(string text, QuestionVoiceCommand.Operation expected) =>
        QuestionVoiceCommand.Parse(text, "Nova")!.Action.Should().Be(expected);

    [Theory]
    [InlineData("")]
    [InlineData("Kora")]
    [InlineData("Koran answer question")]
    [InlineData("answer this question")]
    [InlineData("deny")]
    public void OtherRequestsAreNotQuestionCommands(string text) =>
        QuestionVoiceCommand.Parse(text, "Kora").Should().BeNull();

    [Theory]
    [InlineData("answer question extra")]
    [InlineData("hear then answer everything")]
    [InlineData("cancel question\t")]
    [InlineData("submit answer extra")]
    public void MalformedQuestionCommandsAreReservedButRefused(string text) =>
        QuestionVoiceCommand.Parse(text, "Kora")!.Action.Should().BeNull();

    [Fact]
    public void OversizedQuestionCommandIsRefused() =>
        QuestionVoiceCommand.Parse("answer question " + new string('x', 1024), "Kora")!.Action.Should().BeNull();
}
