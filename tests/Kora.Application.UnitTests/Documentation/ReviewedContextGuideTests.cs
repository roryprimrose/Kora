using AwesomeAssertions;

using Kora.Application.Documentation;

namespace Kora.Application.UnitTests.Documentation;

public sealed class ReviewedContextGuideTests
{
    [Fact]
    public void EmbeddedMixedContextGuideDescribesCompleteOperationAndUnavailableBoundaries()
    {
        var page = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(item => string.Equals(item.Id, "reviewed-context", StringComparison.Ordinal));
        page.Title.Should().Be("Review history, an instruction and session memories for one answer");
        page.Markdown.Should().Contain("Confirm ONE local-only tool-free answer")
            .And.Contain("32768 UTF-8").And.Contain("16 evidence items")
            .And.Contain("single-use").And.Contain("two minutes").And.Contain("quiescent")
            .And.Contain("device-profile memory").And.Contain("model memory writes");
        page.Markdown.Should().Contain("OVER BUDGET").And.Contain("Omit this whole contribution and review again")
            .And.Contain("fresh complete review").And.Contain("Required contributions cannot be omitted")
            .And.Contain("original two-minute source deadline");
        page.Markdown.Should().Contain("Reply to this answer").And.Contain("Confirm ONE local-only reply")
            .And.Contain("60 seconds").And.Contain("Cancel reply").And.Contain("memory-only composer")
            .And.Contain("reply to latest answer <body>").And.Contain("confirm answer reply")
            .And.Contain("cancel answer reply").And.Contain("older answer").And.Contain("never reads, writes or clears")
            .And.Contain("silently sending the follow-up alone");
        page.Markdown.Should().Contain("Context submitted for this answer").And.Contain("Unknown")
            .And.Contain("Complete original capture does not mean all current sources are retained or usable")
            .And.Contain("Unknown / not recorded").And.Contain("no instruction file, catalogue or body is read");
        page.Markdown.Should().Contain("context answer open").And.Contain("context history 1,3")
            .And.Contain("context memories 2,4").And.Contain("context instruction 1")
            .And.Contain("context question <body>").And.Contain("review context answer")
            .And.Contain("confirm context answer").And.Contain("cancel context answer")
            .And.Contain("omit context item <n>").And.Contain("cannot be confirmed by voice")
            .And.Contain("never speaks source bodies or your question")
            .And.Contain("installed and running").And.NotContain("outside explicitly admitted evaluation");
        page.Markdown.Should().Contain("context advisory open").And.Contain("original channel")
            .And.Contain("original 60-second binding").And.Contain("An answer is not guaranteed")
            .And.NotContain("There is no spoken ordinal shortcut");
    }
}
