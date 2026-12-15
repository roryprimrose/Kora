using AwesomeAssertions;
using Kora.Core.Context;

namespace Kora.Core.UnitTests.Context;

public sealed class PickerOpenerCommandTests
{
    [Theory]
    [InlineData("attach a file", PickerOpenerCommand.Operation.AttachFile)]
    [InlineData("export this answer", PickerOpenerCommand.Operation.ExportAnswer)]
    [InlineData("register skill folder", PickerOpenerCommand.Operation.RegisterSkillFolder)]
    [InlineData("register knowledge folder", PickerOpenerCommand.Operation.RegisterKnowledgeFolder)]
    public void ParseAcceptsOnlyTheExactContentFreeOpener(string phrase, PickerOpenerCommand.Operation action)
    {
        PickerOpenerCommand.Parse(phrase)!.Action.Should().Be(action);
        PickerOpenerCommand.Parse(phrase + @" C:\private\source")!.Action.Should().BeNull();
    }

    [Fact]
    public void FormerEvidencePickerIsNotAdvertisedAndCannotFallThrough()
    {
        PickerOpenerCommand.FixedPhrases.Should().NotContain("export evidence page");
        PickerOpenerCommand.Parse("export evidence page")!.Action.Should().BeNull();
        PickerOpenerCommand.Parse("export evidence page here")!.Action.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("attach files")]
    [InlineData("export answer")]
    [InlineData("REGISTER SKILL FOLDER")]
    [InlineData("use register knowledge folder")]
    [InlineData("find text attach a file")]
    public void ParseLeavesUnrelatedGrammarUnclaimed(string input) => PickerOpenerCommand.Parse(input).Should().BeNull();
}
