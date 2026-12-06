using AwesomeAssertions;
using Kora.Core.Voice;
using Kora.Windows.Audio;

namespace Kora.Windows.IntegrationTests.Audio;

public sealed class WindowsMicrophoneClassificationTests
{
    private static readonly Guid LocalComputer = new("00000000-0000-0000-ffff-ffffffffffff");
    private static readonly Guid Headset = Guid.NewGuid();
    private static readonly Guid Camera = Guid.NewGuid();
    private static readonly WindowsMicrophoneClassification Classification =
        WindowsMicrophoneClassification.Create([Headset], [Camera, LocalComputer]);

    [Theory]
    [InlineData("local", 4u, "ACP", "AMD Audio Device", MicrophoneKind.BuiltIn, MicrophoneConnection.Unknown)]
    [InlineData("local", 4u, "USB", "Built-in USB", MicrophoneKind.BuiltIn, MicrophoneConnection.Unknown)]
    [InlineData("camera", 4u, "USB", "Logitech BRIO", MicrophoneKind.Webcam, MicrophoneConnection.Usb)]
    [InlineData("headset", 4u, "USB", "HyperX Cloud Alpha Wireless", MicrophoneKind.Headset, MicrophoneConnection.Usb)]
    [InlineData("other", 5u, "BTHHFENUM", "Earbuds", MicrophoneKind.Headset, MicrophoneConnection.Bluetooth)]
    [InlineData("other", 4u, "{2101C4C0-2C15-4035-A0D0-EEC3C2277B11}", "AMD Bluetooth Capture Audio Device",
        MicrophoneKind.Microphone, MicrophoneConnection.Bluetooth)]
    [InlineData("none", null, null, null, MicrophoneKind.Microphone, MicrophoneConnection.Unknown)]
    public void Endpoint_kind_follows_its_device_container(string container, uint? formFactor, string? enumerator,
        string? interfaceName, MicrophoneKind kind, MicrophoneConnection connection)
    {
        Guid? owner = container switch
        {
            "local" => LocalComputer,
            "camera" => Camera,
            "headset" => Headset,
            "other" => Guid.NewGuid(),
            _ => null,
        };

        Classification.Classify(owner, formFactor, enumerator, interfaceName).Should().Be((kind, connection));
    }
}
