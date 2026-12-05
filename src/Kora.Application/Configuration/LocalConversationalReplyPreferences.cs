using Kora.Core.Voice;
using Kora.Core.Dependencies;

namespace Kora.Application.Configuration;

public sealed class LocalConversationalReplyPreferences : IConversationalReplyPreferences
{
    private readonly AutomaticVoiceReplyPreferences preferences;

    public LocalConversationalReplyPreferences(IApplicationDataPaths paths) : this(new LocalPreferenceStore(paths)) { }
    internal LocalConversationalReplyPreferences(IPreferenceStore store) => preferences = new(store);

    public bool? Load() => preferences.Load();
    public bool? ReadBack() => preferences.ReadBack();
    public void BeginWrite() => preferences.BeginWrite();
    public void Save(bool enabled) => preferences.Save(enabled);
    public void ConfirmWrite() => preferences.ConfirmWrite();
}
