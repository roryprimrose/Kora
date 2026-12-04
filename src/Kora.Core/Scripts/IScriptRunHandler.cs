using Kora.Core.Skills;

namespace Kora.Core.Scripts;

/// <summary>Kora's decisions for one run. The host waits for each answer; the run's time limit pauses meanwhile.</summary>
public interface IScriptRunHandler
{
    /// <summary>Shows the whole script and what it could use; true starts the run.</summary>
    Task<bool> ReviewAsync(ScriptStaticReview review, CancellationToken cancellationToken);
    Task<ScriptAccessDecision> RequestAccessAsync(ScriptAccessRequest request, CancellationToken cancellationToken);
    /// <summary>True records the action for Kora to confirm and perform after the run has joined.</summary>
    Task<bool> RequestSessionActionAsync(FixedSessionAction action, CancellationToken cancellationToken);
}
