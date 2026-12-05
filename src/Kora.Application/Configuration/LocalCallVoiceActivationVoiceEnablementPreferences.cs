using Kora.Core.Dependencies;

namespace Kora.Application.Configuration;

public sealed class LocalCallVoiceActivationVoiceEnablementPreferences
{
    private const string FileName = "call-voice-activation-voice-enablement.txt";
    private const string PendingFileName = "call-voice-activation-voice-enablement-unconfirmed.txt";
    private readonly IPreferenceStore store;

    public LocalCallVoiceActivationVoiceEnablementPreferences(IApplicationDataPaths paths) : this(new LocalPreferenceStore(paths)) { }
    internal LocalCallVoiceActivationVoiceEnablementPreferences(IPreferenceStore store) => this.store = store;

    public CallVoiceActivationVoiceEnablement Load()
    {
        if (store.ReadText(PendingFileName, 16) is not null)
        { throw new InvalidDataException("Call voice activation voice enablement write is unconfirmed. Inspect saved state and audit before recovery."); }
        return ReadBack();
    }

    public CallVoiceActivationVoiceEnablement ReadBack() => store.ReadText(FileName, 32) is { } value
        ? CallVoiceActivationVoiceEnablement.Parse(value) : CallVoiceActivationVoiceEnablement.Off;

    public void BeginWrite() => store.WriteText(PendingFileName, "1");
    public void Save(CallVoiceActivationVoiceEnablement value) => store.WriteText(FileName, value.Format());
    public void ConfirmWrite() => store.Delete(PendingFileName);
}
