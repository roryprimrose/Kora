using Kora.Core.Hosting;
using Kora.Core.Scripts;

namespace Kora.Application.Scripts;

/// <summary>One original-user script run.</summary>
public sealed record ScriptRunRequest(HostRequest Request, ScriptIdentity Identity, ScriptRunDefinition Script,
    ScriptPermissionPresenter Present, Func<bool> Admitted)
{
    internal Action? ExecutionAdmitted { get; init; }
}
