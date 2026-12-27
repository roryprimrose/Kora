using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Core.Conversation;

namespace Kora.Application.UnitTests.Presentation;

public sealed class ComposerDraftSizeFeedbackTests
{
    [Theory]
    [InlineData("", "Enter a message that isn't blank.")]
    [InlineData(" \t\r\n", "Enter a message that isn't blank.")]
    [InlineData("PRIVATE_MARKER", "Size and format are valid.")]
    [InlineData("\0", "Remove unsupported control or binary content.")]
    public void FeedbackContainsOnlyMetricsAndTruthfulShape(string body, string feedback)
    {
        var result = ComposerDraftSizeFeedback.Format(ConversationText.Measure(body));
        result.Should().StartWith(feedback).And.NotContain("Submit shape:")
            .And.Contain("16384 UTF-8 bytes / 4096 UTF-16 code units")
            .And.Contain("no scalar limit").And.Contain("credential checks");
        result[feedback.Length..].Should().NotContain(feedback).And.NotContain("PRIVATE_MARKER");
    }

    [Fact]
    public void MalformedOversizedAndUnavailableFeedbackIsNotSuccessShaped()
    {
        ComposerDraftSizeFeedback.Format(ConversationText.Measure("\ud800")).Should()
            .StartWith("Malformed Unicode. Replace the invalid text.").And.Contain("count unavailable")
            .And.NotContain("Size and format are valid.");
        ComposerDraftSizeFeedback.Format(ConversationText.Measure(new string('a', 4097))).Should()
            .Contain("4097 UTF-8 bytes; 4097 Unicode scalars").And.StartWith("Draft over limit. Shorten the text.")
            .And.NotContain("Size and format are valid.");
        ComposerDraftSizeFeedback.Format(null).Should().Contain("metrics unavailable").And.NotContain("0 UTF");
    }
}
