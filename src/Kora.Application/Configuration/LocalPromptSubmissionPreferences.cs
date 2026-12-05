using Kora.Core.Conversation;
using Kora.Core.Dependencies;

namespace Kora.Application.Configuration;

public sealed class LocalPromptSubmissionPreferences
{
    private readonly IPreferenceStore store;
    private const string FileName = "prompt-submission-defaults.txt";
    private const string PendingFileName = "prompt-submission-defaults-unconfirmed.txt";

    public LocalPromptSubmissionPreferences(IApplicationDataPaths paths) : this(new LocalPreferenceStore(paths)) { }
    internal LocalPromptSubmissionPreferences(IPreferenceStore store) => this.store = store;

    public PromptSubmissionDefaults? Load()
    {
        if (store.ReadText(PendingFileName) is not null)
        { throw new InvalidDataException("Prompt submission defaults are unconfirmed. Inspect saved state and audit before repair."); }
        return ReadBack();
    }

    public PromptSubmissionDefaults? ReadBack() => PromptSubmissionDefaults.Parse(store.ReadText(FileName));
    public void BeginWrite() => store.WriteText(PendingFileName, "1");
    public void Save(PromptSubmissionDefaults defaults) => store.WriteText(FileName, defaults.Format());
    public void ConfirmWrite() => store.Delete(PendingFileName);
}
