using AwesomeAssertions;
using Kora.Core.Commands;
using Kora.Core.Conversation;
using Operation = Kora.Core.Commands.MixedContextVoiceCommand.OperationKind;

namespace Kora.Core.UnitTests.Commands;

public sealed class MixedContextVoiceCommandTests
{
    [Theory]
    [InlineData("context answer open", Operation.Open)]
    [InlineData("context advisory open", Operation.AdvisoryOpen)]
    [InlineData("context follow-up open", Operation.FollowUpOpen)]
    [InlineData("context history 1, 3", Operation.History)]
    [InlineData("context memories 2,4", Operation.Memories)]
    [InlineData("context instruction 1", Operation.Instruction)]
    [InlineData("context question  Exact question!  ", Operation.Question)]
    [InlineData("review context answer", Operation.Review)]
    [InlineData("omit context item 2", Operation.Omit)]
    [InlineData("confirm context answer", Operation.Confirm)]
    [InlineData("cancel context answer", Operation.Cancel)]
    public void ExactGrammarPreservesQuestionAndNumberedSelections(string phrase, Operation operation)
    {
        MixedContextVoiceCommand.FixedPhrases.Should().Contain(alias => phrase.StartsWith(alias, StringComparison.Ordinal));
        var parsed = MixedContextVoiceCommand.Parse("Nova, " + phrase, "Nova")!;
        parsed.Operation.Should().Be(operation);
        parsed.IsActivated.Should().BeTrue();
        parsed.Body.Should().Be(operation is Operation.Question ? " Exact question!  " : null);
        parsed.Positions.Should().Equal(operation switch
        {
            Operation.History => [1, 3], Operation.Memories => [2, 4],
            Operation.Instruction => [1], Operation.Omit => [2], _ => Array.Empty<int>(),
        });
        parsed.ToString().Should().Be(nameof(MixedContextVoiceCommand));
        MixedContextVoiceCommand.Parse(phrase, "Nova")!.IsActivated.Should().BeFalse();
    }

    [Theory]
    [InlineData("context answer open now")]
    [InlineData("context advisory")]
    [InlineData("context advisory open now")]
    [InlineData("context follow-up")]
    [InlineData("context follow-up open now")]
    [InlineData("review context answer ")]
    [InlineData("confirm context answer\n")]
    [InlineData("context history")]
    [InlineData("context historyology 1")]
    [InlineData("context history 0")]
    [InlineData("context history -1")]
    [InlineData("context history 2147483648")]
    [InlineData("context history 1,1")]
    [InlineData("context history 1,")]
    [InlineData("context instruction 1,2")]
    [InlineData("omit context item 1,2")]
    [InlineData("context question   ")]
    [InlineData("context question \ufffe")]
    public void ReservedMalformedInputNeverFallsThroughToOrdinaryRequests(string phrase) =>
        MixedContextVoiceCommand.Parse("Nova, " + phrase, "Nova")!.Operation.Should().Be(Operation.Invalid);

    [Fact]
    public void BoundedSelectionsAndQuestionRejectExcessWithoutTruncationOrUnicodeRepair()
    {
        var numbers = string.Join(",", Enumerable.Range(1, 16));
        MixedContextVoiceCommand.Parse("Nova, context history " + numbers, "Nova")!.Positions.Should().HaveCount(16);
        MixedContextVoiceCommand.Parse("Nova, context history " + numbers + ",17", "Nova")!.Operation.Should().Be(Operation.Invalid);
        var question = new string('x', ConversationText.MaximumUtf16Characters);
        MixedContextVoiceCommand.Parse("Nova, context question " + question, "Nova")!.Body.Should().Be(question);
        MixedContextVoiceCommand.Parse("Nova, context question " + question + "x", "Nova")!.Operation.Should().Be(Operation.Invalid);
        MixedContextVoiceCommand.Parse("Nova, context question " + new string((char)0xd800, 1), "Nova")!.Operation.Should().Be(Operation.Invalid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("Echo, confirm context answer")]
    [InlineData("confirm answer reply")]
    [InlineData("conversation choice 1")]
    public void UnrelatedPhrasesOrAnOldNameDoNotMatch(string phrase) =>
        MixedContextVoiceCommand.Parse(phrase, "Nova").Should().BeNull();

    [Fact]
    public void MixedContextPhrasesDoNotCollideWithTheTypedChatBuiltInInventoryOrOtherDecisions()
    {
        var catalogue = new BuiltInCommandCatalog();
        foreach (var phrase in catalogue.GetCommands().SelectMany(command => command.AllPhrases))
        { MixedContextVoiceCommand.Parse(phrase, "Kora").Should().BeNull(phrase); }
        foreach (var phrase in new[] { "context answer open", "context advisory open", "context follow-up open", "context history 1", "context memories 1",
            "context instruction 1", "context question q", "review context answer", "omit context item 1",
            "confirm context answer", "cancel context answer" })
        {
            new BuiltInCommandRouter(catalogue).Match(phrase).IsMatch.Should().BeFalse(phrase);
            AssistantReplyVoiceCommand.Parse(phrase, "Kora").Should().BeNull(phrase);
            WorkspaceSurfaceCommand.Parse(phrase, "Kora").Should().BeNull(phrase);
            EvidenceVoiceCommand.Parse(phrase, "Kora").Should().BeNull(phrase);
        }
    }
}
