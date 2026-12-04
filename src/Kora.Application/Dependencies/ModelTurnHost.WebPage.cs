using System.Runtime.CompilerServices;
using Kora.Application.Network;
using Kora.Core.Dependencies;

namespace Kora.Application.Dependencies;

public sealed partial class ModelTurnHost
{
    private readonly ConditionalWeakTable<ModelTurn, LocalWebPageWorkflow> webPages = new();
    private readonly ConditionalWeakTable<ModelTurn, ConversationWebPageTool.Invocation> conversationPages = new();

    internal async Task ValidateConversationPageSourceAsync(ModelTurn turn, CancellationToken token)
    {
        var reason = await RevalidateAsync(turn, token).ConfigureAwait(false);
        if (reason == ModelTurnReason.None) { reason = await RevalidateProfileAsync(turn, token).ConfigureAwait(false); }
        if (reason == ModelTurnReason.None) { reason = await RevalidateAsync(turn, token).ConfigureAwait(false); }
        if (reason != ModelTurnReason.None)
        { throw new InvalidOperationException("The original page turn or selected-provider authority is no longer admitted."); }
    }

    internal void BindConversationPage(ModelTurn turn, ConversationWebPageTool.Invocation invocation)
    {
        if (turn.Owner != owner || turn.Context.ToolMode != ModelToolMode.InteractiveConversation
            || turn.Context.Constraints?.Version != 3
            || turn.Provenance.Selection.Provider is not (ModelProviderIdentity.Ollama or ModelProviderIdentity.Claude or ModelProviderIdentity.Copilot)
            || !conversationPages.TryAdd(turn, invocation))
        { throw new InvalidOperationException("Fresh page retrieval requires its original admitted conversation turn."); }
    }

    internal void BindWebPage(ModelTurn turn, LocalWebPageInvocation invocation)
        => BindWebPage(turn, new LocalWebPageWorkflow([(invocation.Destination, invocation)]));

    internal void BindWebPage(ModelTurn turn, LocalWebPageWorkflow invocation)
    {
        if (turn.Owner != owner || turn.Context.ToolMode != ModelToolMode.LocalWebPage
            || turn.Provenance.Selection.Provider != ModelProviderIdentity.Ollama || !webPages.TryAdd(turn, invocation))
        { throw new InvalidOperationException("Only a fresh exact local web-page turn can bind a destination."); }
    }
}
