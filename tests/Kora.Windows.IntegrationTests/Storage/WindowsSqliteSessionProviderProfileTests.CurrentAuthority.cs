using System.Security.Cryptography;
using System.Text;

using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed partial class WindowsSqliteSessionProviderProfileTests
{
    [Fact]
    public async Task MigrationPreservesTheLatestChatResetAndDoesNotReclassifyLaterControlFailures()
    {
        using var f = new InteractionStorageFixture();
        var preferences = new LocalProviderProfilePreferences(f.Paths);
        var local = SnapshotBinding();
        preferences.Save(new(ProviderService.Local, [local]));
        f.Store.BindProviderProfilePreferences(preferences);
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var session = f.Request.SessionId;
        var inherited = await f.Store.ReadProviderProfile(session, f.Token);
        inherited.Desired.ResolveDesired(inherited.Baseline!.Read()).Should().Be(local);
        var changed = await CommitProcessing(f, SessionHostedProcessingAuthorization.AllowEligibleHistory);
        var reset = SessionProviderBaseline.Capture(new(ProviderService.Local, [local with { Model = new("different") }]));
        f.Request = InteractionStorageFixture.OriginalUserRequest(session);
        await f.RunAsync(async () =>
        {
            await f.Store.RecordControlIntentAsync(f.Request, f.Token);
            await f.Store.CommitProviderProfile(f.Request, changed,
                new SessionProviderProfileUpdate(SessionProviderOverrides.Inherit, changed.HostedProcessing, reset),
                static () => true, null, f.Token);
        });
        var saved = await f.Store.ReadProviderProfile(session, f.Token);
        saved.Revision.Should().Be(2);
        saved.Baseline.Should().Be(reset);
        var receipt = ReadAudit(f);
        f.RestoreVersion28Schema();
        preferences.Save(new(ProviderService.Unset, []));
        f.Reopen(new Checkpoint(() => throw new IOException("interrupted migration"), 1));
        f.Store.BindProviderProfilePreferences(preferences);
        await f.Store.Invoking(store => store.InitializeAsync(f.Token).AsTask()).Should().ThrowAsync<IOException>();
        Scalar(f, "PRAGMA user_version;").Should().Be("28");
        Scalar(f, "SELECT count(*) FROM sqlite_schema WHERE name='session_provider_state';").Should().Be("0");
        f.Reopen();
        f.Store.BindProviderProfilePreferences(preferences);
        await f.Store.InitializeAsync(f.Token);
        ReadAudit(f).Should().Be(receipt);
        (await f.Store.ReadProviderProfile(session, f.Token)).Should().BeEquivalentTo(saved);
        f.Request = InteractionStorageFixture.OriginalUserRequest(session);
        await f.RunAsync(() => f.Store.RecordControlIntentAsync(f.Request, f.Token));
        await WindowsSqliteSessionWorkspaceTests.FinishAsync(f, HostTaskState.Denied);
        f.Reopen();
        f.Store.BindProviderProfilePreferences(preferences);
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.ReadProviderProfile(session, f.Token)).Should().BeEquivalentTo(saved);
    }

    [Theory]
    [InlineData(2, HostTaskState.IntentRecorded)]
    [InlineData(2, HostTaskState.Interrupted)]
    [InlineData(3, HostTaskState.Denied)]
    public async Task OnlyTheAmbiguousLegacyDestinationRequiresAnExplicitNativePick(int failurePhase, HostTaskState outcome)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var other = await CommitProcessing(f, SessionHostedProcessingAuthorization.AllowEligibleHistory);
        f.Request = InteractionStorageFixture.NewRequest();
        await f.AdmitAsync(newSession: true);
        await WindowsSqliteConversationTests.FinishInitial(f);
        var session = f.Request.SessionId;
        f.Reopen(new Checkpoint(() => throw new IOException("lost original operation"), failurePhase));
        await f.Store.InitializeAsync(f.Token);
        await ((Func<Task>)(async () => await CommitProcessing(f, SessionHostedProcessingAuthorization.AllowEligibleHistory)))
            .Should().ThrowAsync<IOException>();
        if (outcome != HostTaskState.IntentRecorded)
        {
            // Terminate the generic root without modifying its provider state.
            await WindowsSqliteSessionWorkspaceTests.FinishAsync(f, outcome);
        }
        StageLegacyUnpublishedProfile(f);
        f.RestoreVersion28Schema();
        var evidence = ReadAudit(f);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        ReadAudit(f).Should().Be(evidence);
        (await f.Store.ReadProviderProfile(other.Session.SessionId, f.Token)).Should().BeEquivalentTo(other);
        var held = await f.Store.ReadProviderProfile(session, f.Token);
        held.Held.Should().BeTrue();
        held.RequiresFreshPick.Should().BeTrue();
        held.HostedProcessing.Should().Be(SessionHostedProcessingAuthorization.ExistingSessionMode);
        held.Desired.Service.Should().Be(failurePhase == 3 ? ProviderService.Copilot : null);
        if (outcome == HostTaskState.IntentRecorded)
        { await WindowsSqliteSessionWorkspaceTests.FinishAsync(f, HostTaskState.Interrupted); }
        f.Request = InteractionStorageFixture.OriginalUserRequest(session);
        var desired = Explicit(SnapshotBinding());
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.RecordControlIntentAsync(f.Request, f.Token);
        await f.Store.Invoking(store => store.CommitProviderProfile(f.Request, held with { Held = false, RequiresFreshPick = false },
            desired, static () => true, f.Token).AsTask()).Should().ThrowAsync<InvalidOperationException>();
        await f.Store.Invoking(store => store.RecoverProviderProfileAsync(f.Request, held,
            new(desired, SessionHostedProcessingAuthorization.AllowEligibleHistory), static () => true, f.Token).AsTask())
            .Should().ThrowAsync<InvalidOperationException>();
        var fresh = failurePhase == 3
            ? new SessionProviderProfileUpdate(Explicit(SnapshotBinding() with { Service = ProviderService.Copilot }),
                SessionHostedProcessingAuthorization.AllowEligibleHistory)
            : new SessionProviderProfileUpdate(desired, SessionHostedProcessingAuthorization.ExistingSessionMode);
        await f.Store.Invoking(store => store.RecoverProviderProfileAsync(f.Request, held, fresh, static () => false, f.Token)
            .AsTask()).Should().ThrowAsync<InvalidOperationException>();
        (await f.Store.ReadProviderProfile(session, f.Token)).Should().BeEquivalentTo(held);
        var recovered = await f.Store.RecoverProviderProfileAsync(f.Request, held, fresh, static () => true, f.Token);
        recovered.Revision.Should().Be(held.Revision + 1);
        recovered.Held.Should().BeFalse();
        recovered.RequiresFreshPick.Should().BeFalse();
        recovered.Desired.Serialize().Should().Be(fresh.Desired.Serialize());
        recovered.HostedProcessing.Should().Be(fresh.HostedProcessing);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.ReadProviderProfile(session, f.Token)).Should().BeEquivalentTo(recovered);
    }

    // Build the old wire format from a real interrupted write. v28 recorded no operation marker
    // and replaced the profile itself at the second requested commit.
    private static void StageLegacyUnpublishedProfile(InteractionStorageFixture f)
    {
        using var connection = f.OpenRaw();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO session_provider_profile
            SELECT session_id,generation,revision+1,staged,audit_sequence FROM session_provider_state WHERE phase=2;
            SELECT sequence,previous_hash,json_remove(envelope,'$.Changes[#-1]')
            FROM security_audit_events WHERE json_extract(envelope,'$.Request.TaskId.Value')=$task ORDER BY sequence;
            """;
        command.Parameters.AddWithValue("$task", f.Request.TaskId.Value.ToString("D"));
        var rows = new List<(long Sequence, string Previous, string Envelope)>();
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read()) { rows.Add((reader.GetInt64(0), reader.GetString(1), reader.GetString(2))); }
        }
        var previous = rows.First().Previous;
        foreach (var row in rows)
        {
            var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
                FormattableString.Invariant($"{row.Sequence}\n{previous}\n{row.Envelope}"))));
            command.Parameters.Clear();
            command.CommandText = """
                UPDATE security_audit_events SET envelope=$json,previous_hash=$previous,hash=$hash WHERE sequence=$sequence;
                UPDATE authority_head SET hash=$hash WHERE sequence=$sequence;
                """;
            command.Parameters.AddWithValue("$json", row.Envelope);
            command.Parameters.AddWithValue("$previous", previous);
            command.Parameters.AddWithValue("$hash", hash);
            command.Parameters.AddWithValue("$sequence", row.Sequence);
            command.ExecuteNonQuery();
            previous = hash;
        }
        transaction.Commit();
    }

    [Fact]
    public async Task MigrationDoesNotDiscardAnInterruptedRootOnAnEarlierGeneration()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var saved = await CommitAsync(f, Explicit(SnapshotBinding()));
        var session = saved.Session.SessionId;
        f.Request = InteractionStorageFixture.OriginalUserRequest(session);
        await f.RunAsync(() => f.Store.RecordControlIntentAsync(f.Request, f.Token));
        await WindowsSqliteSessionWorkspaceTests.FinishAsync(f, HostTaskState.Interrupted);
        var service = WindowsSqliteSessionWorkspaceTests.Service(f, new());
        var done = await service.ChangeLifecycleAsync(session, saved.Session.Generation, false, RequestOrigin.LocalUi, f.Token);
        await service.ChangeLifecycleAsync(session, done.Generation, true, RequestOrigin.LocalUi, f.Token);
        f.RestoreVersion28Schema();
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        var current = await f.Store.ReadProviderProfile(session, f.Token);
        current.RequiresFreshPick.Should().BeTrue();
        current.Desired.Serialize().Should().Be(saved.Desired.Serialize());
        current.Session.Generation.Value.Should().BeGreaterThan(saved.Session.Generation.Value);
    }

    [Theory]
    [InlineData(true, "DELETE FROM host_task_runs;")]
    [InlineData(true, "DELETE FROM host_task_events;")]
    [InlineData(false, "DELETE FROM session_provider_state;")]
    [InlineData(false, "UPDATE session_provider_state SET phase=3;")]
    public async Task InconsistentCoverageCannotBecomeAChoiceOrARecoveryPrompt(bool legacy, string mutation)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await CommitProcessing(f, SessionHostedProcessingAuthorization.AllowEligibleHistory);
        if (legacy) { f.RestoreVersion28Schema(); }
        f.Mutate(mutation);
        f.Reopen();
        await f.Store.Invoking(store => store.InitializeAsync(f.Token).AsTask()).Should().ThrowAsync<InvalidDataException>();
        Scalar(f, "PRAGMA user_version;").Should().Be(legacy ? "28" :
            Kora.Windows.Storage.HostInteractionSchema.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}
