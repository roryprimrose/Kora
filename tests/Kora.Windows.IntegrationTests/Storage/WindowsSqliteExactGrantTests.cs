using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using AwesomeAssertions;

using Kora.Application.Interaction;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Auditing;
using Kora.Windows.IntegrationTests.Audio;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed class WindowsSqliteExactGrantTests
{
    [Theory]
    [InlineData("$.RequestedAudit.Initiator", false)]
    [InlineData("$.Audit.Initiator", false)]
    [InlineData("$.Audit.Initiator", true)]
    public async Task RehashedVoiceRevocationCannotSubstituteNativeAuditInitiators(string field, bool matchingPair)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync("perpetual");
        var preview = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        await using var control = Control(f);
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request))
        {
            (await control.RevokeVoiceAsync(preview, static () => true, f.Token)).Outcome.Should().Be(HostInteractionOutcome.Revoked);
        }
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant.Status.Should().Be(OperationGrantStatus.Revoked);
        using (var connection = f.OpenRaw())
        using (var transaction = connection.BeginTransaction())
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = matchingPair
                ? "UPDATE security_audit_events SET envelope=json_set(envelope,'$.Audit.Initiator',$initiator,'$.RequestedAudit.Initiator',$initiator) WHERE json_extract(envelope,'$.Audit.ActionId')='approval.revoke-exact';"
                : "UPDATE security_audit_events SET envelope=json_set(envelope,$field,$initiator) WHERE json_extract(envelope,'$.Audit.ActionId')='approval.revoke-exact';";
            command.Parameters.AddWithValue("$initiator", (int)SecurityAuditInitiator.LocalUser);
            if (!matchingPair) { command.Parameters.AddWithValue("$field", field); }
            command.ExecuteNonQuery().Should().Be(1);
            command.Parameters.Clear();
            command.CommandText = "SELECT sequence,envelope FROM security_audit_events ORDER BY sequence;";
            var rows = new List<(long Sequence, string Envelope)>();
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read()) { rows.Add((reader.GetInt64(0), reader.GetString(1))); }
            }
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
        var reload = () => f.Store.InitializeAsync(f.Token).AsTask();
        (await reload.Should().ThrowAsync<InvalidDataException>()).Which.Message.Should()
            .Be("The exact-revocation requested and terminal audit pair is invalid.");
    }

    [Theory]
    [InlineData("once")]
    [InlineData("session")]
    [InlineData("perpetual")]
    public async Task FreshVoiceSingleRevocationRetainsItsChannelAndCannotRevokeAChangedPreview(string scope)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync(scope);
        var preview = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        await using var control = Control(f);
        using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        (await control.RevokeVoiceAsync(preview, static () => true, f.Token)).Outcome.Should().Be(HostInteractionOutcome.Revoked);
        (await control.RevokeVoiceAsync(preview, static () => true, f.Token)).Outcome.Should().Be(HostInteractionOutcome.Conflict);
        (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant.Should().Be(grant.Revoke("explicit-user-revocation"));
        using var raw = f.OpenRaw();
        using var query = raw.CreateCommand();
        query.CommandText = "SELECT envelope FROM security_audit_events WHERE json_extract(envelope,'$.Audit.ActionId')='approval.revoke-exact' ORDER BY sequence;";
        using var rows = query.ExecuteReader();
        var count = 0;
        while (rows.Read())
        {
            using var audit = JsonDocument.Parse(rows.GetString(0));
            audit.RootElement.GetProperty("Request").GetProperty("Origin").GetInt32().Should().Be((int)RequestOrigin.ActivatedVoice);
            audit.RootElement.GetProperty("Audit").GetProperty("Initiator").GetInt32().Should().Be((int)SecurityAuditInitiator.VoiceCommand);
            audit.RootElement.GetProperty("RequestedAudit").GetProperty("Initiator").GetInt32().Should().Be((int)SecurityAuditInitiator.VoiceCommand);
            count++;
        }
        count.Should().Be(2);
    }

    [Theory]
    [InlineData(RequestOrigin.HostSystem, false)]
    [InlineData(RequestOrigin.ActivatedVoice, true)]
    [InlineData(RequestOrigin.LocalUi, true)]
    public async Task StoreRefusesNonUserBatchAnswersWithoutAuthorityChanges(RequestOrigin origin, bool invocation)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync("perpetual");
        var preview = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        var batch = new ExactGrantBatch(Guid.NewGuid(), [preview]);
        f.Request = HostRequest.Create(origin);
        if (invocation) { f.Request = new(f.Request.RequestId, f.Request.SessionId, f.Request.TaskId, origin, new(Guid.NewGuid())); }
        var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval,
            "approval.revoke-exact-batch", SecurityAuditOutcome.Requested, SecurityAuditInitiator.VoiceCommand,
            f.Request.TaskId.Value.ToString("D"));
        var voiceBatch = () => f.RunAsync(() => f.Store.RevokeExactGrantBatchAsync(f.Request, new(1), batch, audit, static () => true, f.Token));
        await voiceBatch.Should().ThrowAsync<InvalidOperationException>();
        var other = () => f.RunAsync(() => f.Authorization.RevokeExactBatchAsync(f.Request, new(1), batch, static () => true, f.Token));
        await other.Should().ThrowAsync<InvalidOperationException>();
        (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant.Should().Be(grant);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoiceBatchCommitsAllOrRejectsAllWithTruthfulAuditAndPerGrantReceipts(bool stale)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var first = await f.GrantAsync("perpetual");
        f.Request = InteractionStorageFixture.NewRequest(f.Request.SessionId);
        await f.AdmitAsync(newSession: false);
        var second = await f.GrantAsync("session");
        var one = (await f.Store.InspectExactGrantAsync(first.Id, f.Token))!;
        var two = (await f.Store.InspectExactGrantAsync(second.Id, f.Token))!;
        var batch = await f.Store.PreviewExactGrantBatchAsync(new(Guid.NewGuid(), [one, two]), f.Token);
        if (stale) { await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, second.Id, second.Revision, f.Token)); }
        await using var control = Control(f);
        ExactGrantBatchDecision result;
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Application, HostOperation.Request))
        {
            var answer = DecisionAnswer.CaptureHost(batch.PreviewId, 0, RequestOrigin.LocalUi, true);
            result = await control.RevokeBatchAnswerAsync(batch, answer, static () => true, f.Token);
        }
        result.Outcome.Should().Be(stale ? HostInteractionOutcome.Conflict : HostInteractionOutcome.Revoked);
        result.RevokedGrants.Should().HaveCount(stale ? 0 : 2);
        (await f.Store.InspectExactGrantAsync(first.Id, f.Token))!.Grant.Should().Be(stale ? first : first.Revoke("explicit-user-revocation"));
        (await f.Store.InspectExactGrantAsync(second.Id, f.Token))!.Grant.Status.Should()
            .Be(stale ? OperationGrantStatus.Active : OperationGrantStatus.Revoked);
        using (var raw = f.OpenRaw())
        using (var query = raw.CreateCommand())
        {
            query.CommandText = "SELECT envelope FROM security_audit_events WHERE json_extract(envelope,'$.Audit.ActionId')='approval.revoke-exact-batch';";
            using var rows = query.ExecuteReader();
            rows.Read().Should().BeTrue();
            using var json = JsonDocument.Parse(rows.GetString(0));
            var root = json.RootElement;
            root.GetProperty("Request").GetProperty("Origin").GetInt32().Should().Be((int)RequestOrigin.ActivatedVoice);
            root.GetProperty("Audit").GetProperty("Initiator").GetInt32().Should().Be((int)SecurityAuditInitiator.VoiceCommand);
            root.GetProperty("RequestedAudit").GetProperty("Initiator").GetInt32().Should().Be((int)SecurityAuditInitiator.VoiceCommand);
            root.GetProperty("RequestedGrants").GetArrayLength().Should().Be(2);
            root.GetProperty("Changes").GetArrayLength().Should().Be(stale ? 0 : 2);
            rows.Read().Should().BeFalse();
        }
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.InspectExactGrantAsync(first.Id, f.Token))!.Grant.Status.Should()
            .Be(stale ? OperationGrantStatus.Active : OperationGrantStatus.Revoked);
    }

    [Theory]
    [InlineData("once")]
    [InlineData("session")]
    [InlineData("perpetual")]
    public async Task NativeCurrentExactRevocationRetainsImmutableMetadataAndDeniesSubsequentConsumes(string scope)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync(scope);
        var before = await f.Store.InspectExactGrantAsync(grant.Id, f.Token);
        var questionCount = f.Count("host_questions");
        await using var control = Control(f);
        var result = await control.RevokeAsync(before!, static () => true, f.Token);
        result.Outcome.Should().Be(HostInteractionOutcome.Revoked);
        var retained = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant;
        retained.Should().Be(grant with { Revision = new(2), Status = OperationGrantStatus.Revoked, RevocationReason = "explicit-user-revocation" });
        f.Count("host_questions").Should().Be(questionCount);
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, retained.Revision, f.Token)))
            .Outcome.Should().Be(HostInteractionOutcome.Conflict);
        var stale = await control.RevokeAsync(before!, static () => true, f.Token);
        stale.Outcome.Should().Be(HostInteractionOutcome.Conflict);
        (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant.Should().Be(retained);
        using var connection = f.OpenRaw();
        using var query = connection.CreateCommand();
        query.CommandText = "SELECT envelope FROM security_audit_events WHERE json_extract(envelope,'$.Audit.ActionId')='approval.revoke-exact' ORDER BY sequence;";
        using var rows = query.ExecuteReader();
        var audits = new List<JsonDocument>();
        try
        {
            while (rows.Read()) { audits.Add(JsonDocument.Parse(rows.GetString(0))); }
            audits.Should().HaveCount(2);
            foreach (var item in audits)
            {
                var root = item.RootElement;
                var requested = root.GetProperty("RequestedAudit");
                var terminal = root.GetProperty("Audit");
                requested.GetProperty("Outcome").GetInt32().Should().Be(0);
                requested.GetProperty("CorrelationId").GetString().Should().Be(terminal.GetProperty("CorrelationId").GetString());
                root.GetProperty("Request").GetProperty("SessionId").GetProperty("Value").GetGuid().Should().NotBe(f.Request.SessionId.Value);
                root.GetProperty("TraceId").GetString().Should().HaveLength(32);
                root.GetProperty("SpanId").GetString().Should().HaveLength(16);
            }
        }
        finally { foreach (var item in audits) { item.Dispose(); } }
    }

    [WindowsFact]
    public async Task IndependentPerpetualOriginRemovalDoesNotSupplyControlAuthorityOrHideRetainedRecord()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var perpetual = await f.GrantAsync("perpetual");
        var old = await f.Store.InspectExactGrantAsync(perpetual.Id, f.Token);
        f.Request = InteractionStorageFixture.NewRequest(f.Request.SessionId);
        await f.AdmitAsync(newSession: false);
        var once = await f.GrantAsync("once");
        foreach (var task in (await f.Store.ReadTaskPageAsync(f.Request.SessionId, null, 50, f.Token)).Records)
        {
            if (!task.IsTerminal)
            {
                using var activity = HostActivity.BeginRoot(task.Request, HostActivityLayer.Application, HostOperation.Request);
                await f.Tasks.CommitAsync(task.Next(HostTaskState.Succeeded), task.Revision.Value, f.Token);
            }
        }
        var disposition = await f.Store.PreviewDispositionAsync(f.Request.SessionId, new(1), (await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token)).Metadata?.Revision.Value ?? 0, f.Token);
        f.Request = InteractionStorageFixture.NewRequest(f.Request.SessionId);
        await f.RunAsync(async () =>
        {
            await f.Store.RecordControlIntentAsync(f.Request, f.Token);
            await f.Store.DisposeSessionAsync(f.Request, disposition, static () => true, f.Token);
        });
        (await f.Store.InspectExactGrantAsync(once.Id, f.Token)).Should().BeNull();
        var current = (await f.Store.InspectExactGrantAsync(perpetual.Id, f.Token))!;
        current.OriginSessionRemoved.Should().BeTrue();
        current.Grant.Should().Be(perpetual);
        await using var control = Control(f);
        (await control.RevokeAsync(old!, static () => true, f.Token)).Outcome.Should().Be(HostInteractionOutcome.Conflict);
        (await control.RevokeAsync(current, static () => true, f.Token)).Outcome.Should().Be(HostInteractionOutcome.Revoked);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.InspectExactGrantAsync(perpetual.Id, f.Token))!.Grant.Status.Should().Be(OperationGrantStatus.Revoked);
        (await f.Store.ReadExactGrantPageAsync(null, f.Token)).Records.Should().ContainSingle();
    }

    [Theory]
    [InlineData("once")]
    [InlineData("session")]
    [InlineData("perpetual")]
    public async Task RevokeAndConsumeHaveOneSerializableWinnerForTheExactDisplayedRevision(string scope)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync(scope);
        var preview = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        await using var control = Control(f);
        var revoke = control.RevokeAsync(preview, static () => true, f.Token);
        var consume = f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, f.Token));
        await Task.WhenAll(revoke, consume);
        ((revoke.Result.Outcome == HostInteractionOutcome.Revoked ? 1 : 0)
            + (consume.Result.Outcome == HostInteractionOutcome.Consumed ? 1 : 0)).Should().Be(1);
        var current = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        current.Grant.Revision.Value.Should().Be(2);
        current.Grant.UseCount.Should().Be(consume.Result.Outcome == HostInteractionOutcome.Consumed ? 1 : 0);
        if (current.Grant.Status == OperationGrantStatus.Active)
        {
            (await control.RevokeAsync(current, static () => true, f.Token)).Outcome.Should().Be(HostInteractionOutcome.Revoked);
        }
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, new(3), f.Token)))
            .Outcome.Should().NotBe(HostInteractionOutcome.Consumed);
    }

    [WindowsFact]
    public async Task BoundedInventoryCursorsReadsAndMissingIdsNeverCreateIntentActivityOrEffectAuthority()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var ids = new List<Guid>();
        for (var index = 0; index < 51; index++)
        {
            if (index != 0)
            {
                f.Request = InteractionStorageFixture.NewRequest(f.Request.SessionId);
                await f.AdmitAsync(newSession: false);
            }
            ids.Add((await f.GrantAsync(index % 3 == 0 ? "perpetual" : index % 3 == 1 ? "session" : "once")).Id.Value);
        }
        var events = f.Count("security_audit_events");
        var tasks = f.Count("host_task_events");
        Activity.Current.Should().BeNull();
        var page = await f.Store.ReadExactGrantPageAsync(null, f.Token);
        page.Next.Should().NotBeNull();
        var all = new List<Guid>();
        var firstCursor = page.Next!;
        for (var index = 0; index < 8; index++)
        {
            page.Records.Length.Should().BeInRange(1, ExactGrantPage.MaximumRecords);
            page.Records.Sum(record => Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(record))).Should().BeLessThanOrEqualTo(ExactGrantPage.MaximumBytes);
            all.AddRange(page.Records.Select(record => record.Grant.Id.Value));
            if (page.Next is null) { break; }
            page = await f.Store.ReadExactGrantPageAsync(page.Next, f.Token);
        }
        all.Should().Equal(ids.OrderBy(id => id.ToString("D"), StringComparer.Ordinal));
        (await f.Store.InspectExactGrantAsync(new(Guid.NewGuid()), f.Token)).Should().BeNull();
        Activity.Current.Should().BeNull();
        f.Count("security_audit_events").Should().Be(events);
        f.Count("host_task_events").Should().Be(tasks);
        var foreign = () => f.Store.ReadExactGrantPageAsync(firstCursor with { StoreIdentity = "foreign" }, f.Token).AsTask();
        await foreign.Should().ThrowAsync<InvalidDataException>();
        f.Reopen();
        var uninitialized = () => f.Store.ReadExactGrantPageAsync(null, f.Token).AsTask();
        await uninitialized.Should().ThrowAsync<InvalidDataException>();
        await f.Store.InitializeAsync(f.Token);
        var expired = () => f.Store.ReadExactGrantPageAsync(firstCursor, f.Token).AsTask();
        await expired.Should().ThrowAsync<InvalidDataException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AuditFailureCancellationAndPrivacyChangeRollBackGrantAndAuditTogether(int failure)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync("perpetual");
        var checkpoint = new InteractionTransactionCheckpoint();
        f.Reopen(checkpoint);
        await f.Store.InitializeAsync(f.Token);
        await f.PublishAsync();
        await using var control = Control(f);
        var preview = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        // Prime the fresh control session without revoking an unrelated or terminal record.
        (await control.RevokeAsync(preview with { Grant = grant with { Revision = new(99) } }, static () => true, f.Token))
            .Outcome.Should().Be(HostInteractionOutcome.Conflict);
        var count = f.Count("security_audit_events");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(f.Token);
        var admitted = true;
        if (failure == 0)
        {
            checkpoint.Audit = (connection, transaction) =>
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = "CREATE TRIGGER fail_exact_audit BEFORE INSERT ON security_audit_events BEGIN SELECT RAISE(ABORT,'synthetic failure'); END;";
                command.ExecuteNonQuery();
            };
        }
        else { checkpoint.Commit = (_, _) => { if (failure == 1) { cancellation.Cancel(); } else { admitted = false; } }; }
        var revoke = () => control.RevokeAsync(preview, () => admitted, cancellation.Token);
        if (failure == 0) { await revoke.Should().ThrowAsync<IOException>(); }
        else if (failure == 1) { await revoke.Should().ThrowAsync<OperationCanceledException>(); }
        else { await revoke.Should().ThrowAsync<InvalidOperationException>(); }
        checkpoint.Audit = null;
        checkpoint.Commit = null;
        (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant.Should().Be(grant);
        f.Count("security_audit_events").Should().BeGreaterThanOrEqualTo(count);
        // Failed task outcome is a separate truthful audit, not a revocation terminal success.
        using var raw = f.OpenRaw();
        using var query = raw.CreateCommand();
        query.CommandText = "SELECT count(*) FROM security_audit_events WHERE json_extract(envelope,'$.Audit.ActionId')='approval.revoke-exact';";
        ((long)query.ExecuteScalar()!).Should().Be(1);
    }

    [Theory]
    [InlineData(RequestOrigin.HostSystem)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task AmbientNonNativeOrOldRequestCannotBeConvertedIntoFreshOriginalUserControl(RequestOrigin origin)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync("once");
        var preview = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        await using var control = Control(f);
        using var ambient = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Application, HostOperation.Request);
        var revoke = () => control.RevokeAsync(preview, static () => true, f.Token);
        await revoke.Should().ThrowAsync<InvalidOperationException>();
        (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant.Should().Be(grant);
    }

    [Theory]
    [InlineData("UPDATE perpetual_grants SET payload='{}';")]
    [InlineData("UPDATE perpetual_grants SET revision=99;")]
    [InlineData("UPDATE perpetual_grants SET payload=printf('%.*c',17000,'x');")]
    [InlineData("DELETE FROM perpetual_grants; DELETE FROM authority_head;")]
    public async Task MalformedSavedRowsFailClosedInsteadOfReturningAnEmptySuccess(string corruption)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync("perpetual");
        f.Mutate(corruption);
        var read = () => f.Store.ReadExactGrantPageAsync(null, f.Token).AsTask();
        await read.Should().ThrowAsync<InvalidDataException>();
        var inspect = () => f.Store.InspectExactGrantAsync(grant.Id, f.Token).AsTask();
        await inspect.Should().ThrowAsync<InvalidDataException>();
    }

    [WindowsFact]
    public async Task ConsumedOnceAndUnrelatedExactRecordsRemainRetainedAndCannotBeRestoredOrBulkRevoked()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var once = await f.GrantAsync("once");
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, once.Id, once.Revision, f.Token)))
            .Outcome.Should().Be(HostInteractionOutcome.Consumed);
        var consumed = (await f.Store.InspectExactGrantAsync(once.Id, f.Token))!;
        f.Request = InteractionStorageFixture.NewRequest(f.Request.SessionId);
        await f.AdmitAsync(newSession: false);
        var unrelated = await f.GrantAsync("perpetual");
        await using var control = Control(f);
        (await control.RevokeAsync(consumed, static () => true, f.Token)).Outcome.Should().Be(HostInteractionOutcome.Conflict);
        (await f.Store.InspectExactGrantAsync(once.Id, f.Token)).Should().Be(consumed);
        (await f.Store.InspectExactGrantAsync(unrelated.Id, f.Token))!.Grant.Should().Be(unrelated);
        var foreign = consumed with { Grant = consumed.Grant with { Id = new(Guid.NewGuid()) } };
        (await control.RevokeAsync(foreign, static () => true, f.Token)).Outcome.Should().Be(HostInteractionOutcome.Conflict);
        (await f.Store.ReadExactGrantPageAsync(null, f.Token)).Records.Should().HaveCount(2);
    }

    [WindowsFact]
    public async Task NormalSessionOrWrongGenerationCannotImpersonateThisRunsExactNativeControlSession()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = await f.GrantAsync("perpetual");
        var preview = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        var normal = () => f.RunAsync(() => f.Authorization.RevokeExactAsync(f.Request, new(1), preview, static () => true, f.Token));
        await normal.Should().ThrowAsync<InvalidOperationException>();
        f.Request = InteractionStorageFixture.NewRequest();
        await f.RunAsync(async () => await f.Store.RecordControlIntentAsync(f.Request, f.Token));
        await f.RunAsync(() => f.Store.CreateExactGrantControlSessionAsync(f.Request, static () => true, f.Token));
        var wrong = () => f.RunAsync(() => f.Authorization.RevokeExactAsync(f.Request, new(2), preview, static () => true, f.Token));
        await wrong.Should().ThrowAsync<InvalidOperationException>();
        (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant.Should().Be(grant);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        var retiredRun = () => f.RunAsync(() => f.Authorization.RevokeExactAsync(f.Request, new(1), preview, static () => true, f.Token));
        await retiredRun.Should().ThrowAsync<InvalidOperationException>();
    }

    private static ExactGrantControlAdmission Control(InteractionStorageFixture f) =>
        new(f.Store, f.Store, new(f.Tasks), f.Authorization);
}
