using Kora.Core.Hosting;
using Kora.Core.Scripts;

namespace Kora.Application.Scripts;

/// <summary>One original-user script run.</summary>
public sealed record ScriptRunRequest(HostRequest Request, ScriptIdentity Identity, ScriptRunDefinition Script,
    ScriptPermissionPresenter Present, Func<bool> Admitted)
{
    /// <summary>Runs after an allowed review and before the script starts; a fault or cancellation stops the run.</summary>
    internal Func<CancellationToken, ValueTask>? ExecutionAdmitted { get; init; }
}
