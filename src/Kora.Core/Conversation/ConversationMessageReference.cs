using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

public sealed record ConversationMessageReference(HostRequest Request, HostRevision Generation, long Sequence, long Revision)
{
    public static ConversationMessageReference From(ConversationMessage message) =>
        new(message.Request, message.Generation, message.Sequence, message.Revision);

    public void Validate()
    {
        if (Request is null || Request.InvocationId is not null
            || Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice or RequestOrigin.Scheduled)
            || Generation.Value <= 0 || Sequence is <= 0 or > ConversationText.MaximumSessionMessages
            || Revision is < 1 or > 3)
        { throw new InvalidDataException("The exact conversation reference is invalid."); }
        Request.RequestId.Validate();
        Request.SessionId.Validate();
        Request.TaskId.Validate();
    }
}
