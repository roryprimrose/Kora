using AwesomeAssertions;
using Kora.Core.Context;

namespace Kora.Core.UnitTests.Context;

public sealed class DetailCopyVoiceCommandTests
{
    [Theory]
    [InlineData("Kora, copy details all", DetailCopyVoiceCommand.Operation.All)]
    [InlineData("Nova COPY DETAILS SOURCE", DetailCopyVoiceCommand.Operation.Source)]
    [InlineData("copy details selection ", DetailCopyVoiceCommand.Operation.Selection)]
    [InlineData("confirm details copy", DetailCopyVoiceCommand.Operation.Confirm)]
    [InlineData("cancel details copy", DetailCopyVoiceCommand.Operation.Cancel)]
    public void ExactPhraseSelectsOnlyTheExplicitOperation(string input, DetailCopyVoiceCommand.Operation operation) =>
        DetailCopyVoiceCommand.Parse(input, "Nova")!.Action.Should().Be(operation);

    [Theory]
    [InlineData("copy details")]
    [InlineData("copy details all extra")]
    [InlineData("confirm details copy yes")]
    [InlineData("cancel details copy all")]
    [InlineData("\tcopy details all")]
    [InlineData("copy details source\n")]
    [InlineData("copy details selection\u0000")]
    public void MalformedCopyIsConsumedWithoutChoosingAnOperation(string input) =>
        DetailCopyVoiceCommand.Parse(input, "Kora")!.Action.Should().BeNull();

    [Theory]
    [InlineData("yes")]
    [InlineData("copy something else")]
    [InlineData("use copy details all")]
    [InlineData("Korat, copy details all")]
    [InlineData("confirm a different operation")]
    public void OtherRequestsAreNotClipboardCommands(string input) =>
        DetailCopyVoiceCommand.Parse(input, "Kora").Should().BeNull();
}
