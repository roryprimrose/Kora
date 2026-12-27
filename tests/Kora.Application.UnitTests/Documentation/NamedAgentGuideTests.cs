using AwesomeAssertions;

using Kora.Application.Documentation;

namespace Kora.Application.UnitTests.Documentation;

public sealed class NamedAgentGuideTests
{
    [Fact]
    public void EmbeddedGuideDescribesCompletionRatherThanSourcePreparation()
    {
        var pages = new EmbeddedUserDocumentationProvider().GetPages();
        var commands = pages.CommandGuide();
        commands.Should().Contain("agent invoke \"Exact readable name\" <original task>")
            .And.Contain("agent conversation <displayed conversation name>")
            .And.Contain("agent confirm invocation").And.Contain("joins owned work");
        var guide = pages.Single(item => string.Equals(item.Id, "tools-and-built-in-skills", StringComparison.Ordinal)).Markdown;
        guide.Should().Contain("The command fills in the file and task for review. **It doesn't run the agent.**")
            .And.Contain("Give separate consent for any instructions or shared skill.")
            .And.Contain("Choose **Consent to this exact bounded invocation** or use `agent confirm invocation` to start one run.")
            .And.Contain("Check **Sessions** for the answer or status in the conversation you selected.")
            .And.Contain("Confirming on screen doesn't turn a spoken request into a typed one.")
            .And.Contain("**Cancelling** means the work hasn't finished stopping. A late answer won't be saved as a success.");
    }
}
