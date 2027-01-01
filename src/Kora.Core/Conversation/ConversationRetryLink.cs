using System.Text.Json.Serialization;
using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

public sealed record ConversationRetryLink(HostRequest Attempt, HostRevision Generation, long Sequence,
    ConversationMessageReference Source, ConversationMessageReference? PrefixTail, ConversationPathHead Before)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ConversationRetryTail? PreservedTail { get; init; }

    [JsonIgnore]
    public bool PreservesTail => PreservedTail is not null;
}
