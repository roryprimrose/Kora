using AwesomeAssertions;
using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class AttachmentRemovalVoiceCommandTests
{
    private const string Session = "00000000-0000-0000-0000-000000000001";

    [Theory]
    [InlineData("Nova, attachment removal review selected", true)]
    [InlineData("attachment removal REVIEW SELECTED.", true)]
    [InlineData("attachment removal confirm selected", false)]
    [InlineData("attachment removal cancel selected", false)]
    [InlineData("attachment removal review selected all", false)]
    public void OnlyTheSelectedReviewCanResolveAConversation(string text, bool selected)
    {
        var command = AttachmentRemovalVoiceCommand.Parse(text, "Nova")!;
        command.UseSelectedTarget.Should().Be(selected);
        command.SessionId.Should().BeEmpty();
        command.Action.Should().Be(selected ? AttachmentRemovalVoiceCommand.Operation.Review : null);
    }

    [Theory]
    [InlineData("Kora, attachment removal review ", AttachmentRemovalVoiceCommand.Operation.Review)]
    [InlineData("Nova attachment removal confirm ", AttachmentRemovalVoiceCommand.Operation.Confirm)]
    [InlineData("attachment removal cancel ", AttachmentRemovalVoiceCommand.Operation.Cancel)]
    public void ExactSingleSessionParses(string prefix, AttachmentRemovalVoiceCommand.Operation operation)
    {
        AttachmentRemovalVoiceCommand.FixedPhrases.Should().Contain(alias => prefix.Contains(alias, StringComparison.Ordinal));
        var parsed = AttachmentRemovalVoiceCommand.Parse(prefix + Session + ".", "Nova")!;
        parsed.Action.Should().Be(operation);
        parsed.SessionId.Should().Be(Guid.Parse(Session));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Kora")]
    [InlineData("attachment catalogue")]
    [InlineData("session attachment inspect " + Session)]
    [InlineData("grant revocation review")]
    [InlineData("yes")]
    public void UnrelatedInputIsNotCaptured(string input) =>
        AttachmentRemovalVoiceCommand.Parse(input, "Kora").Should().BeNull();

    [Theory]
    [InlineData("attachment removal")]
    [InlineData("attachment removal review all")]
    [InlineData("attachment removal confirm 00000000000000000000000000000001")]
    [InlineData("attachment removal cancel 00000000-0000-0000-0000-000000000000")]
    [InlineData("attachment removal delete " + Session)]
    [InlineData("attachment removal review " + Session + " all")]
    [InlineData("attachment removal review " + Session + "\t")]
    [InlineData("attachment removalxyz review " + Session)]
    [InlineData("attachmentx removal review " + Session)]
    public void MalformedReservedInputCannotRemove(string input)
    {
        var parsed = AttachmentRemovalVoiceCommand.Parse(input, "Kora");
        if (input.StartsWith("attachmentx", StringComparison.Ordinal)) { parsed.Should().BeNull(); }
        else { parsed!.Action.Should().BeNull(); }
    }

    [Fact]
    public void OversizedReservedInputCannotRemove() =>
        AttachmentRemovalVoiceCommand.Parse("attachment removal " + new string('x', 1024), "Kora")!.Action.Should().BeNull();
}
