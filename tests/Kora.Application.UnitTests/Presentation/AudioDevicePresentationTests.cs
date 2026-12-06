using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.Presentation;

public sealed class AudioDevicePresentationTests
{
    [Theory]
    [InlineData(AudioOutputKind.Speakers, AudioDeviceConnection.Unknown, "Speakers", AudioDeviceIcon.Speaker)]
    [InlineData(AudioOutputKind.Speakers, AudioDeviceConnection.Bluetooth, "Speakers · Bluetooth", AudioDeviceIcon.Speaker)]
    [InlineData(AudioOutputKind.BuiltIn, AudioDeviceConnection.Unknown, "Built-in speakers", AudioDeviceIcon.Computer)]
    [InlineData(AudioOutputKind.Headphones, AudioDeviceConnection.Bluetooth, "Headphones · Bluetooth", AudioDeviceIcon.Headphones)]
    [InlineData(AudioOutputKind.Headset, AudioDeviceConnection.Usb, "Headset · USB", AudioDeviceIcon.Headset)]
    [InlineData(AudioOutputKind.Display, AudioDeviceConnection.Unknown, "Monitor or TV audio", AudioDeviceIcon.Display)]
    public void Speakers_are_described_by_kind_and_connection_like_microphones(AudioOutputKind kind,
        AudioDeviceConnection connection, string detail, AudioDeviceIcon icon)
    {
        var choice = Choice(new AudioOutputDevice("{0.0.0.00000000}.{id}", "Device", Kind: kind, Connection: connection), null);

        choice.Title.Should().Be("Device");
        choice.Detail.Should().Be(detail);
        choice.Icon.Should().Be(icon);
        choice.DeviceName.Should().Be("Device");
        choice.ToString().Should().Be("Device, " + detail);
    }

    [Theory]
    [InlineData(MicrophoneKind.Microphone, AudioDeviceIcon.Microphone)]
    [InlineData(MicrophoneKind.BuiltIn, AudioDeviceIcon.Computer)]
    [InlineData(MicrophoneKind.Headset, AudioDeviceIcon.Headset)]
    [InlineData(MicrophoneKind.Webcam, AudioDeviceIcon.Webcam)]
    public void Microphones_share_the_same_icons(MicrophoneKind kind, AudioDeviceIcon icon)
    {
        var choice = MicrophoneChoice.Create(new MicrophoneDevice("id", "Mic", Kind: kind), null, true);
        choice.Icon.Should().Be(icon);
        choice.DeviceName.Should().Be("Mic");
    }

    [Fact]
    public void System_default_names_the_device_it_uses_or_says_there_is_none()
    {
        var headset = new AudioOutputDevice("headset", "Headphones (HyperX)", Kind: AudioOutputKind.Headset);
        var system = Choice(SystemAudioDevices.Output, headset);
        system.ToString().Should().Be("System default, Uses Headphones (HyperX)");
        system.Icon.Should().Be(AudioDeviceIcon.Headset);
        system.DeviceName.Should().Be("System default");
        system.IsUnavailable.Should().BeFalse();

        var none = Choice(SystemAudioDevices.Output, null);
        none.ToString().Should().Be("System default, Windows has no default speaker");
        none.Icon.Should().Be(AudioDeviceIcon.Speaker);
        none.IsUnavailable.Should().BeTrue();

        MicrophoneChoice.Create(SystemAudioDevices.Microphone, new MicrophoneDevice("m", "Mic"), true)
            .DeviceName.Should().Be("System default");
    }

    private static OutputDeviceChoice Choice(AudioOutputDevice device, AudioOutputDevice? systemDefault) =>
        new(device, systemDefault, 1, Guid.NewGuid(), new WorkSessionAuthorization(default, default, false),
            RequestOrigin.LocalUi, static () => true);
}
