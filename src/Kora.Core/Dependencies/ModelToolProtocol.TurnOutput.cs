using Kora.Core.Conversation;

namespace Kora.Core.Dependencies;

public static partial class ModelToolProtocol
{
    /// <summary>
    /// Everything the model may write in one turn, including tool calls and the results charged back to it. An ordinary
    /// conversation captures its service's reply size in its constraints when the turn starts, and keeps it if its tools
    /// are later restricted; every other turn, and any smaller constraint, keeps the shared bound.
    /// </summary>
    public static int TurnOutputUtf8Bytes(ModelTurnConstraints? constraints) =>
        constraints is { Version: 2 or 3 } conversation
            ? Math.Max(conversation.OutputUtf8Bytes, MaximumOutputUtf8Bytes) : MaximumOutputUtf8Bytes;

    /// <summary>The largest complete final answer: the turn budget, which one conversation answer can always retain.</summary>
    public static int AnswerOutputUtf8Bytes(ModelTurnConstraints? constraints) =>
        Math.Min(TurnOutputUtf8Bytes(constraints), ConversationResponse.MaximumAnswerUtf8Bytes);
}
