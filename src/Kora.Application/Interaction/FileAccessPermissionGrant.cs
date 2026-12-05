using System.Globalization;

using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;

namespace Kora.Application.Interaction;

/// <summary>A typed inventory row for one Active script file-access rule; it keeps its own enforcement and storage.</summary>
public sealed record FileAccessPermissionGrant(FileAccessRule Rule) : PermissionGrantRecord
{
    public override string Name => Rule.Scope.Location.Path.Value;

    public override string Summary => "File access: " + Rule.Effect switch
    {
        FileAccessRuleEffect.Allow => "Allow ",
        FileAccessRuleEffect.Never => "Never allow ",
        _ => "Denied this session ",
    } + Rule.Access.ToString().ToLowerInvariant() + " (" + Rule.Lifetime switch
    {
        OperationGrantScope.Once => "this run",
        OperationGrantScope.Session => "this session",
        _ => Rule.Effect == FileAccessRuleEffect.Allow ? "always" : "until removed",
    } + ")";

    public override string Detail => Rule.Script.SkillId + " from " + Rule.Script.SourcePartition + " | "
        + (Rule.Scope.Coverage == FileAccessCoverage.Exact ? "exact item" : "folder and contents")
        + " | revision " + Rule.Revision.Value.ToString(CultureInfo.InvariantCulture)
        + " | uses " + Rule.UseCount.ToString(CultureInfo.InvariantCulture);

    public override PermissionGrantTarget Target { get; } = new(PermissionGrantArtifactKind.FileAccess);
}
