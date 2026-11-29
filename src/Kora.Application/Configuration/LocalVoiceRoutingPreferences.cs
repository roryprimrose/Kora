using Kora.Core.Conversation.SessionRouting;
using Kora.Core.Dependencies;

namespace Kora.Application.Configuration;

public sealed class LocalVoiceRoutingPreferences
{
    private const string FileName = "voice-routing.txt";
    private const string PendingFileName = "voice-routing-unconfirmed.txt";
    private const int MaximumBytes = 256;
    private readonly IPreferenceStore store;

    public LocalVoiceRoutingPreferences(IApplicationDataPaths paths) : this(new LocalPreferenceStore(paths)) { }
    internal LocalVoiceRoutingPreferences(IPreferenceStore store) => this.store = store;

    /// <summary>Returns null when nothing is saved; callers apply <see cref="VoiceRoutingPreferences.Default"/> explicitly.</summary>
    public VoiceRoutingPreferences? Load()
    {
        if (store.ReadText(PendingFileName) is not null)
        { throw new InvalidDataException("The voice routing preference write is unconfirmed. Inspect saved state and audit before repair."); }
        return ReadBack();
    }

    public VoiceRoutingPreferences? ReadBack() =>
        store.ReadText(FileName, MaximumBytes) is { } text ? VoiceRoutingPreferences.Parse(text) : null;

    public void BeginWrite() => store.WriteText(PendingFileName, "1");
    public void Save(VoiceRoutingPreferences value) => store.WriteText(FileName, value.Format());
    public void ConfirmWrite() => store.Delete(PendingFileName);
}
