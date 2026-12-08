using AwesomeAssertions;

using Kora.Application.Documentation;

namespace Kora.Application.UnitTests.Documentation;

public sealed class ConversationNoticesGuideTests
{
    [Fact]
    public void GuidePreservesExactInspectionAndUnavailableEffects()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "conversation-notices", StringComparison.Ordinal)).Markdown;
        guide.Should().Contain("already-open").And.Contain("**Review**").And.Contain("**Dismiss**").And.Contain("**Defer**")
            .And.Contain("cannot answer, approve, retry, dispatch, speak, open a window or take focus")
            .And.Contain("thirty minutes after the original submission").And.Contain("Unknown is never inferred success")
            .And.Contain("Refresh never renews activity or authority").And.Contain("general reminder scheduler");
        guide.Should().Contain("**Read exact result**").And.Contain("**Back to notice**")
            .And.Contain("**Historical**").And.Contain("explicit **Unavailable**")
            .And.Contain("reading history does not Resume").And.Contain("freshly resolved");
        guide.Should().Contain("confirm notice choice").And.Contain("cancel notice choice")
            .And.Contain("sixty seconds").And.Contain("same").And.Contain("never the notice or result body");
        guide.Should().Contain("dismiss selected event").And.Contain("defer selected event")
            .And.Contain("review selected event").And.Contain("local observation time")
            .And.Contain("rejects only that exact notice revision").And.Contain("capped at the original notice deadline")
            .And.Contain("not name matching");
    }
}
