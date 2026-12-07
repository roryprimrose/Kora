using AwesomeAssertions;
using Kora.Application.Documentation;

namespace Kora.Application.UnitTests.Documentation;

public sealed class FolderAnswerGuideTests
{
    [Fact]
    public void GuideExplainsCompleteReviewedOperationAndUnavailableEnablementWithoutRegistrationDependency()
    {
        var guide = new EmbeddedUserDocumentationProvider().GetPages()
            .Single(page => string.Equals(page.Id, "folder-answers", StringComparison.Ordinal)).Markdown;
        guide.Should().Contain("32 immediate files").And.Contain("1 MiB").And.Contain("256 KiB")
            .And.Contain("Review folder excerpts for this question")
            .And.Contain("Confirm: answer locally using only these reviewed folder excerpts")
            .And.Contain("Show exact folder answer citation")
            .And.Contain("32,768-byte").And.Contain("eight excerpts").And.Contain("16 KiB")
            .And.Contain("Review only chosen folder excerpts").And.Contain("None is selected")
            .And.Contain("User-selected scope only").And.Contain("whole immutable file")
            .And.Contain("does not renew").And.Contain("shared LocalOnly source-use policy")
            .And.Contain("no model invocation").And.Contain("Citation identity is verified, not semantic truth")
            .And.Contain("immutable, volatile snapshot").And.Contain("not a named knowledge source")
            .And.Contain("actual provider work and asynchronous lease disposal")
            .And.Contain("No tools, hosted fallback").And.Contain("no model invocation");
        guide.Should().Contain("answer folder question").And.Contain("choose folder excerpts 1,3")
            .And.Contain("confirm folder answer").And.Contain("cancel folder answer")
            .And.Contain("No excerpt is chosen implicitly").And.Contain("source text and the answer are not saved")
            .And.Contain("does not speak the path, question, excerpts or answer").And.Contain("generic");
    }
}
