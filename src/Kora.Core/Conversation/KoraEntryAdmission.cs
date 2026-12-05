using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

/// <summary>
/// Captured when a command is sent from a chat or spoken to the current chat, before it runs: the exact session,
/// its position in the conversation and the original command. It records where Kora's reply belongs; it never
/// authorizes the command itself.
/// </summary>
public sealed record KoraEntryAdmission(HostRequest Request, HostRevision Generation, long MetadataRevision,
    long AfterMessageSequence, DateTimeOffset SubmittedAt, string Command)
{
    public void Validate()
    {
        if (Request is null || Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || Request.InvocationId is not null
            || !ConversationMessageProvenance.IsValidGeneration(Generation.Value) || MetadataRevision < 0
            || AfterMessageSequence is < 0 or > ConversationText.MaximumSessionMessages
            || SubmittedAt.Offset != TimeSpan.Zero || Command is null)
        { throw new InvalidDataException("The chat command admission is invalid."); }
        Request.RequestId.Validate();
        Request.SessionId.Validate();
        Request.TaskId.Validate();
        ConversationText.Validate(Command, submission: true);
    }
}
