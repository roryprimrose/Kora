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
    /// Input growth of every later Claude round for each earlier tool exchange at the smallest reply size: two copies of
    /// a call input (at most 2,048 bytes, settings navigation or a script) and its result (at most 4,096 bytes), each
    /// allowing doubled JSON re-escaping: 2 × 2 × (2,048 + 4,096).
    /// </summary>
    public const int ClaudeConversationToolExchangeUtf8Bytes = 24_576;

    /// <summary>The smallest reply size's cumulative input for one hosted Claude conversation tool loop.</summary>
    public static int ClaudeConversationInputUtf8Bytes => ClaudeConversationInputUtf8BytesFor(MaximumOutputUtf8Bytes);

    /// <summary>The ceiling of every Claude conversation input budget: the one for the largest reply size.</summary>
    public static int MaximumClaudeConversationInputUtf8Bytes =>
        ClaudeConversationInputUtf8BytesFor(ModelReplySizes.MaximumOutputUtf8Bytes);

    /// <summary>
    /// One earlier exchange's growth for a turn budget: a larger reply size lets a script's input reach half the budget
    /// and its result a quarter, so they replace the smallest size's call and result bounds when larger.
    /// </summary>
    public static int ClaudeConversationToolExchangeUtf8BytesFor(int turnOutputUtf8Bytes) =>
        2 * 2 * (Math.Max(2_048, Scripts.ConversationScriptTool.MaximumInputUtf8Bytes(turnOutputUtf8Bytes))
            + Math.Max(4_096, Scripts.ConversationScriptTool.MaximumResultUtf8Bytes(turnOutputUtf8Bytes)));

    /// <summary>
    /// Cumulative input for one hosted Claude conversation tool loop: every round re-sends its first-round input, and
    /// the serial history re-sends at most MaximumCalls × (MaximumCalls + 1) / 2 earlier exchanges.
    /// </summary>
    public static int ClaudeConversationInputUtf8BytesFor(int turnOutputUtf8Bytes) =>
        MaximumRounds * ClaudeConversationHistoryRoundUtf8Bytes
        + MaximumCalls * (MaximumCalls + 1) / 2 * ClaudeConversationToolExchangeUtf8BytesFor(turnOutputUtf8Bytes);

    /// <summary>
    /// The largest single Claude conversation request for a turn budget: one copy of the first round (history, request
    /// and tool declarations), every earlier exchange at this size and the turn's own written output. Every token is at
    /// least one UTF-8 byte, so a token limit of this many bytes always admits the whole request.
    /// </summary>
    public static int ClaudeConversationRequestInputUtf8BytesFor(int turnOutputUtf8Bytes) =>
        ClaudeConversationHistoryRoundUtf8Bytes / 2
        + MaximumCalls * ClaudeConversationToolExchangeUtf8BytesFor(turnOutputUtf8Bytes) / 2
        + turnOutputUtf8Bytes;

    /// <summary>
    /// Cumulative input for one local Ollama ordinary conversation tool loop at the smallest reply size. Every round
    /// re-sends the conversation tool declarations and policy, so a clarification, a tool call and the answer (three
    /// rounds) exceed the shared 32 KiB bound once the screen tools are advertised. Each physical request remains within
    /// <see cref="MaximumInputUtf8Bytes"/> at that size.
    /// </summary>
    public const int LocalConversationInputUtf8Bytes = 65_536;

    /// <summary>
    /// Provisional, unmeasured cumulative input for one Copilot conversation tool loop:
    /// seven 65,536-byte rounds plus 21 re-sent 12,288-byte exchanges. Replace this placeholder with C6 pinned-runtime
    /// measurements before enabling Copilot tools; the measured budget must not exceed the 917,504-byte hard cap.
    /// This budget does not admit a route or qualify a transport.
    /// </summary>
    public const int CopilotConversationInputUtf8Bytes = 716_800;

    /// <summary>
    /// How much a larger reply size's script and its result can add to every later local request, beyond the smallest
    /// size's 2,048-byte script and 1,024-byte result.
    /// </summary>
    public static int LocalConversationScriptGrowthUtf8Bytes(int turnOutputUtf8Bytes) =>
        Scripts.ConversationScriptTool.MaximumInputUtf8Bytes(turnOutputUtf8Bytes)
        + Scripts.ConversationScriptTool.MaximumResultUtf8Bytes(turnOutputUtf8Bytes)
        - Scripts.ConversationScriptTool.MaximumInputUtf8Bytes(MaximumOutputUtf8Bytes)
        - Scripts.ConversationScriptTool.MaximumResultUtf8Bytes(MaximumOutputUtf8Bytes);

    /// <summary>
    /// The exact cumulative input budget of one tool loop. Hosted Claude, Copilot and local Ollama conversations, whose
    /// constraints can only narrow their tools, receive larger budgets; Claude's and the local model's grow with the
    /// reply size they captured. Every other mode and provider keeps its shared or constrained bound.
    /// </summary>
    public static int InputBudget(ModelToolMode mode, ModelProviderIdentity provider, ModelTurnConstraints? constraints) =>
        mode != ModelToolMode.InteractiveConversation ? constraints?.InputUtf8Bytes ?? MaximumInputUtf8Bytes
        : provider switch
        {
            ModelProviderIdentity.Claude => ClaudeConversationInputUtf8BytesFor(TurnOutputUtf8Bytes(constraints)),
            ModelProviderIdentity.Copilot => CopilotConversationInputUtf8Bytes,
            ModelProviderIdentity.Ollama => LocalConversationInputUtf8Bytes
                + (MaximumRounds - 1) * LocalConversationScriptGrowthUtf8Bytes(TurnOutputUtf8Bytes(constraints)),
            _ => constraints?.InputUtf8Bytes ?? MaximumInputUtf8Bytes,
        };

    /// <summary>
    /// The largest single request of one tool loop. The local conversation's larger cumulative budget never widens one
    /// physical request beyond the shared bound, except by the room a larger reply size's script and result need; other
    /// loops are bounded by their cumulative budget alone.
    /// </summary>
    public static int RequestInputBudget(ModelToolMode mode, ModelProviderIdentity provider, ModelTurnConstraints? constraints) =>
        mode == ModelToolMode.InteractiveConversation && provider == ModelProviderIdentity.Ollama
            ? MaximumInputUtf8Bytes + LocalConversationScriptGrowthUtf8Bytes(TurnOutputUtf8Bytes(constraints))
            : InputBudget(mode, provider, constraints);
}
