namespace Kora.Core.Scripts;

/// <summary>
/// Runs reviewed script text in a restricted session. Files require a separately admitted contained
/// profile and host-brokered operations; an ambient profile refuses them. A returned result means
/// the run's processes have joined.
/// </summary>
public interface IScriptHost
{
    /// <summary>Identifies this host's trusted bootstrap; not a runtime qualification.</summary>
    string ImplementationDigest { get; }
    bool IsQuiescent { get; }
    Task<ScriptRunResult> RunAsync(ScriptRunDefinition script, IScriptRunHandler handler, CancellationToken cancellationToken);
}
