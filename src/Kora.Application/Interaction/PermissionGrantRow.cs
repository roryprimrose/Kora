using Kora.Core.Authorization;
using Kora.Core.Network;

namespace Kora.Application.Interaction;

public sealed record PermissionGrantRow(PermissionGrantRecord Grant, string ScopeHeading)
{
    public bool HasScopeHeading => ScopeHeading.Length != 0;
    public string Name => Grant is ExactOperationPermissionGrant exact
        ? exact.Target?.Label ?? "Recorded target unavailable" : Grant.Name;
    public string Kind => Grant switch
    {
        UriPermissionGrant => "Website rule",
        FileAccessPermissionGrant file => file.Summary,
        ExactOperationPermissionGrant { Summary: WebPageAccessBinding.ActionId } => "Read a web page",
        ExactOperationPermissionGrant { Summary: "script.run" } => "Run a script",
        ExactOperationPermissionGrant { Summary: "script.program" } => "Let a script use a program",
        ExactOperationPermissionGrant { Summary: "script.web" } => "Let a script use a website",
        _ => Grant.Target is null ? "Action permission" : Grant.ArtifactType + " permission",
    };
    public bool CanReviewRemoval => Grant is not ExactOperationPermissionGrant exact
        || exact.Inspection.Grant.Status == OperationGrantStatus.Active;
    public string Limits => Grant switch
    {
        UriPermissionGrant => "Address match only. Reading a page needs separate permission.",
        ExactOperationPermissionGrant { Summary: WebPageAccessBinding.ActionId } page =>
            Describe(page.Inspection.Grant) + ". Only the originally approved address.",
        ExactOperationPermissionGrant exact => Describe(exact.Inspection.Grant),
        _ => Grant.Detail,
    };

    internal static string Describe(OperationGrant grant)
    {
        var scope = grant.Scope switch
        {
            OperationGrantScope.Perpetual => "Always",
            OperationGrantScope.Session => "This conversation",
            OperationGrantScope.Once => "One use",
            _ => "Never",
        };
        return grant.Status == OperationGrantStatus.Active ? scope : scope + " · " + grant.Status;
    }
}
