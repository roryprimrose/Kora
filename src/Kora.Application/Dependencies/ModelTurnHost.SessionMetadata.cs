using System.Runtime.CompilerServices;

using Kora.Application.Tools;
using Kora.Core.Dependencies;

namespace Kora.Application.Dependencies;

public sealed partial class ModelTurnHost
{
    private readonly ConditionalWeakTable<ModelTurn, SessionMetadataInvocation> sessionMetadata = new();
    private readonly ConditionalWeakTable<ModelTurn, ConversationMetadataTool.Invocation> conversationMetadata = new();

    internal void BindConversationMetadata(ModelTurn turn, ConversationMetadataTool.Invocation invocation)
    {
        if (turn.Owner != owner || turn.Context.ToolMode != ModelToolMode.InteractiveConversation
            || turn.Context.Constraints?.Version != 3
            || turn.Provenance.Selection.Provider is not (ModelProviderIdentity.Ollama or ModelProviderIdentity.Claude or ModelProviderIdentity.Copilot)
            || !conversationMetadata.TryAdd(turn, invocation))
        { throw new InvalidOperationException("Fresh metadata requires its original admitted conversation turn."); }
    }

    internal void BindSessionMetadata(ModelTurn turn, SessionMetadataInvocation invocation)
    {
        if (turn.Owner != owner || turn.Context.ToolMode != ModelToolMode.SessionMetadata
            || turn.Provenance.Selection.Provider != ModelProviderIdentity.Ollama
            || !sessionMetadata.TryAdd(turn, invocation))
        { throw new InvalidOperationException("Metadata requires the original local host turn and separate one-use review."); }
    }

    private async ValueTask<bool> ResourceSourcesCurrentAsync(ModelTurn turn, CancellationToken token) =>
        (turn.Context.ToolMode != ModelToolMode.SessionMetadata
            || sessionMetadata.TryGetValue(turn, out var invocation) && await invocation.ValidateAsync(token).ConfigureAwait(false))
        && (!conversationMetadata.TryGetValue(turn, out var ordinary)
            || await ordinary.ValidateAsync(token).ConfigureAwait(false))
        && (!conversationPages.TryGetValue(turn, out var page)
            || await page.ValidateAsync(token).ConfigureAwait(false))
        && (!conversationMcp.TryGetValue(turn, out var mcp)
            || await mcp.ValidateAsync(token).ConfigureAwait(false))
        && (!conversationScripts.TryGetValue(turn, out var script)
            || await script.ValidateAsync(token).ConfigureAwait(false));
}
