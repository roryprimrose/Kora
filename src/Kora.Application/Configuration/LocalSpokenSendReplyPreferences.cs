using Kora.Core.Dependencies;
using Kora.Core.Voice;

namespace Kora.Application.Configuration;

public sealed class LocalSpokenSendReplyPreferences : IConversationalReplyPreferences
{
    private readonly AutomaticVoiceReplyPreferences preferences;

    public LocalSpokenSendReplyPreferences(IApplicationDataPaths paths) : this(new LocalPreferenceStore(paths)) { }
    internal LocalSpokenSendReplyPreferences(IPreferenceStore store) => preferences = new(store);

    public bool? Load() => preferences.Load();
    public bool? ReadBack() => preferences.ReadBack();
    public void BeginWrite() => preferences.BeginWrite();
    public void Save(bool enabled) => preferences.Save(enabled);
    public void ConfirmWrite() => preferences.ConfirmWrite();
}
