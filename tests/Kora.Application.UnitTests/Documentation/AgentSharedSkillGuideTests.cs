using AwesomeAssertions;
using Kora.Application.Documentation;

namespace Kora.Application.UnitTests.Documentation;

public sealed class AgentSharedSkillGuideTests
{
    [Fact]
    public void EmbeddedGuideDescribesTheWholeOperationAndSeparateAuthorityStages()
    {
        var page = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(item => string.Equals(item.Id, "agent-shared-skill-guidance", StringComparison.Ordinal));
        page.Title.Should().Be("Give a shared skill to an agent");
        page.Markdown.Should().Contain("**Consent to read declared skill Markdown** only if you want Kora to read those files")
            .And.Contain("**Enable this complete skill review once** to allow this version of the skill for this task. This doesn't start the agent.")
            .And.Contain("**Consent to this exact bounded invocation** to start the agent")
            .And.Contain("for one task on this PC")
            .And.Contain("can't run the skill as a program, use tools, start another agent or send the task to an online model.")
            .And.Contain("Use `review agent`, not **Independent local agent runs**.")
            .And.Contain("Kora won't substitute a newer skill or reuse an earlier approval.")
            .And.Contain("Stopping can't undo work already done. Kora doesn't retry automatically.")
            .And.Contain("`agent skill select <displayed name and version>`")
            .And.Contain("`agent skill consent references`")
            .And.Contain("`agent skill enable`")
            .And.Contain("`agent confirm invocation`");
    }
}
