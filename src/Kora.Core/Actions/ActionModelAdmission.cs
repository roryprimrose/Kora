namespace Kora.Core.Actions;

/// <summary>Host-owned workflow-request policy; never user-answer or execution authority.</summary>
public static class ActionModelAdmission
{
    // Everything except these bounded review/presentation families is host-only, including unknown IDs.
    // This excludes answers, grants, consent, capture, destructive commits, maintenance, credentials,
    // ownership/risk/receipt mechanics, unrestricted execution and speaker-profile enrollment.
    public static bool IsHostOnly(string actionId) => actionId is not
        ("presentation.navigate" or "presentation.find" or Tools.SurfaceVisibilityTool.Id or "settings.propose_change");

    public static bool CanRequest(ActionDescriptor? descriptor) =>
        descriptor is not null && !IsHostOnly(descriptor.Id) && descriptor.PendingReason is null
        && descriptor.RiskClass is ActionRiskClass.NavigationOrStop or ActionRiskClass.ReadDisclosureOrMutation;
}
