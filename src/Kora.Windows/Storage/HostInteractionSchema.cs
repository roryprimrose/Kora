namespace Kora.Windows.Storage;

internal static class HostInteractionSchema
{
    internal const string Partition = "InteractionStorageV1";
    internal const string FileName = "interaction.db";
    internal const int ApplicationId = 1263489587;
    internal const int Version = 31;
    internal const string LegacyObservationTable = """
        CREATE TABLE host_observations(
            request_id TEXT PRIMARY KEY NOT NULL,
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            run_id TEXT NOT NULL,
            revision INTEGER NOT NULL CHECK(revision>0),
            generation INTEGER NOT NULL CHECK(generation>0),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 131072),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal const string ObservationTable = """
        CREATE TABLE host_observations(
            request_id TEXT NOT NULL,
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            run_id TEXT NOT NULL,
            revision INTEGER NOT NULL CHECK(revision>0),
            generation INTEGER NOT NULL CHECK(generation>0),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 131072),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence),
            invocation_id TEXT NOT NULL CHECK(invocation_id='' OR length(invocation_id)=36),
            PRIMARY KEY(request_id,invocation_id)) STRICT
        """;
    internal static readonly string[] Tables =
    [
        """
        CREATE TABLE work_sessions(
            session_id TEXT PRIMARY KEY NOT NULL,
            generation INTEGER NOT NULL CHECK(generation>0),
            state INTEGER NOT NULL CHECK(state BETWEEN 0 AND 2),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """,
        LegacyObservationTable,
        """
        CREATE TABLE host_questions(
            question_id TEXT PRIMARY KEY NOT NULL,
            request_id TEXT NOT NULL,
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            revision INTEGER NOT NULL CHECK(revision>0),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 131072),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """,
        """
        CREATE TABLE scoped_grants(
            approval_id TEXT PRIMARY KEY NOT NULL,
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            revision INTEGER NOT NULL CHECK(revision>0),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 131072),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """,
        // No session FK, due date or cascading deletion: minimal grant provenance is independently retained.
        """
        CREATE TABLE perpetual_grants(
            approval_id TEXT PRIMARY KEY NOT NULL,
            revision INTEGER NOT NULL CHECK(revision>0),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 131072),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """,
        """
        CREATE TABLE security_audit_events(
            sequence INTEGER PRIMARY KEY NOT NULL CHECK(sequence>0),
            correlation_id TEXT UNIQUE NOT NULL,
            previous_hash TEXT NOT NULL CHECK(length(previous_hash)=64),
            hash TEXT NOT NULL CHECK(length(hash)=64),
            envelope TEXT NOT NULL CHECK(length(CAST(envelope AS BLOB)) BETWEEN 1 AND 131072)) STRICT
        """,
        """
        CREATE TABLE authority_head(
            singleton INTEGER PRIMARY KEY NOT NULL CHECK(singleton=1),
            sequence INTEGER NOT NULL CHECK(sequence>=0),
            hash TEXT NOT NULL CHECK(length(hash)=64)) STRICT
        """,
    ];

    internal const string MetadataTable = """
        CREATE TABLE session_metadata(
            session_id TEXT PRIMARY KEY NOT NULL REFERENCES work_sessions(session_id),
            revision INTEGER NOT NULL CHECK(revision>0),
            name TEXT NOT NULL CHECK(length(CAST(name AS BLOB)) BETWEEN 1 AND 480),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """;

    internal static readonly string[] MetadataTables = [.. Tables, MetadataTable];
    internal const string WaitTable = """
        CREATE TABLE host_task_waits(
            task_id TEXT PRIMARY KEY NOT NULL REFERENCES host_tasks(task_id),
            question_id TEXT UNIQUE NOT NULL REFERENCES host_questions(question_id),
            generation INTEGER NOT NULL CHECK(generation>0),
            run_id TEXT NOT NULL,
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal const string RunTable = """
        CREATE TABLE host_task_runs(
            task_id TEXT PRIMARY KEY NOT NULL REFERENCES host_tasks(task_id),
            run_id TEXT NOT NULL CHECK(length(run_id)=36)) STRICT
        """;
    internal static readonly string[] AuthorityTables = [.. MetadataTables, .. WindowsSqliteHostTaskStore.Schema, RunTable, WaitTable];
    internal static readonly string[] HistorySchema =
    [
        """
        CREATE TABLE session_history_heads(
            session_id TEXT PRIMARY KEY NOT NULL REFERENCES work_sessions(session_id),
            sequence INTEGER NOT NULL CHECK(sequence>=0)) STRICT
        """,
        """
        CREATE TABLE session_history(
            event_id TEXT UNIQUE NOT NULL,
            session_id TEXT NOT NULL REFERENCES session_history_heads(session_id),
            sequence INTEGER NOT NULL CHECK(sequence>0),
            source TEXT NOT NULL CHECK(length(CAST(source AS BLOB)) BETWEEN 1 AND 131072),
            digest TEXT NOT NULL CHECK(length(digest)=64),
            projection TEXT NOT NULL CHECK(length(CAST(projection AS BLOB)) BETWEEN 1 AND 131072),
            PRIMARY KEY(session_id,sequence)) STRICT
        """,
    ];
    internal const string QueueTable = """
        CREATE TABLE session_queue(
            task_id TEXT PRIMARY KEY NOT NULL REFERENCES host_tasks(task_id),
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            revision INTEGER NOT NULL CHECK(revision>0),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 4096),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal static readonly string[] HistoryTables = [.. AuthorityTables, .. HistorySchema];
    internal static readonly string[] QueueTables = [.. HistoryTables, QueueTable];
    internal const string RetentionTable = """
        CREATE TABLE session_retention(
            session_id TEXT PRIMARY KEY NOT NULL REFERENCES work_sessions(session_id),
            last_activity TEXT NOT NULL,
            archive_days INTEGER NOT NULL CHECK(archive_days>=1),
            delete_days INTEGER NOT NULL CHECK(delete_days>archive_days AND delete_days<=365),
            perpetual INTEGER NOT NULL CHECK(perpetual IN (0,1)),
            purged INTEGER NOT NULL CHECK(purged IN (0,1)),
            exemption_audit INTEGER REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal static readonly string[] RetentionTables = [.. QueueTables, RetentionTable];
    internal const string MemoryProfileTable = """
        CREATE TABLE memory_profile(
            singleton INTEGER PRIMARY KEY NOT NULL CHECK(singleton=1),
            profile_id TEXT NOT NULL CHECK(length(profile_id)=36)) STRICT
        """;
    internal const string MemoryTable = """
        CREATE TABLE reviewed_memory(
            memory_id TEXT PRIMARY KEY NOT NULL,
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            revision INTEGER NOT NULL CHECK(revision>0),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 8192),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal static readonly string[] MemoryTables = [.. RetentionTables, MemoryProfileTable, MemoryTable];
    internal const string AttachmentTable = """
        CREATE TABLE session_file(
            session_id TEXT PRIMARY KEY NOT NULL REFERENCES work_sessions(session_id),
            revision INTEGER NOT NULL CHECK(revision>0),
            descriptor TEXT NOT NULL CHECK(length(CAST(descriptor AS BLOB)) BETWEEN 1 AND 8192),
            body BLOB CHECK(body IS NULL OR length(body)<=262144),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal static readonly string[] AttachmentTables = [.. MemoryTables, AttachmentTable];
    internal const string SessionProviderProfileTable = """
        CREATE TABLE session_provider_profile(
            session_id TEXT PRIMARY KEY NOT NULL REFERENCES work_sessions(session_id),
            generation INTEGER NOT NULL CHECK(generation>0),
            revision INTEGER NOT NULL CHECK(revision>0),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 4096),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal static readonly string[] ProviderProfileTables = [.. AttachmentTables, SessionProviderProfileTable];
    internal static readonly string SessionProviderProcessingTable =
        SessionProviderProfileTable.Replace("4096", "8192", StringComparison.Ordinal);
    internal const string QueueOrderTable = """
        CREATE TABLE session_queue_order(
            order_id TEXT PRIMARY KEY NOT NULL,
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            run_id TEXT NOT NULL CHECK(length(run_id)=36),
            generation INTEGER NOT NULL CHECK(generation>0),
            revision INTEGER NOT NULL CHECK(revision>0),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 4096),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence),
            UNIQUE(session_id,run_id,generation)) STRICT
        """;
    internal static readonly string[] QueueOrderTables = [.. ProviderProfileTables, QueueOrderTable];
    internal static readonly string[] ConversationSchema =
    [
        """
        CREATE TABLE conversation_drafts(
            session_id TEXT PRIMARY KEY NOT NULL REFERENCES work_sessions(session_id),
            revision INTEGER NOT NULL CHECK(revision>0),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 32768),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """,
        """
        CREATE TABLE conversation_messages(
            request_id TEXT PRIMARY KEY NOT NULL,
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            sequence INTEGER NOT NULL CHECK(sequence BETWEEN 1 AND 100),
            revision INTEGER NOT NULL CHECK(revision BETWEEN 1 AND 3),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 32768),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence),
            UNIQUE(session_id,sequence)) STRICT
        """,
    ];
    internal static readonly string[] LegacyConversationSchema =
    [
        ConversationSchema[0],
        ConversationSchema[1].Replace("revision BETWEEN 1 AND 3", "revision BETWEEN 1 AND 2", StringComparison.Ordinal),
    ];
    internal static readonly string[] LegacyConversationTables = [.. QueueOrderTables, .. LegacyConversationSchema];
    internal static readonly string[] ConversationTables = [.. QueueOrderTables, .. ConversationSchema];
    internal const string SessionPermissionTable = """
        CREATE TABLE session_permission(
            session_id TEXT PRIMARY KEY NOT NULL REFERENCES work_sessions(session_id),
            generation INTEGER NOT NULL CHECK(generation>0),
            revision INTEGER NOT NULL CHECK(revision>1),
            level INTEGER NOT NULL CHECK(level BETWEEN 0 AND 2),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal const string SessionAdmissionTable = """
        CREATE TABLE session_admissions(
            admission_id TEXT PRIMARY KEY NOT NULL,
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            run_id TEXT NOT NULL,
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 131072),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal static readonly string[] SessionPermissionTables =
        [.. ConversationTables, SessionPermissionTable, SessionAdmissionTable];
    internal const string AnswerReviewTable = """
        CREATE TABLE conversation_answer_reviews(
            request_id TEXT PRIMARY KEY NOT NULL REFERENCES conversation_messages(request_id),
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            revision INTEGER NOT NULL CHECK(revision>0),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 2048),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal static readonly string[] AnswerReviewTables = [.. SessionPermissionTables, AnswerReviewTable];
    internal const string ModelUsageTable = """
        CREATE TABLE session_model_usage(
            turn_id TEXT PRIMARY KEY NOT NULL,
            request_id TEXT NOT NULL,
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            task_id TEXT NOT NULL REFERENCES host_tasks(task_id),
            generation INTEGER NOT NULL CHECK(generation>0),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 4096),
            digest TEXT NOT NULL CHECK(length(digest)=64)) STRICT
        """;
    internal const string AuditAnchorTable = """
        CREATE TABLE authority_retention_anchor(
            singleton INTEGER PRIMARY KEY NOT NULL CHECK(singleton=1),
            version INTEGER NOT NULL CHECK(version=1),
            sequence INTEGER NOT NULL CHECK(sequence>=0),
            hash TEXT NOT NULL CHECK(length(hash)=64),
            cutoff_utc INTEGER NOT NULL CHECK(cutoff_utc>=0)) STRICT
        """;
    internal static readonly string[] AuditRetentionTables = [.. AnswerReviewTables, AuditAnchorTable];
    internal static readonly string[] ModelUsageTables = [.. AuditRetentionTables, ModelUsageTable];
    internal const string KnowledgeSourceBindingTable = """
        CREATE TABLE session_knowledge_source(
            session_id TEXT PRIMARY KEY NOT NULL REFERENCES work_sessions(session_id),
            revision INTEGER NOT NULL CHECK(revision>0),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 2048),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal static readonly string[] KnowledgeSourceBindingTables = [.. ModelUsageTables, KnowledgeSourceBindingTable];
    // Kora replies to chat commands: separate from conversation_messages so they never enter the model-turn lifecycle.
    internal const string KoraEntryTable = """
        CREATE TABLE conversation_kora_entries(
            request_id TEXT PRIMARY KEY NOT NULL,
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            sequence INTEGER NOT NULL CHECK(sequence BETWEEN 1 AND 200),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 32768),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence),
            UNIQUE(session_id,sequence)) STRICT
        """;
    internal static readonly string[] KoraEntryTables = [.. KnowledgeSourceBindingTables, KoraEntryTable];
    // Content rows bound to their original turn's committed request generation; removed with the session conversation.
    internal const string ScreenshotTable = """
        CREATE TABLE session_screenshots(
            screenshot_id TEXT PRIMARY KEY NOT NULL CHECK(length(screenshot_id)=36),
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            request_id TEXT NOT NULL CHECK(length(request_id)=36),
            task_id TEXT NOT NULL REFERENCES host_tasks(task_id),
            generation INTEGER NOT NULL CHECK(generation>0),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence),
            captured_at INTEGER NOT NULL CHECK(captured_at>0),
            image_index INTEGER NOT NULL CHECK(image_index BETWEEN 0 AND 7),
            label TEXT NOT NULL CHECK(length(label) BETWEEN 1 AND 160),
            width INTEGER NOT NULL CHECK(width BETWEEN 1 AND 1568),
            height INTEGER NOT NULL CHECK(height BETWEEN 1 AND 1568),
            digest TEXT NOT NULL CHECK(length(digest)=64),
            png BLOB NOT NULL CHECK(length(png) BETWEEN 8 AND 3500000),
            UNIQUE(request_id,image_index)) STRICT
        """;
    internal static readonly string[] ScreenshotTables = [.. KoraEntryTables, ScreenshotTable];
    internal static readonly string[] ObservationTables = ScreenshotTables
        .Select(table => string.Equals(table, LegacyObservationTable, StringComparison.Ordinal) ? ObservationTable : table).ToArray();
    // Script file-access rules are not session-owned: Always and Never rules outlive the session that created them.
    internal const string FileAccessRuleTable = """
        CREATE TABLE file_access_rules(
            rule_id TEXT PRIMARY KEY NOT NULL CHECK(length(rule_id)=36),
            source_partition TEXT NOT NULL CHECK(length(source_partition) BETWEEN 1 AND 128),
            skill_id TEXT NOT NULL CHECK(length(skill_id) BETWEEN 1 AND 128),
            revision INTEGER NOT NULL CHECK(revision>0),
            active INTEGER NOT NULL CHECK(active IN (0,1)),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 131072),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal static readonly string[] FileAccessTables = [.. ObservationTables, FileAccessRuleTable];

    // Version 23 widens one stored message so an answer can reach the largest reply size. Earlier versions keep 32 KiB.
    internal const string ConversationMessageTable = """
        CREATE TABLE conversation_messages(
            request_id TEXT PRIMARY KEY NOT NULL,
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            sequence INTEGER NOT NULL CHECK(sequence BETWEEN 1 AND 100),
            revision INTEGER NOT NULL CHECK(revision BETWEEN 1 AND 3),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 94208),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence),
            UNIQUE(session_id,sequence)) STRICT
        """;
    internal static readonly string[] ConversationMessageTables = FileAccessTables
        .Select(table => string.Equals(table, ConversationSchema[1], StringComparison.Ordinal) ? ConversationMessageTable : table).ToArray();
    internal static readonly string[] ProviderProcessingTables = ConversationMessageTables
        .Select(table => string.Equals(table, SessionProviderProfileTable, StringComparison.Ordinal) ? SessionProviderProcessingTable : table).ToArray();
    internal static readonly string[] RetryTables =
    [
        """
        CREATE TABLE conversation_retry_links(
            request_id TEXT PRIMARY KEY NOT NULL REFERENCES conversation_messages(request_id),
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 4096),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """,
        """
        CREATE TABLE conversation_attempt_settlements(
            request_id TEXT PRIMARY KEY NOT NULL REFERENCES conversation_messages(request_id),
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 4096),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """,
    ];
    internal static readonly string[] ConversationRetryTables = [.. ProviderProcessingTables, .. RetryTables];
    internal static readonly string ProviderBaselineProfileTable = SessionProviderProcessingTable.Replace("8192", "16384", StringComparison.Ordinal);
    internal const string SessionProviderBaselineTable = """
        CREATE TABLE session_provider_baseline(
            session_id TEXT PRIMARY KEY NOT NULL REFERENCES work_sessions(session_id),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 8192),
            audit_sequence INTEGER REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal static readonly string[] ProviderBaselineTables = [.. ConversationRetryTables.Select(table =>
        string.Equals(table, SessionProviderProcessingTable, StringComparison.Ordinal) ? ProviderBaselineProfileTable : table),
        SessionProviderBaselineTable];

    internal const string SavedScriptTable = """
        CREATE TABLE saved_scripts(
            approval_id TEXT PRIMARY KEY NOT NULL,
            scoped_id TEXT REFERENCES scoped_grants(approval_id) ON DELETE CASCADE CHECK(scoped_id IS NULL OR scoped_id=approval_id),
            wrapped_key BLOB NOT NULL CHECK(length(wrapped_key) BETWEEN 1 AND 4096),
            nonce BLOB NOT NULL CHECK(length(nonce)=12),
            tag BLOB NOT NULL CHECK(length(tag)=16),
            ciphertext BLOB NOT NULL CHECK(length(ciphertext) BETWEEN 1 AND 262144)) STRICT
        """;
    internal static readonly string[] SavedScriptTables = [.. ProviderBaselineTables, SavedScriptTable];
    internal const string PresentationTable = """
        CREATE TABLE conversation_presentation(
            request_id TEXT PRIMARY KEY NOT NULL REFERENCES conversation_messages(request_id) ON DELETE CASCADE,
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            revision INTEGER NOT NULL CHECK(revision>0),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 8192),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal const string VisibleOutputTable = """
        CREATE TABLE session_visible_output(
            session_id TEXT PRIMARY KEY NOT NULL,
            sequence INTEGER NOT NULL CHECK(sequence BETWEEN 1 AND 100),
            audit_sequence INTEGER REFERENCES security_audit_events(sequence),
            FOREIGN KEY(session_id,sequence) REFERENCES conversation_messages(session_id,sequence) ON DELETE CASCADE) STRICT
        """;
    internal static readonly string[] PresentationTables =
        [.. SavedScriptTables, PresentationTable, VisibleOutputTable, WindowsSqliteHostInteractionStore.AutomationTable];

    internal static readonly string[] CurrentAuthorityTables =
    [
        """
        CREATE TABLE task_original_control(
            task_id TEXT PRIMARY KEY NOT NULL REFERENCES host_tasks(task_id),
            generation INTEGER NOT NULL CHECK(generation>0),
            source INTEGER NOT NULL CHECK(source IN (1,2)),
            run_id TEXT NOT NULL CHECK(length(run_id)=36),
            audit_sequence INTEGER NOT NULL CHECK(audit_sequence>0),
            digest TEXT NOT NULL CHECK(length(digest)=64)) STRICT
        """,
        """
        CREATE TABLE session_metadata_source(
            session_id TEXT PRIMARY KEY NOT NULL REFERENCES work_sessions(session_id),
            revision INTEGER NOT NULL CHECK(revision>0),
            source INTEGER NOT NULL CHECK(source BETWEEN 0 AND 3),
            audit_sequence INTEGER REFERENCES security_audit_events(sequence)) STRICT
        """,
        """
        CREATE TABLE host_control_sessions(
            session_id TEXT PRIMARY KEY NOT NULL REFERENCES work_sessions(session_id),
            area TEXT NOT NULL CHECK(length(area) BETWEEN 1 AND 128),
            digest TEXT NOT NULL CHECK(length(digest)=64),
            audit_sequence INTEGER NOT NULL CHECK(audit_sequence>0)) STRICT
        """,
        """
        CREATE TABLE session_provider_state(
            session_id TEXT PRIMARY KEY NOT NULL REFERENCES work_sessions(session_id),
            revision INTEGER NOT NULL CHECK(revision>=0),
            phase INTEGER NOT NULL CHECK(phase BETWEEN 0 AND 3),
            task_id TEXT REFERENCES host_tasks(task_id),
            generation INTEGER CHECK(generation>0),
            staged TEXT CHECK(length(CAST(staged AS BLOB)) BETWEEN 1 AND 16384),
            digest TEXT NOT NULL CHECK(length(digest)=64),
            audit_sequence INTEGER REFERENCES security_audit_events(sequence),
            CHECK((phase IN (1,2))=(task_id IS NOT NULL)),
            CHECK((phase IN (1,2))=(generation IS NOT NULL)),
            CHECK((phase IN (1,2))=(audit_sequence IS NOT NULL)),
            CHECK((phase=2)=(staged IS NOT NULL))) STRICT
        """,
    ];
    internal static readonly string[] OperationalTables = [.. PresentationTables, .. CurrentAuthorityTables];
    internal const string ConversationRecoveryTable = """
        CREATE TABLE conversation_recovery_state(
            request_id TEXT PRIMARY KEY NOT NULL REFERENCES conversation_messages(request_id) DEFERRABLE INITIALLY DEFERRED,
            session_id TEXT NOT NULL REFERENCES work_sessions(session_id),
            payload TEXT NOT NULL CHECK(length(CAST(payload AS BLOB)) BETWEEN 1 AND 65536),
            digest TEXT NOT NULL CHECK(length(digest)=64),
            audit_sequence INTEGER NOT NULL REFERENCES security_audit_events(sequence)) STRICT
        """;
    internal static readonly string[] ConversationRecoveryTables = [.. OperationalTables, ConversationRecoveryTable];
    // Current attachment publication and hold state. It is operational authority; audit only binds it.
    internal const string AttachmentStateTable = """
        CREATE TABLE session_file_state(
            session_id TEXT PRIMARY KEY NOT NULL REFERENCES session_file(session_id),
            revision INTEGER NOT NULL CHECK(revision>0),
            phase INTEGER NOT NULL CHECK(phase BETWEEN 0 AND 3),
            storage_revision INTEGER NOT NULL CHECK(storage_revision>0),
            task_id TEXT REFERENCES host_tasks(task_id),
            digest TEXT NOT NULL CHECK(length(digest)=64),
            audit_sequence INTEGER REFERENCES security_audit_events(sequence),
            CHECK((phase IN (2,3))=(task_id IS NOT NULL))) STRICT
        """;
    internal static readonly string[] CurrentTables = [.. ConversationRecoveryTables, AttachmentStateTable];
}
