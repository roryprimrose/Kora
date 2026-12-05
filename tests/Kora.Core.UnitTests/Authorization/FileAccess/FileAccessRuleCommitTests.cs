using System.Collections.Immutable;

using AwesomeAssertions;

using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Hosting;

using static Kora.Core.UnitTests.Authorization.FileAccess.FileAccessFixture;

namespace Kora.Core.UnitTests.Authorization.FileAccess;

public sealed class FileAccessRuleCommitTests
{
    private readonly HostRequest run = Run();

    private static FileAccessRuleCommit Commit(params FileAccessRule[] rules) =>
        new([.. rules], FileAccessAuditAction.Decide, SecurityAuditOutcome.Succeeded, "user-always");

    [Theory]
    [InlineData(FileAccessAuditAction.Decide, "file-access.decide")]
    [InlineData(FileAccessAuditAction.Use, "file-access.use")]
    [InlineData(FileAccessAuditAction.Deny, "file-access.deny")]
    [InlineData(FileAccessAuditAction.Automatic, "file-access.automatic")]
    [InlineData(FileAccessAuditAction.ReleaseRun, "file-access.release-run")]
    [InlineData(FileAccessAuditAction.ContentRevoke, "file-access.content-revoke")]
    [InlineData(FileAccessAuditAction.Revoke, "file-access.revoke")]
    [InlineData(FileAccessAuditAction.Narrow, "file-access.narrow")]
    public void AuditActionsHaveStableIdentifiers(FileAccessAuditAction action, string id)
    {
        (Commit() with { Action = action }).ActionId.Should().Be(id);
    }

    [Fact]
    public void NewRulesMustBelongToTheCurrentActiveSessionAndRun()
    {
        var before = new FileAccessRuleSnapshot(Session(run), SessionPermissionLevel.ReviewAll, []);
        var selector = FileAccessRuleSelector.ForScript(Script());
        Commit(Rule(run, Folder(@"C:\Data"), lifetime: OperationGrantScope.Once)).Validate(before, run, selector);
        Commit(Rule(run, Folder(@"C:\Data")).RecordUse(Created) with { Revision = new(1) }).Validate(before, run, selector);
        (Commit() with { Outcome = SecurityAuditOutcome.Denied }).Validate(before, run, selector);

        Reject(Commit(Rule(run, Folder(@"C:\Data")) with { Revision = new(2) }), before, run, selector);
        Reject(Commit(Rule(run, Folder(@"C:\Data")).End(FileAccessRule.RemovedReason) with { Revision = new(1) }), before, run, selector);
        Reject(Commit(Rule(run, Folder(@"C:\Data")) with { UseCount = 2, LastUsedAt = Created }), before, run, selector);
        Reject(Commit(Rule(run, Folder(@"C:\Data"))), before with { Session = Session(run, active: false) }, run, selector);
        Reject(Commit(Rule(Run(), Folder(@"C:\Data"))), before, run, selector);
        Reject(Commit(Rule(run, Folder(@"C:\Data"))), before with { Session = Session(Run()) }, run, selector);
        Reject(Commit(Rule(run, Folder(@"C:\Data"), generation: 2)), before, run, selector);
        var otherRun = Run(run.SessionId);
        Reject(Commit(Rule(otherRun, Folder(@"C:\Data"), lifetime: OperationGrantScope.Once)), before, run, selector);
        var root = new HostRequest(run.RequestId, run.SessionId, run.TaskId, run.Origin);
        Reject(Commit(Rule(run, Folder(@"C:\Data"), lifetime: OperationGrantScope.Once)), before, root, selector);
        Reject(Commit(Rule(run, Folder(@"C:\Data"), script: new("user.scripts", "other", HashA))), before, run, selector);
    }

    [Fact]
    public void ChangedRulesKeepProvenanceAdvanceOneRevisionAndOnlyNarrow()
    {
        var rule = Rule(run, Folder(@"C:\Data"));
        var before = new FileAccessRuleSnapshot(Session(run), SessionPermissionLevel.ReviewAll, [rule]);
        var selector = FileAccessRuleSelector.ForRule(rule.Id);
        Commit(rule.RecordUse(Created)).Validate(before, run, selector);
        Commit(rule.Narrow(Folder(@"C:\Data\photos"))).Validate(before, run, selector);
        Commit(rule.End(FileAccessRule.RemovedReason)).Validate(before, run, selector);
        var ended = rule.End(FileAccessRule.RemovedReason);

        Reject(Commit(rule), before, run, selector);
        Reject(Commit(ended with { Revision = new(3) }), before with { Rules = [ended] }, run, selector);
        Reject(Commit(rule with { Revision = new(3) }), before, run, selector);
        Reject(Commit(rule with { Revision = new(2), Scope = Folder(@"C:\") }), before, run, selector);
        Reject(Commit(rule with { Revision = new(2), Effect = FileAccessRuleEffect.Never }), before, run, selector);
        Reject(Commit(rule with { Revision = new(2), Lifetime = OperationGrantScope.Session }), before, run, selector);
        Reject(Commit(rule with { Revision = new(2), Script = Script(HashB) }), before, run, selector);
        Reject(Commit(rule with { Revision = new(2), Access = FileAccessKind.Delete }), before, run, selector);
        Reject(Commit(rule with { Revision = new(2), SessionId = new(Guid.NewGuid()) }), before, run, selector);
        Reject(Commit(rule with { Revision = new(2), SessionGeneration = new(5) }), before, run, selector);
        Reject(Commit(rule with { Revision = new(2), CreatorChannel = RequestOrigin.ActivatedVoice }), before, run, selector);
        Reject(Commit(rule with { Revision = new(2), CreatedAt = Created.AddDays(1) }), before, run, selector);
        var used = rule.RecordUse(Created);
        Reject(Commit(used with { Revision = new(3), UseCount = 0, LastUsedAt = null }), before with { Rules = [used] }, run, selector);
        var once = Rule(run, Folder(@"C:\Data"), lifetime: OperationGrantScope.Once);
        Reject(Commit(once with { Revision = new(2), RunId = new(Guid.NewGuid()) }), before with { Rules = [once] },
            run, FileAccessRuleSelector.ForRule(once.Id));
    }

    [Fact]
    public void MalformedTransitionsAreRejected()
    {
        var before = new FileAccessRuleSnapshot(Session(run), SessionPermissionLevel.ReviewAll, []);
        var selector = FileAccessRuleSelector.ForScript(Script());
        var rule = Rule(run, Folder(@"C:\Data"));
        Reject(new(default, FileAccessAuditAction.Decide, SecurityAuditOutcome.Succeeded, "x"), before, run, selector);
        Reject(Commit(rule, rule), before, run, selector);
        Reject(Commit(new FileAccessRule[] { null! }), before, run, selector);
        Reject(Commit() with { Outcome = SecurityAuditOutcome.Requested }, before, run, selector);
        Reject(Commit() with { Outcome = (SecurityAuditOutcome)99 }, before, run, selector);
        Reject(Commit() with { Action = (FileAccessAuditAction)99 }, before, run, selector);
        Reject(Commit() with { Initiator = (SecurityAuditInitiator)99 }, before, run, selector);
        ((Action)(() => (Commit() with { ReasonCode = "Bad" }).Validate(before, run, selector))).Should().Throw<ArgumentException>();
        ((Action)(() => Commit().Validate(null!, run, selector))).Should().Throw<ArgumentNullException>();
        ((Action)(() => Commit().Validate(before, null!, selector))).Should().Throw<ArgumentNullException>();
        ((Action)(() => Commit().Validate(before, run, null!))).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void SelectorsChooseOneSkillSourceOrOneExactRule()
    {
        var rule = Rule(run, Folder(@"C:\Data"), script: Script(HashB));
        FileAccessRuleSelector.ForScript(Script()).Selects(rule).Should().BeTrue();
        FileAccessRuleSelector.ForScript(new("user.scripts", "other", HashA)).Selects(rule).Should().BeFalse();
        FileAccessRuleSelector.ForRule(rule.Id).Selects(rule).Should().BeTrue();
        FileAccessRuleSelector.ForRule(new(Guid.NewGuid())).Selects(rule).Should().BeFalse();
        FileAccessRuleSelector.ForRule(rule.Id).Selects(null!).Should().BeFalse();
        ((Action)(() => FileAccessRuleSelector.ForScript(null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => FileAccessRuleSelector.ForRule(default))).Should().Throw<InvalidDataException>();
    }

    private static void Reject(FileAccessRuleCommit commit, FileAccessRuleSnapshot before, HostRequest request,
        FileAccessRuleSelector selector)
    {
        var validate = () => commit.Validate(before, request, selector);
        validate.Should().Throw<InvalidDataException>();
    }
}
