using AwesomeAssertions;
using Kora.Application.KnowledgeSources;

namespace Kora.Application.UnitTests.KnowledgeSources;

public sealed class KnowledgeSourceQuestionVoiceCommandTests
{
    [Theory]
    [InlineData("Kora, open linked source.", KnowledgeSourceQuestionVoiceCommand.Operation.Open, null)]
    [InlineData("Kora get source answer!", KnowledgeSourceQuestionVoiceCommand.Operation.Answer, null)]
    [InlineData("cancel source question", KnowledgeSourceQuestionVoiceCommand.Operation.Cancel, null)]
    [InlineData("Kora, find source excerpts: Why alpha?", KnowledgeSourceQuestionVoiceCommand.Operation.Find, "Why alpha?")]
    public void ParsesOnlyTheExactSourceQuestionOperation(string text, KnowledgeSourceQuestionVoiceCommand.Operation operation, string? question)
    {
        KnowledgeSourceQuestionVoiceCommand.Parse(text, "Kora").Should().Be(new KnowledgeSourceQuestionVoiceCommand(operation, question));
    }

    [Theory]
    [InlineData("find source excerpts:")]
    [InlineData("find source excerpts alpha")]
    [InlineData("get source answer extra")]
    [InlineData("open linked source\n")]
    public void MalformedRecognizedFamilyCannotFallThrough(string text)
    {
        KnowledgeSourceQuestionVoiceCommand.Parse(text, "Kora")!.Action.Should().BeNull();
    }

    [Fact]
    public void RejectsOversizedInputAndDoesNotClaimOtherCommands()
    {
        KnowledgeSourceQuestionVoiceCommand.Parse("find source excerpts: " + new string('a', 1024), "Kora")!.Action.Should().BeNull();
        KnowledgeSourceQuestionVoiceCommand.Parse("answer using source Notes: alpha", "Kora").Should().BeNull();
        KnowledgeSourceQuestionVoiceCommand.Parse("review source link Notes", "Kora").Should().BeNull();
    }
}
