using System.Diagnostics;

using Kora.Application.Interaction;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.Windows.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.IntegrationTests.Storage;

internal sealed class InteractionStorageFixture : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };

    internal InteractionStorageFixture()
    {
        ActivitySource.AddActivityListener(listener);
        Tasks = new(Paths);
        Reopen();
    }

    internal OwnedStorageFixture Paths { get; } = new();
    internal WindowsSqliteHostTaskStore Tasks { get; }
    internal WindowsSqliteHostInteractionStore Store { get; private set; } = null!;
    internal HostQuestionService Questions { get; private set; } = null!;
    internal HostAuthorizationService Authorization { get; private set; } = null!;
    internal Clock Time { get; } = new();
    internal HostRequest Request { get; set; } = NewRequest();
    internal HostOperationProposal Proposal { get; set; } = null!;
    internal HostAuthorizationPolicy Policy { get; set; } = new(true, true, false, true);
    internal long ObservationRevision { get; set; }
    internal string DatabasePath => Path.Combine(Paths.LocalRoot, HostInteractionSchema.Partition, HostInteractionSchema.FileName);
    internal CancellationToken Token => TestContext.Current.CancellationToken;

    internal async Task InitializeAsync(bool named = true)
    {
        await Tasks.InitializeAsync(Token);
        await Store.InitializeAsync(Token);
        await AdmitAsync(newSession: true, named);
    }

    // Kora names every session it creates; the Sessions list hides an unnamed one without conversation content.
    internal async Task AdmitAsync(bool newSession, bool named = true)
    {
        await RunAsync(async () =>
        {
            await Tasks.CommitAsync(new(Request, new(1), HostTaskState.IntentRecorded), 0, Token);
            if (newSession)
            {
                await (named ? Store.CreateSessionAsync(Request, new SessionName("Test conversation"), Token)
                    : Store.CreateSessionAsync(Request, Token));
            }
        });
        Proposal = new(Request, new(Guid.NewGuid()), new(1), Binding(), HostOperationEffect.BoundedRead, Time.Now.AddHours(1));
        ObservationRevision = 0;
        await PublishAsync();
    }

    internal void Reopen(IHostInteractionTransactionCheckpoint? checkpoint = null, AuditRetentionPolicy? auditPolicy = null,
        SessionRetentionPolicy? sessionRetentionPolicy = null)
    {
        Store = new(Paths, Tasks, Time, checkpoint, auditPolicy: auditPolicy, sessionRetentionPolicy: sessionRetentionPolicy);
        Questions = new(Store, Time);
        Authorization = new(Store, Time);
    }

    internal async Task PublishAsync() =>
        ObservationRevision = (await RunAsync(() => Store.PublishTrustedSnapshotAsync(Request, Policy, Proposal,
            ObservationRevision, Token))).Value;

    internal Task PublishAsyncAfterLifecycle()
    {
        ObservationRevision = 0;
        return PublishAsync();
    }

    internal async Task<T> RunAsync<T>(Func<ValueTask<T>> operation)
    {
        using var host = HostActivity.BeginRoot(Request, HostActivityLayer.Application, HostOperation.Request);
        return await operation();
    }

    internal async Task RunAsync(Func<Task> operation)
    {
        using var host = HostActivity.BeginRoot(Request, HostActivityLayer.Application, HostOperation.Request);
        await operation();
    }

    internal async Task<HostQuestionRecord> PresentAsync() =>
        (await RunAsync(() => Authorization.PresentAsync(Request, Token))).Question
            ?? throw new InvalidOperationException("The fixture approval was not presented.");

    internal async Task<OperationGrant> GrantAsync(string scope)
    {
        var question = await PresentAsync();
        return (await RunAsync(() => Authorization.ApproveAsync(question.Key, new([scope]), RequestOrigin.LocalUi, Token))).Grant
            ?? throw new InvalidOperationException("The fixture approval was not committed.");
    }

    internal SqliteConnection OpenRaw()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath, Mode = SqliteOpenMode.ReadWrite, Pooling = false,
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA locking_mode=EXCLUSIVE; PRAGMA journal_mode=PERSIST; PRAGMA synchronous=FULL;";
        command.ExecuteNonQuery();
        return connection;
    }

    internal long Count(string table)
    {
        using var connection = OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT count(*) FROM {table};";
        return (long)(command.ExecuteScalar() ?? throw new InvalidDataException("The fixture count is missing."));
    }

    internal void Mutate(string sql)
    {
        using var connection = OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys=OFF;" + sql;
        command.ExecuteNonQuery();
    }

    internal void StageLegacy(int version)
    {
        var events = new List<HostTaskRecord>();
        using (var authority = OpenRaw())
        {
            using var read = authority.CreateCommand();
            read.CommandText = """
                SELECT t.task_id,t.request_id,t.session_id,t.origin,t.invocation_id,e.revision,e.state
                FROM host_tasks t JOIN host_task_events e ON e.task_id=t.task_id ORDER BY t.task_id,e.revision;
                """;
            using var rows = read.ExecuteReader();
            while (rows.Read()) { events.Add(WindowsSqliteHostTaskStore.Decode(rows)); }
        }
        using (var legacy = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(Paths.LocalRoot, "HostStorageV1", "host.db"),
            Mode = SqliteOpenMode.ReadWrite, Pooling = false,
        }.ToString()))
        {
            legacy.Open();
            using var transaction = legacy.BeginTransaction();
            using var clear = legacy.CreateCommand();
            clear.Transaction = transaction;
            clear.CommandText = "PRAGMA journal_mode=PERSIST; DELETE FROM host_task_events; DELETE FROM host_tasks; UPDATE task_authority_handoff SET frozen=0;";
            clear.ExecuteNonQuery();
            foreach (var record in events) { WindowsSqliteHostTaskStore.WriteTask(legacy, transaction, record); }
            transaction.Commit();
        }
        DropEmptyConversationSchemaForLegacy();
        Mutate("DROP TABLE session_queue_order; DROP TABLE session_provider_profile; DROP TABLE session_file; DROP TABLE reviewed_memory; DROP TABLE memory_profile; DROP TABLE session_retention; DROP TABLE session_queue; DROP TABLE session_history; DROP TABLE session_history_heads; DROP TABLE host_task_waits; DROP TABLE host_task_runs; DROP TABLE host_task_events; DROP TABLE host_tasks;"
            + (version == 1 ? "DROP TABLE session_metadata;" : string.Empty)
            + "PRAGMA user_version=" + version.ToString(System.Globalization.CultureInfo.InvariantCulture) + ";");
    }

    public void Dispose()
    {
        listener.Dispose();
        Paths.Dispose();
    }

    internal void DropEmptyConversationSchemaForLegacy()
    {
        if (Count("conversation_messages") != 0 || Count("conversation_drafts") != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard current conversation authority."); }
        DropEmptySessionPermissionSchemaForLegacy();
        Mutate("DROP TABLE conversation_messages; DROP TABLE conversation_drafts;");
    }

    internal void DropEmptySessionPermissionSchemaForLegacy()
    {
        if (Count("session_permission") != 0 || Count("session_admissions") != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard current session permission authority."); }
        DropEmptyAnswerReviewSchemaForLegacy();
        Mutate("DROP TABLE session_admissions; DROP TABLE session_permission;");
    }

    internal void DropEmptyAnswerReviewSchemaForLegacy()
    {
        if (Count("conversation_answer_reviews") != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard current answer-review authority."); }
        DropEmptyModelUsageSchemaForLegacy();
        DropEmptyAuditAnchorForLegacy();
        Mutate("DROP TABLE conversation_answer_reviews;");
    }

    internal void DropEmptyModelUsageSchemaForLegacy()
    {
        if (Count("session_model_usage") != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard retained model usage."); }
        if (Count("session_knowledge_source") != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard source association authority."); }
        DropEmptyScreenshotSchemaForLegacy();
        DropEmptyKoraEntrySchemaForLegacy();
        Mutate("DROP TABLE session_knowledge_source; DROP TABLE session_model_usage;");
    }

    internal void DropEmptyScreenshotSchemaForLegacy()
    {
        if (Count("session_screenshots") != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard retained screenshots."); }
        RestoreLegacyObservationSchema();
        Mutate("DROP TABLE session_screenshots;");
    }

    internal void RestoreLegacyObservationSchema()
    {
        RestoreLegacyConversationMessageSchema();
        DropEmptyFileAccessSchemaForLegacy();
        Mutate("ALTER TABLE host_observations RENAME TO fixture_observations; "
            + HostInteractionSchema.LegacyObservationTable
            + "; INSERT INTO host_observations(request_id,session_id,run_id,revision,generation,payload,audit_sequence)"
            + " SELECT request_id,session_id,run_id,revision,generation,payload,audit_sequence FROM fixture_observations;"
            + " DROP TABLE fixture_observations;");
    }

    internal void DropEmptyFileAccessSchemaForLegacy()
    {
        if (Count("file_access_rules") != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard committed file-access rules."); }
        Mutate("DROP TABLE file_access_rules;");
    }

    /// <summary>Returns the conversation table to its version 22 shape, keeping every row and its row identity.</summary>
    internal void RestoreLegacyConversationMessageSchema()
    {
        RestoreLegacyProviderProfileSchema();
        Mutate("CREATE TABLE fixture_messages AS SELECT rowid AS fixture_rowid,* FROM conversation_messages; "
            + "DROP TABLE conversation_messages; " + HostInteractionSchema.ConversationSchema[1]
            + "; INSERT INTO conversation_messages(rowid,request_id,session_id,sequence,revision,payload,audit_sequence)"
            + " SELECT fixture_rowid,request_id,session_id,sequence,revision,payload,audit_sequence FROM fixture_messages;"
            + " DROP TABLE fixture_messages;");
    }

    internal void RestoreLegacyProviderProfileSchema()
    {
        if (Count("conversation_attempt_settlements") != 0 || Count("conversation_retry_links") != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard retained retry authority."); }
        RestoreVersion25ProviderProfileSchema();
        Mutate("DROP TABLE conversation_attempt_settlements; DROP TABLE conversation_retry_links;");
        Mutate("CREATE TABLE fixture_provider_profiles AS SELECT * FROM session_provider_profile; "
            + "DROP TABLE session_provider_profile; " + HostInteractionSchema.SessionProviderProfileTable
            + "; INSERT INTO session_provider_profile SELECT * FROM fixture_provider_profiles; DROP TABLE fixture_provider_profiles;");
    }

    internal void RestoreVersion25ProviderProfileSchema()
    {
        RestoreVersion27Schema();
        if (Count("saved_scripts") != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard saved script reviews."); }
        if (Count("session_provider_baseline") != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard captured defaults."); }
        Mutate("DROP TABLE saved_scripts; DROP TABLE session_provider_baseline; "
            + "CREATE TABLE fixture_provider_profiles AS SELECT * FROM session_provider_profile; "
            + "DROP TABLE session_provider_profile; " + HostInteractionSchema.SessionProviderProcessingTable
            + "; INSERT INTO session_provider_profile SELECT * FROM fixture_provider_profiles; DROP TABLE fixture_provider_profiles;");
    }

    internal void RestoreVersion27Schema()
    {
        RestoreVersion28Schema();
        if (Count("conversation_presentation") != 0 || Count("automations") != 0 || Count("session_visible_output") != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard message presentation or schedules."); }
        Mutate("DROP TABLE session_visible_output; DROP TABLE conversation_presentation; DROP TABLE automations; PRAGMA user_version=27;");
    }

    internal void RestoreVersion28Schema()
    {
        RestoreVersion29Schema();
        if (Count("task_original_control") != 0 || Count("host_control_sessions") != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard original or reusable control authority."); }
        Mutate("""
            DROP TABLE task_original_control;
            DROP TABLE host_control_sessions;
            DROP TABLE session_metadata_source;
            DROP TABLE session_provider_state;
            PRAGMA user_version=28;
            """);
    }

    internal void RestoreVersion29Schema()
    {
        RestoreVersion30Schema();
        if (Count("conversation_recovery_state") != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard an active recovery binding."); }
        Mutate("DROP TABLE conversation_recovery_state; PRAGMA user_version=29;");
    }

    /// <summary>
    /// Returns to the version 30 shape. Version 30 had no typed publication state: each slot is represented only by its
    /// exact body and its own writer task, which the upgrade classifies again without reading audit outcomes.
    /// </summary>
    internal void RestoreVersion30Schema() => Mutate("DROP TABLE session_file_state; PRAGMA user_version=30;");

    internal void DropEmptyKoraEntrySchemaForLegacy()
    {
        if (Count("conversation_kora_entries") != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard retained Kora chat entries."); }
        Mutate("DROP TABLE conversation_kora_entries;");
    }

    internal void DropEmptyAuditAnchorForLegacy()
    {
        using var connection = OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT sequence FROM authority_retention_anchor WHERE singleton=1;";
        if (command.ExecuteScalar() is not long sequence || sequence != 0)
        { throw new InvalidOperationException("A legacy fixture must not discard an audit retention boundary."); }
        command.CommandText = "DROP TABLE authority_retention_anchor;";
        command.ExecuteNonQuery();
    }

    internal static HostRequest NewRequest(HostId<SessionIdentity>? session = null,
        RequestOrigin origin = RequestOrigin.LocalUi) =>
        new(new(Guid.NewGuid()), session ?? new(Guid.NewGuid()), new(Guid.NewGuid()), origin, new(Guid.NewGuid()));

    // Native Sessions controls run under an invocation-free original-user root; NewRequest is invocation-bound.
    internal static HostRequest OriginalUserRequest(HostId<SessionIdentity> session) =>
        new(new(Guid.NewGuid()), session, new(Guid.NewGuid()), RequestOrigin.LocalUi);

    internal static ExactOperationBinding Binding(int changed = -1, string source = "builtin", PermissionGrantTarget? target = null)
    {
        var digests = Enumerable.Range(0, 9).Select(i => new string(i == changed ? 'b' : 'a', 64)).ToArray();
        return new("bounded.read", source, "inspect", digests[0], digests[1], digests[2], digests[3],
            digests[4], digests[5], digests[6], digests[7], digests[8], new(1), target);
    }

    internal sealed class Clock : TimeProvider
    {
        private int systemTimersCreated;
        internal DateTimeOffset Now { get; set; } = new(2026, 10, 6, 12, 0, 0, TimeSpan.Zero);
        internal long MonotonicTicks { get; set; }
        internal bool UseFrozenTimers { get; set; }
        internal Action<TimerCallback, object?, TimeSpan>? OnTimerCreated { get; set; }
        internal int SystemTimersCreated => Volatile.Read(ref systemTimersCreated);
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => MonotonicTicks;
        public override DateTimeOffset GetUtcNow() => Now;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            OnTimerCreated?.Invoke(callback, state, dueTime);
            if (UseFrozenTimers) { return new FrozenTimer(); }
            Interlocked.Increment(ref systemTimersCreated);
            return base.CreateTimer(callback, state, dueTime, period);
        }

        private sealed class FrozenTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
