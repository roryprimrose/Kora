using AwesomeAssertions;
using Kora.Core.Context;

namespace Kora.Core.UnitTests.Context;

public sealed class ClipboardQuestionVoiceCommandTests
{
    [Theory]
    [InlineData("Kora, clipboard question review!", ClipboardQuestionVoiceCommand.Operation.Review)]
    [InlineData("Nova clipboard question confirm.", ClipboardQuestionVoiceCommand.Operation.Confirm)]
    [InlineData("clipboard question cancel", ClipboardQuestionVoiceCommand.Operation.Cancel)]
    public void SeparateReviewConfirmAndCancelParse(string text, ClipboardQuestionVoiceCommand.Operation operation) =>
        ClipboardQuestionVoiceCommand.Parse(text, "Nova")!.Action.Should().Be(operation);

    [Fact]
    public void QuestionBodyIsLiteralIncludingPunctuationAndWhitespace()
    {
        var parsed = ClipboardQuestionVoiceCommand.Parse("Kora, clipboard question   What does this mean?!  ", "Kora")!;
        parsed.Action.Should().Be(ClipboardQuestionVoiceCommand.Operation.Question);
        parsed.Question.Should().Be("  What does this mean?!  ");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Kora")]
    [InlineData("preview clipboard")]
    [InlineData("use this chat to clipboard question review")]
    public void OtherFamiliesAreNotCaptured(string text) =>
        ClipboardQuestionVoiceCommand.Parse(text, "Kora").Should().BeNull();

    [Theory]
    [InlineData("clipboard question")]
    [InlineData("clipboard question  ")]
    [InlineData("clipboard question review\t")]
    [InlineData("clipboard question password=synthetic-value123")]
    public void InvalidLiteralIsRefusedWithoutRepair(string text) =>
        ClipboardQuestionVoiceCommand.Parse(text, "Kora")!.Action.Should().BeNull();

    [Fact]
    public void OversizedQuestionIsRejectedWithoutTruncation() =>
        ClipboardQuestionVoiceCommand.Parse("clipboard question " + new string('x', 4097), "Kora")!.Action.Should().BeNull();

    [Fact]
    public void MalformedUnicodeIsRejectedWithoutReplacement() =>
        ClipboardQuestionVoiceCommand.Parse("clipboard question " + (char)0xd800, "Kora")!.Action.Should().BeNull();
}
