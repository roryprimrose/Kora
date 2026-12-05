using System.Collections.Immutable;

using Kora.Core.Auditing;
using Kora.Core.Hosting;

namespace Kora.Core.Authorization.FileAccess;

/// <summary>Selects the Active rules a transition may observe and change: one skill source, or one exact rule.</summary>
public sealed record FileAccessRuleSelector
{
    private FileAccessRuleSelector(FileAccessScriptIdentity? script, HostId<ApprovalIdentity>? ruleId)
    {
        Script = script;
        RuleId = ruleId;
    }

    public FileAccessScriptIdentity? Script { get; }
    public HostId<ApprovalIdentity>? RuleId { get; }

    public static FileAccessRuleSelector ForScript(FileAccessScriptIdentity script) =>
        new(script ?? throw new ArgumentNullException(nameof(script)), null);

    public static FileAccessRuleSelector ForRule(HostId<ApprovalIdentity> ruleId)
    {
        ruleId.Validate();
        return new(null, ruleId);
    }

    public bool Selects(FileAccessRule rule) =>
        rule is not null && (Script is { } script ? rule.Script.IsSameSource(script) : rule.Id == RuleId.GetValueOrDefault());
}
