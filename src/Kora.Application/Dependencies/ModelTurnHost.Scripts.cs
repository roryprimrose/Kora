using System.Runtime.CompilerServices;

using Kora.Application.Scripts;
using Kora.Core.Dependencies;

namespace Kora.Application.Dependencies;

public sealed partial class ModelTurnHost
{
    private readonly ConditionalWeakTable<ModelTurn, ConversationScriptTool.Invocation> conversationScripts = new();

    internal void BindConversationScript(ModelTurn turn, ConversationScriptTool.Invocation invocation)
    {
        if (turn.Owner != owner || turn.Context.ToolMode != ModelToolMode.InteractiveConversation
            || turn.Context.Constraints?.Version != 3
            || turn.Provenance.Selection.Provider is not (ModelProviderIdentity.Ollama or ModelProviderIdentity.Claude)
            || !conversationScripts.TryAdd(turn, invocation))
        { throw new InvalidOperationException("A model-written script requires its original admitted conversation turn."); }
        invocation.EffectBoundary = (admitted, token) => EnterEffectBoundaryAsync(workspace, turn, admitted, token);
    }
}
