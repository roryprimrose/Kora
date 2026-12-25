using System.Security.Cryptography;
using System.Text;

using Kora.Core.Authorization;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora.Core.Scripts;

/// <summary>Untrusted review content for local display only, never authority to run or share a script.</summary>
public sealed record SavedScriptInspection(string ScriptText, string Model, string Purpose, string Writer)
{
    public const string ModelPrefix = "model-script.";

    public static bool IsCurrent(ExactGrantInspection inspection, HostId<SessionIdentity>? managementSession)
    {
        var grant = inspection.Grant;
        var proposal = grant.ApprovedProposal;
        return grant.Status == OperationGrantStatus.Active
            && IsModelReview(proposal)
            && (grant.Scope is OperationGrantScope.Perpetual or OperationGrantScope.Never
                || grant.Scope == OperationGrantScope.Session && !inspection.OriginSessionRemoved
                    && inspection.OriginSession is { IsActive: true } origin
                    && origin.SessionId == managementSession && origin.SessionId == proposal.Request.SessionId
                    && origin.Generation == grant.SessionGeneration);
    }

    public static bool IsModelReview(HostOperationProposal proposal) =>
        proposal is { Effect: HostOperationEffect.BoundedWrite, Binding: { SourcePartition: "script-host", ActionId: "script.run" } binding }
        && binding.SkillId.StartsWith(ModelPrefix, StringComparison.Ordinal);

    public void Validate(HostOperationProposal proposal)
    {
        if (string.IsNullOrWhiteSpace(ScriptText)
            || Encoding.UTF8.GetByteCount(ScriptText) > ConversationScriptTool.MaximumInputUtf8Bytes(ModelReplySizes.MaximumOutputUtf8Bytes)
            || string.IsNullOrWhiteSpace(Model) || Model.Length > 128 || Model.Any(char.IsControl)
            || string.IsNullOrWhiteSpace(Writer) || Writer.Length > 128 || Writer.Any(char.IsControl)
            || string.IsNullOrWhiteSpace(Purpose) || Purpose.Length > ConversationScriptRequest.MaximumPurposeLength
            || Purpose.Any(char.IsControl))
        { throw new InvalidDataException("The saved script review is invalid."); }
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(ScriptText)));
        var binding = proposal.Binding;
        if (!IsModelReview(proposal) || !string.Equals(binding.SkillId, ModelPrefix + digest[..32], StringComparison.Ordinal)
            || !string.Equals(binding.TrackedContentDigest, digest, StringComparison.Ordinal)
            || !string.Equals(binding.DefinitionDigest, digest, StringComparison.Ordinal)
            || !string.Equals(binding.DeclaredResourceDigest, digest, StringComparison.Ordinal)
            || !string.Equals(binding.ResourceDigest, digest, StringComparison.Ordinal)
            || binding.Target != new PermissionGrantTarget(PermissionGrantArtifactKind.Tool,
                label: $"Script written by {Writer}: \"{Purpose}\""))
        { throw new InvalidDataException("The saved script does not match the reviewed permission."); }
    }

    public override string ToString() => nameof(SavedScriptInspection);
}
