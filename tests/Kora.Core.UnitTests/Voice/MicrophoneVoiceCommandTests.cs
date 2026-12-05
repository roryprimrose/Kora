using AwesomeAssertions;
using Kora.Core.Voice;

namespace Kora.Core.UnitTests.Voice;

public sealed class MicrophoneVoiceCommandTests
{
    [Theory]
    [InlineData("microphone status", MicrophoneVoiceCommand.Operation.Status)]
    [InlineData("review microphone consent", MicrophoneVoiceCommand.Operation.ReconfirmConsent)]
    [InlineData("review listening recovery", MicrophoneVoiceCommand.Operation.RecoverListening)]
    [InlineData("confirm microphone change", MicrophoneVoiceCommand.Operation.Confirm)]
    [InlineData("cancel microphone review", MicrophoneVoiceCommand.Operation.Cancel)]
    [InlineData("Nova, REVIEW MICROPHONE CONSENT", MicrophoneVoiceCommand.Operation.ReconfirmConsent)]
    public void ExactCommandsDoNotGrantAuthority(string text, MicrophoneVoiceCommand.Operation operation)
    {
        MicrophoneVoiceCommand.Parse(text, "Nova").Should().Be(new MicrophoneVoiceCommand(operation));
    }

    [Theory]
    [InlineData("review microphone selection device-1", "device-1")]
    [InlineData("Nova, review microphone selection {exact device id}", "{exact device id}")]
    public void SelectionPreservesExactDeviceIdentity(string text, string id)
    {
        MicrophoneVoiceCommand.Parse(text, "Nova").Should().Be(new MicrophoneVoiceCommand(MicrophoneVoiceCommand.Operation.Select, id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("review microphone selection ")]
    [InlineData("review microphone selection device\nconfirm microphone change")]
    [InlineData("review microphone selection device\t1")]
    [InlineData("enable microphone consent")]
    [InlineData("confirm microphone changes")]
    [InlineData("Other, microphone status")]
    [InlineData("Novation microphone status")]
    [InlineData("switch microphone to headset")]
    public void UnboundedOrDifferentCommandsAreNotMicrophoneReviews(string text)
    {
        MicrophoneVoiceCommand.Parse(text, "Nova").Should().BeNull();
    }

    [Fact]
    public void DeviceIdentityHasAnExactLengthBound()
    {
        MicrophoneVoiceCommand.Parse(MicrophoneVoiceCommand.SelectionPrefix + new string('a', 1024), "Kora")!.DeviceId
            .Should().HaveLength(1024);
        MicrophoneVoiceCommand.Parse(MicrophoneVoiceCommand.SelectionPrefix + new string('a', 1025), "Kora").Should().BeNull();
    }
}
