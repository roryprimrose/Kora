namespace Kora.Core.Dependencies;

public static partial class ModelToolProtocol
{
    /// <summary>
    /// The largest measured first round of a Settings-routed hosted Claude conversation, which is also its history bound.
    /// Every Claude round is charged twice (the Messages body and its count_tokens body), each holding the tool
    /// declarations and policy (6,281 measured bytes) plus up to one complete 32,768-byte hosted history envelope:
    /// 2 × (32,768 + 6,281) = 78,098, rounded up to 80 KiB for provider JSON re-escaping.
    /// </summary>
    public const int ClaudeConversationHistoryRoundUtf8Bytes = 81_920;

    /// <summary>
    /// Input growth of every later Claude round for each earlier tool exchange: two copies of a call input (at most
    /// 2,048 bytes, settings navigation) and its result (at most 4,096 bytes), each allowing doubled JSON re-escaping:
    /// 2 × 2 × (2,048 + 4,096).
    /// </summary>
    public const int ClaudeConversationToolExchangeUtf8Bytes = 24_576;

    /// <summary>
    /// Cumulative input for one hosted Claude conversation tool loop: every round re-sends its first-round input, and
    /// the serial history re-sends at most MaximumCalls × (MaximumCalls + 1) / 2 earlier exchanges.
    /// </summary>
    public static int ClaudeConversationInputUtf8Bytes =>
        MaximumRounds * ClaudeConversationHistoryRoundUtf8Bytes
        + MaximumCalls * (MaximumCalls + 1) / 2 * ClaudeConversationToolExchangeUtf8Bytes;

    /// <summary>
    /// The exact cumulative input budget of one tool loop. Only the hosted Claude conversation, whose constraints can
    /// only narrow its tools, receives the larger budget; every other mode and provider keeps its shared or constrained bound.
    /// </summary>
    public static int InputBudget(ModelToolMode mode, ModelProviderIdentity provider, ModelTurnConstraints? constraints) =>
        mode == ModelToolMode.InteractiveConversation && provider == ModelProviderIdentity.Claude
            ? ClaudeConversationInputUtf8Bytes
            : constraints?.InputUtf8Bytes ?? MaximumInputUtf8Bytes;
}
