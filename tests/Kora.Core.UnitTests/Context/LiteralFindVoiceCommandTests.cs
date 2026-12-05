using AwesomeAssertions;
using Kora.Core.Context;

namespace Kora.Core.UnitTests.Context;

public sealed class LiteralFindVoiceCommandTests
{
    [Theory]
    [InlineData("Kora, find text  alpha. ", " alpha. ")]
    [InlineData("kora FIND TEXT alpha", "alpha")]
    [InlineData("find text use allow make deny", "use allow make deny")]
    [InlineData("Nova, find text exact", "exact")]
    public void FirstPreservesEveryLiteralCharacter(string input, string literal)
    {
        LiteralFindVoiceCommand.Parse(input, "Nova")!.Should().Be(new LiteralFindVoiceCommand(
            LiteralFindVoiceCommand.Operation.First, literal));
    }

    [Theory]
    [InlineData("Kora, find next match", LiteralFindVoiceCommand.Operation.Next)]
    [InlineData("find previous match", LiteralFindVoiceCommand.Operation.Previous)]
    [InlineData("clear find", LiteralFindVoiceCommand.Operation.Clear)]
    public void NavigationHasNoLiteral(string input, LiteralFindVoiceCommand.Operation action) =>
        LiteralFindVoiceCommand.Parse(input, "Kora")!.Should().Be(new LiteralFindVoiceCommand(action));

    [Theory]
    [InlineData("find text")]
    [InlineData("find text ")]
    [InlineData("find text \rsecret")]
    [InlineData("\tfind text alpha")]
    [InlineData("find text \u202esecret")]
    [InlineData("find next match extra")]
    [InlineData("clear find all")]
    [InlineData("clear find\n")]
    public void MalformedFindIsConsumedWithoutContent(string input) =>
        LiteralFindVoiceCommand.Parse(input, "Kora")!.Should().Be(new LiteralFindVoiceCommand(Action: null));

    [Fact]
    public void OverBoundLiteralIsRejectedWithoutTruncation() =>
        LiteralFindVoiceCommand.Parse("find text " + new string('a', LocalFileRetrievalPolicy.MaximumQueryCharacters + 1),
            "Kora")!.Should().Be(new LiteralFindVoiceCommand(Action: null));

    [Fact]
    public void UnpairedSurrogateIsRejectedWithoutReplacement() =>
        LiteralFindVoiceCommand.Parse("find text " + '\ud800', "Kora")!.Should()
            .Be(new LiteralFindVoiceCommand(Action: null));

    [Theory]
    [InlineData("use find text alpha")]
    [InlineData("make find text alpha")]
    [InlineData("switch this chat to find next match")]
    [InlineData("pin find text alpha")]
    [InlineData("unpin clear find")]
    [InlineData("allow find text alpha")]
    [InlineData("never allow clear find")]
    [InlineData("deny clear find")]
    [InlineData("choose another folder")]
    [InlineData("find something else")]
    public void OtherGrammarIsNotFind(string input) =>
        LiteralFindVoiceCommand.Parse(input, "Kora").Should().BeNull();
}
