namespace Kora.Core.Scripts;

/// <summary>Kora's decisions for one run. The host waits for each answer; the run's time limit pauses meanwhile.</summary>
public interface IScriptRunHandler
{
    /// <summary>Shows the whole script and what it could use; true starts the run.</summary>
    Task<bool> ReviewAsync(ScriptStaticReview review, CancellationToken cancellationToken);
    Task<ScriptAccessDecision> RequestAccessAsync(ScriptAccessRequest request, CancellationToken cancellationToken);
    /// <summary>Registers file authority only after the host has admitted a contained process.</summary>
    Task BeginFileAccessAsync(CancellationToken cancellationToken, Action<bool>? waitingForAnswer = null);
    /// <summary>Executes a request through the host's file broker, never through worker ambient access.</summary>
    Task<ScriptFileResult> RequestFileAsync(ScriptFileRequest request, CancellationToken cancellationToken);
}
