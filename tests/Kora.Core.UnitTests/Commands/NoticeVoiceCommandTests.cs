using AwesomeAssertions;

using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class NoticeVoiceCommandTests
{
    [Theory]
    [InlineData("read exact result", NoticeVoiceCommand.Operation.ReadExactResult)]
    [InlineData("review selected event", NoticeVoiceCommand.Operation.ReviewSelectedEvent)]
    [InlineData("dismiss selected event", NoticeVoiceCommand.Operation.DismissSelectedEvent)]
    [InlineData("defer selected event", NoticeVoiceCommand.Operation.DeferSelectedEvent)]
    [InlineData("quiet routine notices for this run", NoticeVoiceCommand.Operation.Quiet)]
    [InlineData("turn routine quiet off", NoticeVoiceCommand.Operation.ClearQuiet)]
    [InlineData("enable completion voice notices for this run", NoticeVoiceCommand.Operation.EnableCompletion)]
    [InlineData("turn off completion voice notices", NoticeVoiceCommand.Operation.DisableCompletion)]
    [InlineData("confirm notice choice", NoticeVoiceCommand.Operation.Confirm)]
    [InlineData("cancel notice choice", NoticeVoiceCommand.Operation.Cancel)]
    public void ExactPhrasesRoundTripWithCurrentNameAndPunctuation(string text, NoticeVoiceCommand.Operation operation)
    {
        NoticeVoiceCommand.FixedPhrases.Should().Contain(text);
        NoticeVoiceCommand.Parse(text, "Nova")!.Action.Should().Be(operation);
        NoticeVoiceCommand.Parse("  NOVA, " + text.ToUpperInvariant() + "?! ", "Nova")!.Action.Should().Be(operation);
        NoticeVoiceCommand.Parse("Nova " + text, "Nova")!.Action.Should().Be(operation);
    }

    [Theory]
    [InlineData("read exact results")]
    [InlineData("read exact result from another session")]
    [InlineData("confirm notice choice extra")]
    [InlineData("review selected events")]
    [InlineData("dismiss selected event from another session")]
    [InlineData("defer selected event 30 minutes")]
    [InlineData("quiet routine notices for this run\n")]
    public void MalformedRecognizedCommandsNeverFallThrough(string input) =>
        NoticeVoiceCommand.Parse(input, "Kora")!.Action.Should().BeNull();

    [Fact]
    public void OversizeRecognizedCommandIsRefused() =>
        NoticeVoiceCommand.Parse("read exact result" + new string(' ', 1024), "Kora")!.Action.Should().BeNull();

    [Theory]
    [InlineData("")]
    [InlineData("read result")]
    [InlineData("Nova, read exact result")]
    [InlineData("read exact result please", "Nova")]
    public void UnrelatedTextDoesNotSelectAnOperation(string input, string name = "Kora")
    {
        var parsed = NoticeVoiceCommand.Parse(input, name);
        if (input is "read exact result please") { parsed!.Action.Should().BeNull(); }
        else { parsed.Should().BeNull(); }
    }
}
