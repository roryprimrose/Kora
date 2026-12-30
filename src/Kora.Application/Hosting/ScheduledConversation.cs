using Kora.Core.Automations;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

internal sealed record ScheduledConversation(HostRequest Request, ProviderProfileTuple Model, IAutomationAdmission Admission)
{
    private readonly long ownerRevision = Admission.OwnerRevision;
    private Func<bool>? privateSource;
    internal ModelTurnReason Preflight { get; set; }
    internal bool DispatchAttempted { get; set; }
    internal (ProviderCatalogueObservation Observation, Func<bool> Current)? PrivateMetadata { get; set; }
    internal bool Current() => Admission.CanDispatch && Admission.OwnerRevision == ownerRevision
        && (Volatile.Read(ref privateSource)?.Invoke() ?? true);
    internal bool ModelCurrent() => Current() && (PrivateMetadata?.Current() ?? true);

    internal bool BindPrivateSource(ISessionWorkspaceAccess access)
    {
        // Capture the private generation only after unlock. A later closure retires that source permanently.
        var revision = access.ControlRevision;
        bool Live() => Admission.CanManage && access.CanInspect && access.CanControl && access.ControlRevision == revision;
        Interlocked.CompareExchange(ref privateSource, Live, null);
        return Current();
    }

    internal static bool Allows(ModelProviderMode mode, ProviderService service) =>
        mode == ModelProviderMode.HostedPreferred
        || service == ProviderService.Local && mode is ModelProviderMode.LocalOnly or ModelProviderMode.LocalFirst;

    internal SessionWorkspaceEntry Target(string prompt) => new(new(Request.SessionId, new(1), true),
        new(Request.SessionId, new(1), SessionName.Derive(prompt) ?? new("Scheduled session")));
}
