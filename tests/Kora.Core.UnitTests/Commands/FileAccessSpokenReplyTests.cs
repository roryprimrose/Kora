using AwesomeAssertions;

using Kora.Core.Authorization.FileAccess;
using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class FileAccessSpokenReplyTests
{
    [Theory]
    [InlineData("Kora, allow once.", FileAccessDecision.AllowOnce, FileAccessSpokenScope.Target)]
    [InlineData("kora allow for this session", FileAccessDecision.AllowSession, FileAccessSpokenScope.Target)]
    [InlineData("Allow always for the parent folder", FileAccessDecision.AllowAlways, FileAccessSpokenScope.ParentFolder)]
    [InlineData("Kora, never allow for the selected folder!", FileAccessDecision.NeverAllow, FileAccessSpokenScope.SelectedFolder)]
    [InlineData("Kora, deny", FileAccessDecision.Deny, FileAccessSpokenScope.Target)]
    public void ExactRepliesCarryDecisionAndScope(string input, FileAccessDecision decision, FileAccessSpokenScope scope)
    {
        FileAccessSpokenReply.Parse(input, "Kora").Should().Be(new FileAccessSpokenReply(decision, scope));
    }

    [Fact]
    public void ChooseAnotherFolderOnlyOpensThePicker()
    {
        FileAccessSpokenReply.Parse("Kora, choose another folder", "Kora")
            .Should().Be(new FileAccessSpokenReply(null, ChooseAnotherFolder: true));
    }

    [Theory]
    [InlineData("allow twice")]
    [InlineData("allow once for the grandparent folder")]
    [InlineData("never allow anything")]
    [InlineData("deny for the parent folder")]
    [InlineData("allow\u0007 once")]
    public void RecognizedButMalformedRepliesAreRefused(string input)
    {
        FileAccessSpokenReply.Parse(input, "Kora").Should().Be(new FileAccessSpokenReply(Decision: null));
    }

    [Fact]
    public void OverlongInputIsRefusedAndUnrelatedInputIsNotClaimed()
    {
        FileAccessSpokenReply.Parse("allow once" + new string(' ', 1020) + "x", "Kora")!.Decision.Should().BeNull();
        FileAccessSpokenReply.Parse("approve once", "Kora").Should().BeNull();
        FileAccessSpokenReply.Parse("Koraallow once", "Kora").Should().BeNull();
        FileAccessSpokenReply.Parse("Kora", "Kora").Should().BeNull();
        FileAccessSpokenReply.FixedPhrases.Should().Contain("never allow");
        ((Action)(() => FileAccessSpokenReply.Parse(null!, "Kora"))).Should().Throw<ArgumentNullException>();
    }
}
