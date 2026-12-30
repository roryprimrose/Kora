using AwesomeAssertions;

using Kora.Application.Documentation;

namespace Kora.Application.UnitTests.Documentation;

public sealed class AssistantSearchDocumentationTests
{
    [Fact]
    public void EmbeddedContentSearchGuideCompletesExactMatchNavigationWithoutExecutionOrRetentionAuthority()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "sessions-window", StringComparison.Ordinal)).Markdown
            .Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\n', ' ');
        guide.Should().Contain("## Find content across conversations")
            .And.Contain("**Search sessions**")
            .And.Contain("**Search titles and content**")
            .And.Contain("`seattl` and `Att` both find `Seattle`")
            .And.Contain("**Clear search** (×) inside the field")
            .And.Contain("Each conversation appears once, even when both its title and content match.")
            .And.Contain("If only the title matches, the conversation opens normally.")
            .And.Contain("The list filters automatically after a short pause.")
            .And.Contain("all accessible retained Active and Done conversations, not just the current list page")
            .And.Contain("Select a matching conversation. Kora checks the original saved source")
            .And.Contain("**Match 1 of N**")
            .And.Contain("**Next match** and **Previous match**, or F3 and Shift+F3")
            .And.Contain("highlights and focuses the first occurrence")
            .And.Contain("A matching question or answer shows its complete original text, rather than treating formatted Markdown positions as original offsets.")
            .And.Contain("Commands and replies can match even when the conversation has no messages.")
            .And.Contain("Typing does not switch or open a conversation.")
            .And.Contain("keeps each conversation's unsent message separate")
            .And.Contain("press Escape in the field or close search to stop searching and clear the results.")
            .And.Contain("This restores your previous filter without changing the selected conversation.")
            .And.Contain("If a saved source changes or disappears, Kora clears stale matches")
            .And.Contain("it never opens a replacement message")
            .And.Contain("If a read fails, that is shown as a failed search, not \"no matches\".")
            .And.Contain("Search does not send or speak text, resume work, approve questions, change history or renew retention.")
            .And.Contain("Query text and matches are not saved, logged or added to model context.");
    }

    [Fact]
    public void EmbeddedAssistantSearchDocumentsExplicitRoleCompleteInspectionAndNoImplicitAuthority()
    {
        var pages = new EmbeddedUserDocumentationProvider().GetPages();
        var commands = pages.CommandGuide();
        commands.Should().Contain("#### Search retained assistant answers explicitly")
            .And.Contain("--role ASSISTANT -- <verbatim query>")
            .And.Contain("All** compatibility")
            .And.Contain("Next keeps the original query, role, source and nonrenewing 60-second expiry")
            .And.Contain("Missing assistant output does not fall back")
            .And.Contain("Nova, conversation search");
        var windows = pages.Single(page => string.Equals(page.Id, "sessions-window", StringComparison.Ordinal)).Markdown;
        windows.Should().Contain("## Search retained assistant answers")
            .And.Contain("complete inert saved answer separately from USER and HOST")
            .And.Contain("**Details**")
            .And.Contain("**Stop search**")
            .And.Contain("**Clear search**")
            .And.Contain("never resumes work or renews retention");
    }
}
