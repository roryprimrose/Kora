using Kora.Core.Dependencies;
using Kora.Core.Voice;

namespace Kora.Application.Configuration;

public sealed class AutomaticVoiceReplyPreferences : IConversationalReplyPreferences
{
    private const string FileName = "automatic-voice-replies.txt";
    private const string PendingFileName = "automatic-voice-replies-unconfirmed.txt";
    private readonly IPreferenceStore store;

    public AutomaticVoiceReplyPreferences(IApplicationDataPaths paths) : this(new LocalPreferenceStore(paths)) { }
    internal AutomaticVoiceReplyPreferences(IPreferenceStore store) => this.store = store;

    public bool? Load()
    {
        RequireConfirmed(PendingFileName);
        return ReadBack();
    }

    public bool? ReadBack()
    {
        if (ReadChoice(FileName) is { } saved) { return saved; }
        RequireConfirmed("conversational-replies-unconfirmed.txt");
        RequireConfirmed("spoken-send-replies-unconfirmed.txt");
        var conversational = ReadChoice("conversational-replies.txt");
        var spokenSend = ReadChoice("spoken-send-replies.txt");
        return conversational is not false && spokenSend is not false;
    }

    public void BeginWrite() => store.WriteText(PendingFileName, "1");
    public void Save(bool enabled) => store.WriteText(FileName, enabled ? "On" : "Off");
    public void ConfirmWrite() => store.Delete(PendingFileName);

    private bool? ReadChoice(string fileName) => store.ReadText(fileName) switch
    {
        null => null,
        "Off" => false,
        "On" => true,
        _ => throw new InvalidDataException("The saved automatic voice reply preference is invalid."),
    };

    private void RequireConfirmed(string fileName)
    {
        if (store.ReadText(fileName) is not null)
        { throw new InvalidDataException("Automatic voice reply preference is unconfirmed. Inspect saved state and audit before repair."); }
    }
}
