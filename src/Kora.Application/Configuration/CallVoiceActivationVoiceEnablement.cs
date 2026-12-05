namespace Kora.Application.Configuration;

public readonly record struct CallVoiceActivationVoiceEnablement(bool Enabled)
{
    public static CallVoiceActivationVoiceEnablement Off => new(false);
    public static CallVoiceActivationVoiceEnablement On => new(true);

    public static CallVoiceActivationVoiceEnablement Parse(string value) => value switch
    {
        "v1:Off" => CallVoiceActivationVoiceEnablement.Off,
        "v1:On" => CallVoiceActivationVoiceEnablement.On,
        _ => throw new InvalidDataException("Saved call voice activation voice enablement is malformed or has an unsupported version."),
    };

    public string Format() => Enabled ? "v1:On" : "v1:Off";
    public override string ToString() => Enabled ? "On" : "Off";
}
