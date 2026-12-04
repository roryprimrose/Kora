using Kora.Core.Hosting;
using Kora.Core.Scripts;
using Kora.Core.Skills;

namespace Kora.Application.Scripts;

/// <summary>One original-user script run. Session actions not listed are refused.</summary>
public sealed record ScriptRunRequest(HostRequest Request, ScriptIdentity Identity, ScriptRunDefinition Script,
    ScriptPermissionPresenter Present, Func<bool> Admitted, IReadOnlyCollection<FixedSessionAction> SessionActions);
