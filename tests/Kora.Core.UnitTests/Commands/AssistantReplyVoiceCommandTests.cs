using AwesomeAssertions;
using Kora.Core.Commands;
using Kora.Core.Conversation;
using ReplyOperation = Kora.Core.Commands.AssistantReplyVoiceCommand.OperationKind;

namespace Kora.Core.UnitTests.Commands;

public sealed class AssistantReplyVoiceCommandTests
{
    [Theory]
    [InlineData("conversation choice 1")]
    [InlineData("conversation choice 25")]
    [InlineData("conversation choice cancel")]
    public void NamedConversationChoicesCannotBeParsedAsAnswerReplies(string phrase)
    {
        AssistantReplyVoiceCommand.Parse("Kora, " + phrase, "Kora").Should().BeNull();
        WorkspaceSurfaceCommand.Parse(phrase, "Kora")!.Target.Should().Be(WorkspaceSurfaceTarget.NamedConversationChoice);
        foreach (var reply in new[] { "reply to latest answer Follow-up", "confirm answer reply", "cancel answer reply" })
        { WorkspaceSurfaceCommand.Parse(reply, "Kora").Should().BeNull(); }
    }

    [Theory]
    [InlineData("reply to latest answer  Expand the second point.  ", ReplyOperation.Review)]
    [InlineData("confirm answer reply", ReplyOperation.Confirm)]
    [InlineData("cancel answer reply", ReplyOperation.Cancel)]
    public void ExactPhrasesPreserveLiteralBodyAndCurrentName(string phrase, ReplyOperation operation)
    {
        AssistantReplyVoiceCommand.FixedPhrases.Should().Contain(alias => phrase.StartsWith(alias, StringComparison.Ordinal));
        var command = AssistantReplyVoiceCommand.Parse("Nova, " + phrase, "Nova")!;
        command.Operation.Should().Be(operation);
        command.IsActivated.Should().BeTrue();
        command.Body.Should().Be(operation == ReplyOperation.Review ? " Expand the second point.  " : null);
        command.ToString().Should().Be(nameof(AssistantReplyVoiceCommand));
        AssistantReplyVoiceCommand.Parse(phrase, "Nova")!.IsActivated.Should().BeFalse();
    }

    [Theory]
    [InlineData("reply to latest answer")]
    [InlineData("reply to latest answer   ")]
    [InlineData("reply to latest answer \ufffe")]
    [InlineData("reply to latest answer body\nmore")]
    [InlineData("confirm answer reply now")]
    [InlineData("cancel answer reply ")]
    [InlineData("confirm answer reply\n")]
    public void MalformedReservedPhrasesCannotBecomeOrdinaryRequests(string phrase) =>
        AssistantReplyVoiceCommand.Parse("Nova, " + phrase, "Nova")!.Operation.Should().Be(ReplyOperation.Invalid);

    [Theory]
    [InlineData(ConversationText.MaximumUtf16Characters, true)]
    [InlineData(ConversationText.MaximumUtf16Characters + 1, false)]
    public void CompleteBodyLimitIsEnforcedWithoutTruncation(int bytes, bool valid)
    {
        var body = new string('x', bytes);
        var command = AssistantReplyVoiceCommand.Parse("Nova, reply to latest answer " + body, "Nova")!;
        command.Operation.Should().Be(valid ? ReplyOperation.Review : ReplyOperation.Invalid);
        command.Body.Should().Be(valid ? body : null);
    }

    [Fact]
    public void MalformedRuntimeUnicodeIsRejectedWithoutRepair()
    {
        var malformed = "Nova, reply to latest answer " + new string((char)0xd800, 1);
        AssistantReplyVoiceCommand.Parse(malformed, "Nova")!.Operation.Should().Be(ReplyOperation.Invalid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("Echo, confirm answer reply")]
    public void UnrelatedOrOldNameInputDoesNotMatch(string text) =>
        AssistantReplyVoiceCommand.Parse(text, "Nova").Should().BeNull();
}
