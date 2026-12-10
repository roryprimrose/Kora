using System.Collections.Immutable;

using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Storage;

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
    public ImmutableArray<HostId<ApprovalIdentity>> RuleIds { get; private init; } = [];

    public static FileAccessRuleSelector ForRules(IEnumerable<HostId<ApprovalIdentity>> ruleIds)
    {
        ArgumentNullException.ThrowIfNull(ruleIds);
        var ids = ruleIds.ToImmutableArray();
        if (ids.Length is < 1 or > FileAccessRulePage.MaximumRules || ids.Distinct().Count() != ids.Length)
        { throw new ArgumentException("Select a bounded nonempty set of unique file-access rules.", nameof(ruleIds)); }
        foreach (var id in ids) { id.Validate(); }
        return new(null, null) { RuleIds = ids };
    }

    public static FileAccessRuleSelector ForScript(FileAccessScriptIdentity script) =>
        new(script ?? throw new ArgumentNullException(nameof(script)), null);

    public static FileAccessRuleSelector ForRule(HostId<ApprovalIdentity> ruleId)
    {
        ruleId.Validate();
        return new(null, ruleId);
    }

    public bool Selects(FileAccessRule rule) =>
        rule is not null && (Script is { } script ? rule.Script.IsSameSource(script)
            : !RuleIds.IsEmpty ? RuleIds.Contains(rule.Id) : rule.Id == RuleId.GetValueOrDefault());
}
