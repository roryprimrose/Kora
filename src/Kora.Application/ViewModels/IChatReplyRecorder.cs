using Kora.Core.Conversation;

namespace Kora.Application.ViewModels;

/// <summary>Keeps Kora's replies to spoken commands in the current chat.</summary>
public interface IChatReplyRecorder
{
    /// <summary>Binds a reply to the current chat before the command runs; null when no chat can keep it.</summary>
    Task<KoraEntryAdmission?> AdmitSpokenCommandAsync(string command);

    Task RetainAsync(KoraEntryAdmission admission, ChatCommandResult reply);
}
