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
            SessionMetadataSearchVoiceCommand.Parse(input, "Echo")!.Target.Should().Be(SessionMetadataSearchVoiceCommand.Surface.AllWork);
        }

        SessionMetadataSearchVoiceCommand.FixedPhrases.Should().Contain(phrase);
        LiteralFindVoiceCommand.Parse(phrase, "Echo").Should().BeNull();
    }

    [Theory]
    [InlineData("search session list", SessionMetadataSearchVoiceCommand.Operation.Search)]
    [InlineData("next session list search", SessionMetadataSearchVoiceCommand.Operation.Next)]
    [InlineData("cancel session list search", SessionMetadataSearchVoiceCommand.Operation.Cancel)]
    [InlineData("clear session list search", SessionMetadataSearchVoiceCommand.Operation.Clear)]
    public void ParseTargetsTheSessionListWithoutCollidingWithOtherCommandFamilies(
        string phrase, SessionMetadataSearchVoiceCommand.Operation action)
    {
        foreach (var input in new[] { phrase, "Kora, " + phrase, "  Echo " + phrase.ToUpperInvariant() + "  " })
        {
            var command = SessionMetadataSearchVoiceCommand.Parse(input, "Echo")!;
            command.Action.Should().Be(action);
            command.Target.Should().Be(SessionMetadataSearchVoiceCommand.Surface.SessionList);
        }
        SessionMetadataSearchVoiceCommand.FixedPhrases.Should().Contain(phrase);
        LiteralFindVoiceCommand.Parse(phrase, "Echo").Should().BeNull();
        SessionCommand.Parse(phrase, "Echo").Should().BeNull();
    }

    [Theory]
    [InlineData("search all work metadata for private-query")]
    [InlineData("next all work metadata search now")]
    [InlineData("cancel all work metadata search\n")]
    [InlineData("clear all work metadata search\t")]
    [InlineData("Kora, search all work metadata extra")]
    [InlineData("search session list for private-query")]
    [InlineData("next session list search now")]
    [InlineData("cancel session list search\n")]
    [InlineData("clear session list search\t")]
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
    [InlineData("cancel session metadata disclosure")]
    [InlineData("cancel session lifecycle")]
    public void ParseLeavesOtherFamiliesUnchanged(string input) =>
        SessionMetadataSearchVoiceCommand.Parse(input, "Kora").Should().BeNull();
}
