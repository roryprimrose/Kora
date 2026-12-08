using AwesomeAssertions;

using Kora.Core.Commands;
using Kora.Core.Context;

namespace Kora.Core.UnitTests.Commands;

public sealed class SessionMetadataSearchVoiceCommandTests
{
    [Theory]
    [InlineData("search all work metadata", SessionMetadataSearchVoiceCommand.Operation.Search)]
    [InlineData("next all work metadata search", SessionMetadataSearchVoiceCommand.Operation.Next)]
    [InlineData("cancel all work metadata search", SessionMetadataSearchVoiceCommand.Operation.Cancel)]
    [InlineData("clear all work metadata search", SessionMetadataSearchVoiceCommand.Operation.Clear)]
    public void ParseRecognizesOnlyTheAllWorkOperation(string phrase, SessionMetadataSearchVoiceCommand.Operation action)
    {
        foreach (var input in new[] { phrase, "Kora, " + phrase, "  Echo " + phrase.ToUpperInvariant() + "  " })
        {
            SessionMetadataSearchVoiceCommand.Parse(input, "Echo")!.Action.Should().Be(action);
        }
        SessionMetadataSearchVoiceCommand.FixedPhrases.Should().Contain(phrase);
        LiteralFindVoiceCommand.Parse(phrase, "Echo").Should().BeNull();
    }

    [Theory]
    [InlineData("search all work metadata for private-query")]
    [InlineData("next all work metadata search now")]
    [InlineData("cancel all work metadata search\n")]
    [InlineData("clear all work metadata search\t")]
    [InlineData("Kora, search all work metadata extra")]
    public void ParseReservesMalformedFormsWithoutAcceptingQueryText(string input) =>
        SessionMetadataSearchVoiceCommand.Parse(input, "Kora")!.Action.Should().BeNull();

    [Theory]
    [InlineData("")]
    [InlineData("Kora")]
    [InlineData("Korasearch all work metadata")]
    [InlineData("search session metadata")]
    [InlineData("clear session metadata search")]
    [InlineData("search attachment catalogue")]
    [InlineData("search evidence")]
    [InlineData("search file")]
    [InlineData("search folder")]
    [InlineData("read selected")]
    [InlineData("read current")]
    [InlineData("read that")]
    public void ParseLeavesOtherFamiliesUnchanged(string input) =>
        SessionMetadataSearchVoiceCommand.Parse(input, "Kora").Should().BeNull();
}
