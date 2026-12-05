using Kora.Core.Interaction;

namespace Kora.Core.Authorization.FileAccess;

/// <summary>Host-registered script identity: never supplied by worker or model text.</summary>
public sealed record FileAccessScriptIdentity
{
    public FileAccessScriptIdentity(string sourcePartition, string skillId, string scriptSetSha256)
    {
        SourcePartition = InteractionValidation.Identifier(sourcePartition);
        SkillId = InteractionValidation.Identifier(skillId);
        ScriptSetSha256 = InteractionValidation.Digest(scriptSetSha256);
    }

    public string SourcePartition { get; }
    public string SkillId { get; }
    public string ScriptSetSha256 { get; }

    /// <summary>Same skill and source regardless of script revision; Never rules and content revocation use this.</summary>
    public bool IsSameSource(FileAccessScriptIdentity other) =>
        other is not null && string.Equals(SourcePartition, other.SourcePartition, StringComparison.Ordinal)
        && string.Equals(SkillId, other.SkillId, StringComparison.Ordinal);
}
