using AwesomeAssertions;
using Kora.Application.KnowledgeSources;

namespace Kora.Application.UnitTests.KnowledgeSources;

public sealed class KnowledgeSourceLinkVoiceCommandTests
{
    [Theory]
    [InlineData("Kora, review source link Team notes.", KnowledgeSourceLinkVoiceCommand.Operation.ReviewLink, "Team notes")]
    [InlineData("confirm source link", KnowledgeSourceLinkVoiceCommand.Operation.ConfirmLink, null)]
    [InlineData("Kora review source unlink", KnowledgeSourceLinkVoiceCommand.Operation.ReviewUnlink, null)]
    [InlineData("confirm source unlink!", KnowledgeSourceLinkVoiceCommand.Operation.ConfirmUnlink, null)]
    [InlineData("cancel source link", KnowledgeSourceLinkVoiceCommand.Operation.Cancel, null)]
    public void ParsesExactOperations(string input, KnowledgeSourceLinkVoiceCommand.Operation operation, string? source)
    {
        KnowledgeSourceLinkVoiceCommand.Parse(input, "Kora").Should().Be(new KnowledgeSourceLinkVoiceCommand(operation, source));
    }

    [Theory]
    [InlineData("review source link")]
    [InlineData("confirm source link now")]
    [InlineData("confirm source unlink please")]
    [InlineData("review source unlink extra")]
    [InlineData("cancel source link now")]
    [InlineData("review source link \nnotes")]
    public void RejectsMalformedFamilyWithoutDispatchingAnotherRequest(string input)
    {
        KnowledgeSourceLinkVoiceCommand.Parse(input, "Kora")!.Action.Should().BeNull();
    }

    [Fact]
    public void RejectsOversizedInputAndIgnoresOtherFamilies()
    {
        KnowledgeSourceLinkVoiceCommand.Parse("review source link " + new string('x', 1024), "Kora")!.Action.Should().BeNull();
        KnowledgeSourceLinkVoiceCommand.Parse("review external browser", "Kora").Should().BeNull();
    }
}
