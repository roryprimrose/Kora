using AwesomeAssertions;
using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class AttachmentRemovalVoiceCommandTests
{
    private const string Session = "00000000-0000-0000-0000-000000000001";

    [Theory]
    [InlineData("Kora, attachment removal review ", AttachmentRemovalVoiceCommand.Operation.Review)]
    [InlineData("Nova attachment removal confirm ", AttachmentRemovalVoiceCommand.Operation.Confirm)]
    [InlineData("attachment removal cancel ", AttachmentRemovalVoiceCommand.Operation.Cancel)]
    public void ExactSingleSessionParses(string prefix, AttachmentRemovalVoiceCommand.Operation operation)
    {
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
