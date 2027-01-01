using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Tools;
using Kora.Tools.Presentation;

namespace Kora.Application.Dependencies;

public sealed partial class ModelTurnHost
{
    private Func<SurfaceVisibility, Func<bool>, CancellationToken, Task<bool>>? visibility;

    public void BindVisibility(Func<SurfaceVisibility, Func<bool>, CancellationToken, Task<bool>>? present) =>
        Volatile.Write(ref visibility, present);

    private async ValueTask<CapabilityReply> SetVisibilityAsync(ModelTurn turn, string input, CancellationToken token)
    {
        var present = Volatile.Read(ref visibility);
        if (present is null) { return new(CapabilityOutcome.Unavailable, "visibility-not-bound"); }
        if (turn.Context.ToolMode != ModelToolMode.InteractiveConversation || turn.Scheduled is not null || turn.IsConversationRetry
            || turn.Provenance.Request.InvocationId is not null
            || turn.Provenance.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || !turn.TryRequestVisibility())
        { return new(CapabilityOutcome.Denied, "visibility-source-not-admitted"); }
        var parsed = CapabilityInputPolicy.Read(SurfaceVisibilityTool.Descriptor, input);
        if (parsed.Visibility is not { } action) { return new(CapabilityOutcome.Denied, parsed.DenialReason!); }
        bool Current() => !disposed && turn.IsRunning && host.IsCurrentHost && access.CanControl && access.CanInspect
            && access.ControlRevision == turn.ControlRevision && turn.ContextCurrent(time) && ConsumerAdmissionCurrent(turn)
            && CapabilityUseCurrent(turn) && ReferenceEquals(present, Volatile.Read(ref visibility))
            && !token.IsCancellationRequested;
        try
        {
            return await InvokeAfterEffectBoundaryAsync(turn, Current,
                () => new(SetVisibility.ExecuteAsync(action, Current, present, token)), token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            ToolDenied(logger);
            return new(CapabilityOutcome.Unavailable, "visibility-not-confirmed");
        }
    }
}
