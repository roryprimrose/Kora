using System.Collections.Immutable;
using System.Text.Json;

using Kora.Core.Authorization;

namespace Kora.Core.Conversation;

public sealed record ConversationPage(WorkSessionAuthorization Session, long HeadRevision, long Ceiling,
    ImmutableArray<ConversationMessage> Messages, ConversationCursor? Next)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public ImmutableArray<Kora.Core.Interaction.HostQuestionKey> Clarifications { get; init; } = [];

    public static byte[] Serialize(ConversationPage page) => JsonSerializer.SerializeToUtf8Bytes(page);
}
