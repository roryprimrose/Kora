using AwesomeAssertions;
using Kora.Core.Voice;
using Kora.Windows.Audio;

namespace Kora.Windows.IntegrationTests.Audio;

public sealed class WindowsAudioEndpointClassificationTests
{
    private static readonly Guid LocalComputer = new("00000000-0000-0000-ffff-ffffffffffff");
    private static readonly Guid Headset = Guid.NewGuid();
    private static readonly Guid Camera = Guid.NewGuid();
    private static readonly WindowsAudioEndpointClassification Classification =
        WindowsAudioEndpointClassification.Create([Headset], [Camera, LocalComputer]);

    [Theory]
    [InlineData("local", 4u, "ACP", "AMD Audio Device", MicrophoneKind.BuiltIn, AudioDeviceConnection.Unknown)]
    [InlineData("local", 4u, "USB", "Built-in USB", MicrophoneKind.BuiltIn, AudioDeviceConnection.Unknown)]
    [InlineData("camera", 4u, "USB", "Logitech BRIO", MicrophoneKind.Webcam, AudioDeviceConnection.Usb)]
    [InlineData("headset", 4u, "USB", "HyperX Cloud Alpha Wireless", MicrophoneKind.Headset, AudioDeviceConnection.Usb)]
    [InlineData("other", 5u, "BTHHFENUM", "Earbuds", MicrophoneKind.Headset, AudioDeviceConnection.Bluetooth)]
    [InlineData("other", 4u, "{2101C4C0-2C15-4035-A0D0-EEC3C2277B11}", "AMD Bluetooth Capture Audio Device",
        MicrophoneKind.Microphone, AudioDeviceConnection.Bluetooth)]
    [InlineData("none", null, null, null, MicrophoneKind.Microphone, AudioDeviceConnection.Unknown)]
    public void Endpoint_kind_follows_its_device_container(string container, uint? formFactor, string? enumerator,
        string? interfaceName, MicrophoneKind kind, AudioDeviceConnection connection)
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

    [Theory]
    [InlineData(true, 1u, "HDAUDIO", "Realtek(R) Audio", AudioOutputKind.BuiltIn, AudioDeviceConnection.Unknown)]
    [InlineData(false, 1u, "USB", "USB Speakers", AudioOutputKind.Speakers, AudioDeviceConnection.Usb)]
    [InlineData(false, 3u, "BTHENUM", "Earbuds", AudioOutputKind.Headphones, AudioDeviceConnection.Bluetooth)]
    [InlineData(false, 5u, "USB", "HyperX Cloud Alpha Wireless", AudioOutputKind.Headset, AudioDeviceConnection.Usb)]
    [InlineData(true, 9u, "HDAUDIO", "AMD High Definition Audio Device", AudioOutputKind.Display, AudioDeviceConnection.Unknown)]
    [InlineData(false, null, null, null, AudioOutputKind.Speakers, AudioDeviceConnection.Unknown)]
    public void Speaker_kind_follows_its_form_factor_with_the_shared_connection_rules(bool local, uint? formFactor,
        string? enumerator, string? interfaceName, AudioOutputKind kind, AudioDeviceConnection connection)
    {
        WindowsAudioEndpointClassification.ClassifyOutput(local ? LocalComputer : Guid.NewGuid(), formFactor, enumerator, interfaceName)
            .Should().Be((kind, connection));
    }
}
