using AwesomeAssertions;
using Kora.Core.Commands;
using SuggestionOperation = Kora.Core.Commands.ModelMemoryProposalVoiceCommand.OperationKind;

namespace Kora.Core.UnitTests.Commands;

public sealed class ModelMemoryProposalVoiceCommandTests
{
    [Theory]
    [InlineData("review", SuggestionOperation.Review)]
    [InlineData("accept", SuggestionOperation.Accept)]
    [InlineData("reject", SuggestionOperation.Reject)]
    [InlineData("save", SuggestionOperation.Save)]
    [InlineData("cancel", SuggestionOperation.Cancel)]
    public void ExactActivatedPhrasesUseConfiguredName(string verb, SuggestionOperation operation)
    {
        var phrase = verb + " memory suggestion";
        ModelMemoryProposalVoiceCommand.FixedPhrases.Should().Contain(phrase);
        var command = ModelMemoryProposalVoiceCommand.Parse("Nova, " + phrase, "Nova")!;
        command.Operation.Should().Be(operation);
        command.IsActivated.Should().BeTrue();
        command.ToString().Should().Be(nameof(ModelMemoryProposalVoiceCommand));
        ModelMemoryProposalVoiceCommand.Parse(phrase.ToUpperInvariant(), "Nova")!.IsActivated.Should().BeFalse();
    }

    [Theory]
    [InlineData("Nova, review memory suggestion now")]
    [InlineData("Nova, accept memory suggestion ")]
    [InlineData("Nova, reject memory suggestion\n")]
    [InlineData("Nova, save memory suggestions")]
    [InlineData("Nova, cancel memory suggestion yes")]
    public void ReservedMalformedPhrasesNeverBecomeOrdinaryRequests(string phrase) =>
        ModelMemoryProposalVoiceCommand.Parse(phrase, "Nova")!.Operation.Should().Be(SuggestionOperation.Invalid);

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("yes")]
    [InlineData("Echo, review memory suggestion")]
    [InlineData("memory list")]
    public void OtherInputDoesNotMatch(string phrase) =>
        ModelMemoryProposalVoiceCommand.Parse(phrase, "Nova").Should().BeNull();
}
