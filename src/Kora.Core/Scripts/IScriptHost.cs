namespace Kora.Core.Scripts;

/// <summary>
/// Runs reviewed script text in a restricted session whose every file, folder, program, web address and
/// Kora action is asked of the handler first. A returned result means the run's processes have joined.
/// </summary>
public interface IScriptHost
{
    /// <summary>Identifies this host's trusted bootstrap; not a runtime qualification.</summary>
    string ImplementationDigest { get; }
    bool IsQuiescent { get; }
    Task<ScriptRunResult> RunAsync(ScriptRunDefinition script, IScriptRunHandler handler, CancellationToken cancellationToken);
}
