using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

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
    [Theory]
    [InlineData("count")]
    [InlineData("origin")]
    [InlineData("initiator")]
    public async Task RehashedBatchAuditCannotCertifyPartialChangesOrForgedUserAttribution(string forgery)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var first = NewRule(f, Folder(@"C:\Data"));
        var second = NewRule(f, Folder(@"C:\Other"));
        await DecideAsync(f, first);
        await DecideAsync(f, second);
        f.Request = new(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.ActivatedVoice);
        await f.RunAsync(async () => { await f.Tasks.CommitAsync(new(f.Request, new(1), HostTaskState.IntentRecorded), 0, f.Token); });
        await TransactAsync(f, FileAccessRuleSelector.ForRules([first.Id, second.Id]), _ =>
            new([first.End(FileAccessRule.RemovedReason), second.End(FileAccessRule.RemovedReason)],
                FileAccessAuditAction.RevokeBatch, SecurityAuditOutcome.Succeeded, FileAccessRule.RemovedReason,
                SecurityAuditInitiator.VoiceCommand, [first, second]));
        using (var connection = f.OpenRaw())
        using (var transaction = connection.BeginTransaction())
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "UPDATE security_audit_events SET envelope="
                + (forgery is "count" ? "json_remove(envelope,'$.Changes[1]')"
                    : forgery is "origin" ? "json_set(envelope,'$.Request.Origin',$value)"
                    : "json_set(envelope,'$.Audit.Initiator',$value)")
                + " WHERE json_extract(envelope,'$.Audit.ActionId')='file-access.revoke-batch';";
            if (forgery is not "count")
            { command.Parameters.AddWithValue("$value", forgery is "origin" ? (int)RequestOrigin.HostSystem : (int)SecurityAuditInitiator.LocalUser); }
            command.ExecuteNonQuery().Should().Be(1);
            command.Parameters.Clear();
            command.CommandText = "SELECT sequence,envelope FROM security_audit_events ORDER BY sequence;";
            var rows = new List<(long Sequence, string Envelope)>();
            using (var reader = command.ExecuteReader())
            { while (reader.Read()) { rows.Add((reader.GetInt64(0), reader.GetString(1))); } }
            var previous = new string('0', 64);
            foreach (var row in rows)
            {
                var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
                    row.Sequence.ToString(CultureInfo.InvariantCulture) + "\n" + previous + "\n" + row.Envelope)));
                command.Parameters.Clear();
                command.CommandText = "UPDATE security_audit_events SET previous_hash=$previous,hash=$hash WHERE sequence=$sequence;";
                command.Parameters.AddWithValue("$previous", previous);
                command.Parameters.AddWithValue("$hash", hash);
                command.Parameters.AddWithValue("$sequence", row.Sequence);
                command.ExecuteNonQuery();
                previous = hash;
            }
            command.Parameters.Clear();
            command.CommandText = "UPDATE authority_head SET hash=$hash WHERE singleton=1;";
            command.Parameters.AddWithValue("$hash", previous);
            command.ExecuteNonQuery();
            transaction.Commit();
        }
        f.Reopen();
        (await FluentActions.Awaiting(() => f.Store.InitializeAsync(f.Token).AsTask()).Should().ThrowAsync<InvalidDataException>())
            .Which.Message.Should().Be("File-access batch audit does not certify the complete original-user selection.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoiceBatchRemovalPersistsOneCompleteDecisionOrRefusesEveryMember(bool stale)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var first = NewRule(f, Folder(@"C:\Data"));
        var second = NewRule(f, Folder(@"C:\Private"), FileAccessRuleEffect.Never);
        await DecideAsync(f, first);
        await DecideAsync(f, second);
        if (stale)
        {
            await TransactAsync(f, FileAccessRuleSelector.ForRule(second.Id), _ =>
                new([second.Narrow(Folder(@"C:\Private\child"))], FileAccessAuditAction.Narrow,
                    SecurityAuditOutcome.Succeeded, "user-narrowed"));
        }
        f.Request = new(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.ActivatedVoice);
        await f.RunAsync(async () => { await f.Tasks.CommitAsync(new(f.Request, new(1), HostTaskState.IntentRecorded), 0, f.Token); });
        var audits = f.Count("security_audit_events");
        var selector = FileAccessRuleSelector.ForRules([first.Id, second.Id]);
        var commit = new FileAccessRuleCommit(stale ? [] : [first.End(FileAccessRule.RemovedReason), second.End(FileAccessRule.RemovedReason)],
            FileAccessAuditAction.RevokeBatch, stale ? SecurityAuditOutcome.Denied : SecurityAuditOutcome.Succeeded,
            stale ? "file-access-preview-changed" : FileAccessRule.RemovedReason, SecurityAuditInitiator.VoiceCommand, [first, second]);
        await TransactAsync(f, selector, _ => commit);
        f.Count("security_audit_events").Should().Be(audits + 1);
        var envelope = Column(f, "SELECT envelope FROM security_audit_events ORDER BY sequence DESC LIMIT 1;").Single();
        envelope.Should().Contain("file-access.revoke-batch")
            .And.Contain("FileAccessRequestedRules").And.NotContain(@"C:\").And.NotContain("photo-tidy");
        using var persisted = JsonDocument.Parse(envelope);
        persisted.RootElement.GetProperty("Audit").GetProperty("Initiator").GetInt32().Should().Be((int)SecurityAuditInitiator.VoiceCommand);
        persisted.RootElement.GetProperty("Request").GetProperty("Origin").GetInt32().Should().Be((int)RequestOrigin.ActivatedVoice);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        var remaining = (await f.Store.ReadActivePageAsync(null, f.Token)).Rules;
        remaining.Should().HaveCount(stale ? 2 : 0);
    }

    [WindowsFact]
    public async Task BatchStoreRejectsForgedInitiatorAndPartialChangesWithoutDurableEffects()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var first = NewRule(f, Folder(@"C:\Data"));
        var second = NewRule(f, Folder(@"C:\Other"));
        await DecideAsync(f, first);
        await DecideAsync(f, second);
        f.Request = new(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.ActivatedVoice);
        await f.RunAsync(async () => { await f.Tasks.CommitAsync(new(f.Request, new(1), HostTaskState.IntentRecorded), 0, f.Token); });
        var before = f.Count("security_audit_events");
        var selector = FileAccessRuleSelector.ForRules([first.Id, second.Id]);
        var commit = new FileAccessRuleCommit([first.End(FileAccessRule.RemovedReason), second.End(FileAccessRule.RemovedReason)],
            FileAccessAuditAction.RevokeBatch, SecurityAuditOutcome.Succeeded, FileAccessRule.RemovedReason,
            SecurityAuditInitiator.VoiceCommand, [first, second]);
        await FluentActions.Awaiting(() => TransactAsync(f, selector, _ => commit with { Initiator = SecurityAuditInitiator.System }))
            .Should().ThrowAsync<InvalidDataException>();
        await FluentActions.Awaiting(() => TransactAsync(f, selector, _ => commit with { Rules = [commit.Rules[0]] }))
            .Should().ThrowAsync<InvalidDataException>();
        f.Count("security_audit_events").Should().Be(before);
        (await f.Store.ReadActivePageAsync(null, f.Token)).Rules.Should().BeEquivalentTo([first, second]);
    }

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
