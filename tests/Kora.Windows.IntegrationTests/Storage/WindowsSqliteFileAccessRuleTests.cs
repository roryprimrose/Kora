using System.Collections.Immutable;

using AwesomeAssertions;

using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed class WindowsSqliteFileAccessRuleTests
{
    private static readonly Guid Volume = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly FileAccessScriptIdentity Script = new("user.scripts", "photo-tidy", new string('a', 64));

    private static FileAccessScope Folder(string path) => new(new(Volume, FileAccessPath.Parse(path)), FileAccessCoverage.Subtree);

    private static FileAccessRule NewRule(InteractionStorageFixture f, FileAccessScope scope,
        FileAccessRuleEffect effect = FileAccessRuleEffect.Allow, OperationGrantScope lifetime = OperationGrantScope.Perpetual) =>
        new(new(Guid.NewGuid()), new(1), effect, lifetime, Script, FileAccessKind.Read, scope, f.Request.SessionId, new(1),
            effect == FileAccessRuleEffect.Allow && lifetime == OperationGrantScope.Once ? f.Request.InvocationId : null,
            RequestOrigin.LocalUi, f.Time.Now);

    private static Task<FileAccessRuleCommit?> TransactAsync(InteractionStorageFixture f, FileAccessRuleSelector selector,
        Func<FileAccessRuleSnapshot, FileAccessRuleCommit?> transition, Func<bool>? admitted = null) =>
        f.RunAsync(() => f.Store.TransactAsync(f.Request, selector, transition, admitted ?? (() => true), f.Token));

    private static Task<FileAccessRuleCommit?> DecideAsync(InteractionStorageFixture f, FileAccessRule rule) =>
        TransactAsync(f, FileAccessRuleSelector.ForScript(Script), _ =>
            new([rule], FileAccessAuditAction.Decide, SecurityAuditOutcome.Succeeded, "user-always", SecurityAuditInitiator.LocalUser));

    private static string[] Column(InteractionStorageFixture f, string sql)
    {
        using var connection = f.OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var values = new List<string>();
        while (reader.Read()) { values.Add(reader.GetString(0)); }
        return [.. values];
    }

    [WindowsFact]
    public async Task VersionTwentyMigrationAddsTheRuleTableAndPreservesEveryAuditAndPerpetualGrant()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync("perpetual");
        var audits = Column(f, "SELECT envelope||hash FROM security_audit_events ORDER BY sequence;");
        var grants = Column(f, "SELECT payload FROM perpetual_grants ORDER BY approval_id;");
        f.RestoreLegacyConversationMessageSchema();
        f.DropEmptyFileAccessSchemaForLegacy();
        f.Mutate("PRAGMA user_version=20;");
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        Column(f, "SELECT CAST(user_version AS TEXT) FROM pragma_user_version;").Should().Equal(HostInteractionSchema.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Column(f, "SELECT envelope||hash FROM security_audit_events ORDER BY sequence;").Should().Equal(audits);
        Column(f, "SELECT payload FROM perpetual_grants ORDER BY approval_id;").Should().Equal(grants);
        f.Count("file_access_rules").Should().Be(0);
        (await f.Store.ReadActivePageAsync(null, f.Token)).Rules.Should().BeEmpty();
        grant.Scope.Should().Be(OperationGrantScope.Perpetual);
    }

    [WindowsFact]
    public async Task ADowngradedSchemaCannotDiscardCommittedRules()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await DecideAsync(f, NewRule(f, Folder(@"C:\Data")));
        f.RestoreLegacyConversationMessageSchema();
        f.Mutate("DROP TABLE file_access_rules; PRAGMA user_version=20;");
        f.Reopen();
        await FluentActions.Awaiting(() => f.Store.InitializeAsync(f.Token).AsTask()).Should().ThrowAsync<InvalidDataException>();
    }

    [WindowsFact]
    public async Task DecisionsCommitTheRuleWithADigestOnlyAuditAndReadBack()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var before = f.Count("security_audit_events");
        var rule = NewRule(f, Folder(@"C:\Private Photos\Holiday")) with { UseCount = 1, LastUsedAt = f.Time.Now };
        var commit = await DecideAsync(f, rule);
        commit!.Rules.Should().Equal(rule);
        f.Count("security_audit_events").Should().Be(before + 1);
        var envelope = Column(f, "SELECT envelope FROM security_audit_events ORDER BY sequence DESC LIMIT 1;").Single();
        envelope.Should().Contain("file-access.decide").And.Contain("file-access-rule").And.Contain("user-always")
            .And.NotContain("Private Photos").And.NotContain("Holiday");
        Column(f, "SELECT payload FROM file_access_rules;").Single().Should().Contain("Private Photos");
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.ReadActivePageAsync(null, f.Token)).Rules.Should().Equal(rule);
        var snapshot = default(FileAccessRuleSnapshot);
        (await TransactAsync(f, FileAccessRuleSelector.ForScript(Script), current => { snapshot = current; return null; }))
            .Should().BeNull();
        snapshot!.Rules.Should().Equal(rule);
        snapshot.Level.Should().Be(SessionPermissionLevel.ReviewAll);
        snapshot.Session.IsActive.Should().BeTrue();
        f.Count("security_audit_events").Should().Be(before + 1);
    }

    [WindowsFact]
    public async Task DenialsWithoutRuleChangesAreAuditedAndEndedRulesLeaveTheActiveSet()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var rule = NewRule(f, Folder(@"C:\Data"));
        await DecideAsync(f, rule);
        await TransactAsync(f, FileAccessRuleSelector.ForScript(Script), _ =>
            new([], FileAccessAuditAction.Deny, SecurityAuditOutcome.Denied, "protected-resource"));
        Column(f, "SELECT envelope FROM security_audit_events ORDER BY sequence DESC LIMIT 1;").Single()
            .Should().Contain("protected-resource");
        await TransactAsync(f, FileAccessRuleSelector.ForRule(rule.Id), snapshot =>
            new([snapshot.Rules.Single().End(FileAccessRule.RemovedReason)], FileAccessAuditAction.Revoke,
                SecurityAuditOutcome.Succeeded, FileAccessRule.RemovedReason, SecurityAuditInitiator.LocalUser));
        (await f.Store.ReadActivePageAsync(null, f.Token)).Rules.Should().BeEmpty();
        f.Count("file_access_rules").Should().Be(1);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await TransactAsync(f, FileAccessRuleSelector.ForRule(rule.Id), snapshot =>
        {
            snapshot.Rules.Should().BeEmpty();
            return null;
        })).Should().BeNull();
    }

    [WindowsFact]
    public async Task InvalidOrUnadmittedTransitionsWriteNothing()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var rule = NewRule(f, Folder(@"C:\Data"));
        await DecideAsync(f, rule);
        var audits = f.Count("security_audit_events");
        await FluentActions.Awaiting(() => TransactAsync(f, FileAccessRuleSelector.ForRule(rule.Id), snapshot =>
                new([snapshot.Rules.Single() with { Revision = new(2), Scope = Folder(@"C:\") }], FileAccessAuditAction.Narrow,
                    SecurityAuditOutcome.Succeeded, "user-narrowed")))
            .Should().ThrowAsync<InvalidDataException>();
        await FluentActions.Awaiting(() => TransactAsync(f, FileAccessRuleSelector.ForRule(rule.Id), snapshot =>
                new([snapshot.Rules.Single().Narrow(Folder(@"C:\Data\photos"))], FileAccessAuditAction.Narrow,
                    SecurityAuditOutcome.Succeeded, "user-narrowed"), () => false))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Count("security_audit_events").Should().Be(audits);
        (await f.Store.ReadActivePageAsync(null, f.Token)).Rules.Should().Equal(rule);
    }

    [Theory]
    [InlineData("UPDATE file_access_rules SET payload=replace(payload,'Data','Elsewhere');")]
    [InlineData("UPDATE file_access_rules SET active=0;")]
    [InlineData("UPDATE file_access_rules SET skill_id='other';")]
    [InlineData("DELETE FROM file_access_rules;")]
    public async Task TamperedOrMissingRulesFailAuthorityValidation(string tamper)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await DecideAsync(f, NewRule(f, Folder(@"C:\Data")));
        f.Mutate(tamper);
        f.Reopen();
        await FluentActions.Awaiting(() => f.Store.InitializeAsync(f.Token).AsTask()).Should().ThrowAsync<InvalidDataException>();
    }

    [WindowsFact]
    public async Task ActivePagesAreBoundedAndContinueAfterTheLastRule()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var rules = Enumerable.Range(0, FileAccessRulePage.MaximumRules + 1)
            .Select(index => NewRule(f, Folder(@"C:\Data\item" + index))).ToImmutableArray();
        await TransactAsync(f, FileAccessRuleSelector.ForScript(Script), _ =>
            new(rules, FileAccessAuditAction.Decide, SecurityAuditOutcome.Succeeded, "user-always"));
        var first = await f.Store.ReadActivePageAsync(null, f.Token);
        first.Rules.Should().HaveCount(FileAccessRulePage.MaximumRules);
        first.Next.Should().Be(first.Rules[^1].Id);
        var second = await f.Store.ReadActivePageAsync(first.Next, f.Token);
        second.Rules.Should().ContainSingle();
        second.Next.Should().BeNull();
        first.Rules.Concat(second.Rules).Select(rule => rule.Id).Should().BeEquivalentTo(rules.Select(rule => rule.Id));
    }
}
