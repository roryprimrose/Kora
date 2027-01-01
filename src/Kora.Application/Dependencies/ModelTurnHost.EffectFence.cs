using Kora.Core.Storage;
using Kora.Core.Tools;

namespace Kora.Application.Dependencies;

public sealed partial class ModelTurnHost
{
    /// <summary>
    /// Durably disqualifies the dispatched conversation from recovery before an effect that its store does not record
    /// atomically. The effect runs only after a confirmed mark, and still applies its own admission afterwards.
    /// </summary>
    private async ValueTask<CapabilityReply> InvokeAfterEffectBoundaryAsync(ModelTurn turn, Func<bool> admitted,
        Func<ValueTask<CapabilityReply>> effect, CancellationToken token)
    {
        if (await EnterEffectBoundaryAsync(workspace, turn, admitted, token).ConfigureAwait(false) is { } refused)
        {
            ToolDenied(logger);
            return new(CapabilityOutcome.Unavailable, refused);
        }
        return await effect().ConfigureAwait(false);
    }

    /// <summary>
    /// The one pre-effect boundary for conversation effects whose store write does not itself prove a possible effect.
    /// Returns <see langword="null"/> when the effect may run, otherwise the refusal reason; cancellation propagates.
    /// </summary>
    internal static async ValueTask<string?> EnterEffectBoundaryAsync(ISessionWorkspaceStore workspace, ModelTurn turn,
        Func<bool> admitted, CancellationToken token)
    {
        // Set before awaiting: a mark may commit even when its confirmation is lost, so settlement can never claim none.
        turn.ConsequentialToolDispatched = true;
        // Turns without a dispatched conversation message keep their own existing gates.
        if (turn.ConversationTarget is null) { return null; }
        if (workspace is not IConversationRecoveryStore recovery) { return "conversation-effect-boundary-unavailable"; }
        try
        {
            await recovery.DisqualifyRecoveryAsync(turn.Provenance, turn.SessionGeneration, admitted, token)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or InvalidDataException)
        { return "conversation-effect-boundary-unconfirmed"; }
        // Admission can change between the confirmed mark and the effect.
        token.ThrowIfCancellationRequested();
        return admitted() ? null : "conversation-effect-boundary-unconfirmed";
    }
}
