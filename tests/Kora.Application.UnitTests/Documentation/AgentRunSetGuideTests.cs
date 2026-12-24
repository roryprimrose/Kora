using AwesomeAssertions;

using Kora.Application.Agents;
using Kora.Application.Documentation;

namespace Kora.Application.UnitTests.Documentation;

public sealed class AgentRunSetGuideTests
{
    [Fact]
    public void EmbeddedGuideDocumentsOnlyAvailableCompleteOperationAndEveryCommandParses()
    {
        var page = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(item => string.Equals(item.Id, "independent-agent-runs", StringComparison.Ordinal));
        page.Title.Should().Be("Independent local agent runs");
        page.Markdown.Should().Contain("different existing Active conversations")
            .And.Contain("Wait for the first run to finish before confirming the second.")
            .And.Contain("Opening the tab doesn't start either task or create a conversation.")
            .And.Contain("a format 1 or 2 text profile with `tools: none` and `maximum-calls: 0`")
            .And.Contain("separately confirm with **Confirm this exact invocation**")
            .And.Contain("Neither run can use the other's permission, task or answer.")
            .And.Contain("The model may stay busy until it actually stops. A late answer won't appear.")
            .And.Contain("clears both reviews but doesn't stop confirmed work.")
            .And.Contain("`independent agents close` to stop both runs and clear their panels.")
            .And.Contain("Kora does not autosave unsent tasks from these panels.");
        var commands = page.Markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split("```text\n", StringSplitOptions.None)[1]
            .Split("```", StringSplitOptions.None)[0].Split('\n', StringSplitOptions.RemoveEmptyEntries);
        commands.Select(command => AgentRunCommand.Parse(command, "Kora")?.RunSet?.Action)
            .Should().Equal("Open", "Select", "Targets", "NextTargets", "Target", "Source", "Request", "Review",
                "Resolve", "Invoke", "Status", "Stop", "Close");
    }
}
