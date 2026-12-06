namespace Kora.Core.Voice;

public sealed record MicrophoneDevice(
    string Id,
    string Name,
    bool IsSystemDefault = false,
    MicrophoneKind Kind = MicrophoneKind.Microphone,
    AudioDeviceConnection Connection = AudioDeviceConnection.Unknown);