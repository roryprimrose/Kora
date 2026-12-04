using AwesomeAssertions;

using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class AnswerReviewVoiceCommandTests
{
    [Theory]
    [InlineData("mark answer reviewed", true)]
    [InlineData("unmark answer reviewed", false)]
    [InlineData("Nova, MARK ANSWER REVIEWED", true)]
    [InlineData("Nova unmark answer reviewed", false)]
    public void ExactPhrasePreservesOnlyTheDeliberateFlag(string input, bool reviewed) =>
        AnswerReviewVoiceCommand.Parse(input, "Nova").Should().Be(new AnswerReviewVoiceCommand(reviewed));

    [Theory]
    [InlineData("mark answer reviewed extra")]
    [InlineData("unmark answer reviewed all")]
    [InlineData("mark answer reviewed.")]
    [InlineData("mark answer reviewed\n")]
    public void MalformedOwnedNamespaceIsReservedWithoutAChoice(string input) =>
        AnswerReviewVoiceCommand.Parse(input, "Kora").Should().Be(new AnswerReviewVoiceCommand(Reviewed: null));

    [Theory]
    [InlineData("")]
    [InlineData("mark answer")]
    [InlineData("review answer")]
    [InlineData("Aria, mark answer reviewed")]
    [InlineData("NovaX mark answer reviewed")]
    public void UnrelatedTextAndOldNameAreNotClaimed(string input) =>
        AnswerReviewVoiceCommand.Parse(input, "Nova").Should().BeNull();

    [Fact]
    public void OversizedChoiceCannotBeRepairedIntoACommand() =>
        AnswerReviewVoiceCommand.Parse("mark answer reviewed".PadRight(1025), "Kora")!.Reviewed.Should().BeNull();
}
