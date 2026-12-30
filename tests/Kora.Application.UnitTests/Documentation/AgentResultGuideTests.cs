using AwesomeAssertions;

using Kora.Application.Documentation;

namespace Kora.Application.UnitTests.Documentation;

public sealed class AgentResultGuideTests
{
    [Fact]
    public void AgentResultGuideIsEmbeddedLinkedAndSeparatesObservationFromRecoveryAuthority()
    {
        var pages = new EmbeddedUserDocumentationProvider().GetPages();
        pages.Single(page => string.Equals(page.Id, "readme", StringComparison.Ordinal)).Markdown
            .Should().Contain("(agent-results.md)");
        var guide = pages.Single(page => string.Equals(page.Id, "agent-results", StringComparison.Ordinal));
        guide.Title.Should().Be("Check an agent result");
        guide.Markdown.Should().Contain("`open observed result <presented name>`")
            .And.Contain("`open observed result application.get_version message 1 result 1`")
            .And.Contain("Only the six built-in read-only tools support these links.")
            .And.Contain("the tool's original data and the time it was collected")
            .And.Contain("isn't the agent's explanation or a check of the current state")
            .And.Contain("Kora can't recreate a missing result from the answer.")
            .And.Contain("Opening it doesn't run the tool again, resume work, extend storage time or replace unsent text.")
            .And.Contain("You can't copy, export, play aloud or send the result to a model from this view.")
            .And.Contain("No assistant answer was produced")
            .And.Contain("**Unknown** or **Unconfirmed**")
            .And.Contain("Check the original conversation before starting another run.")
            .And.Contain("Kora doesn't retry automatically.")
            .And.Contain("Give separate permission for any instructions or shared skill")
            .And.Contain("choose **Consent to this exact bounded invocation** once")
            .And.Contain("It does not rewrite the original failed task or reuse its confirmation.");
    }
}
