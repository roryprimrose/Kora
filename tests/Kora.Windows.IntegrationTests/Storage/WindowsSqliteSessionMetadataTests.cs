using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Diagnostics;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed class WindowsSqliteSessionMetadataTests
{
    [WindowsFact]
    public async Task NewChatReceiptMatchesTheCommittedPolicyAndEmptyPageAfterReopen()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        f.Store.BindSessionPermissionDefault(static () => SessionPermissionLevel.ModelReview);
        var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, new());
        var receipt = await workspace.CreateAutomaticChatWithReceiptAsync(RequestOrigin.LocalUi, f.Token);
        f.Reopen();
        var session = receipt.Session.Authority.SessionId;
        (await f.Store.ReadMetadataAsync(session, f.Token)).Should().Be(receipt.Session);
        receipt.Permission.Level.Should().Be(SessionPermissionLevel.ModelReview);
        (await f.Store.ReadSessionPermissionAsync(session, f.Token)).Should().Be(receipt.Permission);
        var page = await f.Store.ReadConversationPageAsync(session, null, 25, f.Token);
        page.Messages.Should().BeEmpty();
        page.Should().BeEquivalentTo(receipt.Page);
    }

    [WindowsFact]
    public async Task ConditionalBlankChatCreationCountsOnlyListedActiveConversationsAndCommitsAtMostOne()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync(named: false);
        await WindowsSqliteConversationTests.FinishInitial(f);
        var service = WindowsSqliteSessionWorkspaceTests.Service(f, new());
        var control = await service.CreateAsync(new("Kora version"), RequestOrigin.LocalUi, f.Token);
        var done = await service.CreateAsync(new("Done conversation"), RequestOrigin.LocalUi, f.Token);
        await service.ChangeLifecycleAsync(done.Authority.SessionId, done.Authority.Generation, false, RequestOrigin.LocalUi, f.Token);

        var tasks = f.Count("host_tasks");
        (await ReadAsUi(() => service.HasListedActiveChatAsync(f.Token))).Should().BeFalse("hidden controls and Done conversations are not listed Active chats");
        f.Count("host_tasks").Should().Be(tasks, "the check is a read and records no task");
        var results = await Task.WhenAll(CreateBlank(), CreateBlank());
        var created = results.OfType<NewChatReceipt>().Should().ContainSingle().Which;
        created.Page.Messages.Should().BeEmpty();
        created.Permission.Should().Be(SessionPermissionPolicy.Default(created.Session.Authority));
        f.Reopen();
        service = WindowsSqliteSessionWorkspaceTests.Service(f, new());

        var listed = (await ReadAsUi(() => service.ReadListAsync(null, 25, f.Token))).Records;
        listed.Where(entry => entry.Authority.IsActive).Should().Equal(created.Session);
        listed.Should().Contain(entry => entry.Authority.SessionId == done.Authority.SessionId && !entry.Authority.IsActive);
        listed.Should().NotContain(entry => entry.Authority.SessionId == control.Authority.SessionId
            || entry.Authority.SessionId == f.Request.SessionId);
        tasks = f.Count("host_tasks");
        (await ReadAsUi(() => service.HasListedActiveChatAsync(f.Token))).Should().BeTrue();
        f.Count("host_tasks").Should().Be(tasks);
        (await service.CreateAutomaticChatWithReceiptAsync(RequestOrigin.LocalUi, f.Token)).Session
            .Should().NotBe(created.Session, "manual New session is not conditional");

        Task<NewChatReceipt?> CreateBlank() => service.CreateAutomaticChatIfNoActiveAsync(RequestOrigin.LocalUi,
            static () => true, f.Token);

        // Sessions window reads run inside the window's own host request, as SessionsViewModel.RunAsync does.
        static async Task<T> ReadAsUi<T>(Func<Task<T>> read)
        {
            using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Desktop, HostOperation.Request);
            return await read();
        }
    }

    [WindowsFact]
    public async Task AutomaticNamesRequireTheirCurrentAuditMarkerAndPreserveAllLegacyAndManualNames()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync(named: false);
        await WindowsSqliteSessionWorkspaceTests.FinishAsync(f, HostTaskState.Succeeded);
        var service = WindowsSqliteSessionWorkspaceTests.Service(f, new());
        var legacy = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var manual = await service.CreateAsync(new(SessionName.Default), RequestOrigin.LocalUi, f.Token);
        var automatic = await service.CreateAutomaticChatAsync(RequestOrigin.LocalUi, f.Token);
        var retainedAt = (await f.Store.ReadRetentionAsync(automatic.Authority.SessionId, f.Token)).LastMeaningfulActivity;
        automatic.Metadata!.NameSource.Should().Be(SessionNameSource.AutomaticPlaceholder);
        f.Reopen();
        automatic = await f.Store.ReadMetadataAsync(automatic.Authority.SessionId, f.Token);
        automatic.Metadata!.NameSource.Should().Be(SessionNameSource.AutomaticPlaceholder);
        foreach (var protectedTarget in new[] { legacy, manual, manual with
            { Metadata = manual.Metadata! with { NameSource = SessionNameSource.AutomaticPlaceholder } } })
        {
            var control = WindowsSqliteConversationTests.Fresh(protectedTarget.Authority.SessionId);
            using var root = HostActivity.BeginRoot(control, HostActivityLayer.Application, HostOperation.Request);
            await f.Store.RecordControlIntentAsync(control, f.Token);
            await f.Store.Invoking(store => store.SetAutomaticSessionNameAsync(control, protectedTarget, new("First prompt"),
                SessionNameSource.FirstPrompt, "First prompt", null, static () => true, f.Token).AsTask())
                .Should().ThrowAsync<InvalidOperationException>();
        }
        var named = await SetName(automatic, SessionNameSource.FirstPrompt, "First prompt\nExact second line", null);
        named.Metadata!.Name.Value.Should().Be("First prompt");
        named.Metadata.Revision.Value.Should().Be(2);
        named.Authority.Should().Be(automatic.Authority);
        (await f.Store.ReadRetentionAsync(automatic.Authority.SessionId, f.Token)).LastMeaningfulActivity.Should().Be(retainedAt);
        var renamed = await service.RenameAsync(named.Authority.SessionId, named.Authority.Generation,
            named.Metadata.Revision.Value, named.Metadata.Name, RequestOrigin.LocalUi, f.Token);
        renamed.Metadata!.NameSource.Should().Be(SessionNameSource.Protected);
        // Earlier automatic commits stay lawful history after a rename; they never reopen the name to replacement.
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.ReadMetadataAsync(renamed.Authority.SessionId, f.Token)).Should().Be(renamed);
        (await f.Store.ReadMetadataAsync(manual.Authority.SessionId, f.Token)).Should().Be(manual);
        (await f.Store.ReadMetadataAsync(legacy.Authority.SessionId, f.Token)).Should().Be(legacy);

        async Task<SessionWorkspaceEntry> SetName(SessionWorkspaceEntry target, SessionNameSource source,
            string prompt, ConversationMessage? answer)
        {
            var control = WindowsSqliteConversationTests.Fresh(target.Authority.SessionId);
            using var root = HostActivity.BeginRoot(control, HostActivityLayer.Application, HostOperation.Request);
            await f.Store.RecordControlIntentAsync(control, f.Token);
            return await f.Store.SetAutomaticSessionNameAsync(control, target, new("First prompt"), source, prompt,
                answer, static () => true, f.Token);
        }
    }

    [WindowsFact]
    public async Task GeneratedTitleUsesOnlyTheExactRetainedSuccessfulAnswerAndIsIdempotentAfterRestart()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var service = WindowsSqliteSessionWorkspaceTests.Service(f, new());
        var target = await service.CreateAutomaticChatAsync(RequestOrigin.LocalUi, f.Token);
        target = await service.SetAutomaticNameAsync(target, new("Original prompt"), SessionNameSource.FirstPrompt,
            "Original prompt", null, RequestOrigin.LocalUi, static () => true, f.Token);
        var request = WindowsSqliteConversationTests.Fresh(target.Authority.SessionId);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        ConversationMessage answer;
        using (var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RetainConversationMessageAsync(request, target.Authority.Generation, target.Metadata!.Revision.Value,
                "Original prompt", static () => true, f.Token);
            await f.Store.BeginConversationExecutionAsync(request, provenance, target.Metadata.Revision.Value, static () => true, f.Token);
            answer = (await f.Store.CompleteConversationExecutionAsync(request,
                new(ModelTurnOutcome.Succeeded, ModelTurnReason.None, provenance, new("Exact genuine answer", null))
                { ProposedSessionTitle = new("Model-generated subject") }, static () => true, f.Token)).Message;
        }
        var clock = (await f.Store.ReadRetentionAsync(target.Authority.SessionId, f.Token)).LastMeaningfulActivity;
        var named = await service.SetAutomaticNameAsync(target, answer.AssistantResponse!.ProposedSessionTitle!,
            SessionNameSource.Model, null, answer, RequestOrigin.LocalUi, static () => true, f.Token);
        named.Metadata!.NameSource.Should().Be(SessionNameSource.Model);
        (await f.Store.ReadRetentionAsync(target.Authority.SessionId, f.Token)).LastMeaningfulActivity.Should().Be(clock);
        f.Reopen();
        (await f.Store.ReadMetadataAsync(target.Authority.SessionId, f.Token)).Should().Be(named);
        var storeService = WindowsSqliteSessionWorkspaceTests.Service(f, new());
        await storeService.Invoking(owner => owner.SetAutomaticNameAsync(target, new("Different"), SessionNameSource.Model,
            null, answer, RequestOrigin.LocalUi, static () => true, f.Token)).Should().ThrowAsync<InvalidOperationException>();
        (await f.Store.ReadMetadataAsync(target.Authority.SessionId, f.Token)).Should().Be(named);
        (await f.Store.ReadConversationMessageAsync(request.SessionId, request.RequestId, f.Token)).Should().Be(answer);
        using var connection = f.OpenRaw();
        using var audit = connection.CreateCommand();
        audit.CommandText = "SELECT group_concat(envelope) FROM security_audit_events;";
        ((string)audit.ExecuteScalar()!).Should().NotContain("Model-generated subject").And.NotContain("Exact genuine answer");
    }

    [Theory]
    [InlineData("manual")]
    [InlineData("done")]
    [InlineData("foreign-source")]
    public async Task LateGeneratedTitlesNeverOverwriteManualLifecycleOrCanonicalSourceChanges(string change)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var service = WindowsSqliteSessionWorkspaceTests.Service(f, new());
        var target = await service.CreateAutomaticChatAsync(RequestOrigin.LocalUi, f.Token);
        target = await service.SetAutomaticNameAsync(target, new("Prompt"), SessionNameSource.FirstPrompt, "Prompt",
            null, RequestOrigin.LocalUi, static () => true, f.Token);
        var request = WindowsSqliteConversationTests.Fresh(target.Authority.SessionId);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        ConversationMessage answer;
        using (var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RetainConversationMessageAsync(request, target.Authority.Generation, target.Metadata!.Revision.Value,
                "Prompt", static () => true, f.Token);
            await f.Store.BeginConversationExecutionAsync(request, provenance, target.Metadata.Revision.Value, static () => true, f.Token);
            answer = (await f.Store.CompleteConversationExecutionAsync(request,
                new(ModelTurnOutcome.Succeeded, ModelTurnReason.None, provenance, new("Genuine answer", null))
                { ProposedSessionTitle = new("Suggested subject") }, static () => true, f.Token)).Message;
        }
        var expected = target;
        if (change is "manual")
        {
            expected = await service.RenameAsync(target.Authority.SessionId, target.Authority.Generation,
                target.Metadata!.Revision.Value, target.Metadata.Name, RequestOrigin.LocalUi, f.Token);
        }
        if (change is "done")
        {
            await service.ChangeLifecycleAsync(target.Authority.SessionId, target.Authority.Generation, false, RequestOrigin.LocalUi, f.Token);
            expected = await f.Store.ReadMetadataAsync(target.Authority.SessionId, f.Token);
        }
        if (change is "foreign-source")
        {
            var foreign = WindowsSqliteConversationTests.Fresh(target.Authority.SessionId);
            var foreignProvenance = provenance with { Request = foreign };
            answer = answer with { Request = foreign, Execution = foreignProvenance,
                AssistantResponse = answer.AssistantResponse! with { Provenance = foreignProvenance } };
            answer.Validate();
        }
        await service.Invoking(owner => owner.SetAutomaticNameAsync(expected, new("Suggested subject"), SessionNameSource.Model,
            null, answer, RequestOrigin.LocalUi, static () => true, f.Token)).Should().ThrowAsync<InvalidOperationException>();
        (await f.Store.ReadMetadataAsync(target.Authority.SessionId, f.Token)).Should().Be(expected);
    }

    [Theory]
    [InlineData("input")]
    [InlineData("privacy")]
    [InlineData("revision")]
    [InlineData("cancel")]
    public async Task AutomaticNameAdmissionIsCheckedAtThePhysicalCommit(string retirement)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var service = WindowsSqliteSessionWorkspaceTests.Service(f, access);
        var target = await service.CreateAutomaticChatAsync(RequestOrigin.LocalUi, f.Token);
        var current = true;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(f.Token);
        var checkpoint = new InteractionTransactionCheckpoint
        {
            Commit = (_, _) =>
            {
                if (retirement is "input") { current = false; }
                if (retirement is "privacy") { access.CanControl = false; }
                if (retirement is "revision") { access.ControlRevision++; }
                if (retirement is "cancel") { cancellation.Cancel(); }
            },
        };
        f.Reopen(checkpoint);
        service = WindowsSqliteSessionWorkspaceTests.Service(f, access);
        await service.Invoking(owner => owner.SetAutomaticNameAsync(target, new("Original"), SessionNameSource.FirstPrompt,
            "Original", null, RequestOrigin.LocalUi, () => current, cancellation.Token)).Should().ThrowAsync<Exception>();
        (await f.Store.ReadMetadataAsync(target.Authority.SessionId, f.Token)).Should().Be(target);
    }

    [WindowsFact]
    public async Task Named_creation_reopens_empty_active_authority_and_duplicate_names_never_resolve_subjects()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync(named: false);
        var service = WindowsSqliteSessionWorkspaceTests.Service(fixture, new());
        var audits = fixture.Count("security_audit_events");
        var name = new SessionName("Private café \U0001F600");
        var first = await service.CreateAsync(name, RequestOrigin.LocalUi, fixture.Token);
        var second = await service.CreateAsync(name, RequestOrigin.ActivatedVoice, fixture.Token);
        first.Authority.SessionId.Should().NotBe(second.Authority.SessionId);
        first.Authority.Generation.Value.Should().Be(1);
        first.Metadata!.Revision.Value.Should().Be(1);
        first.Authority.IsActive.Should().BeTrue();
        (await fixture.Store.ReadQuestionsAsync(first.Authority.SessionId, fixture.Token)).Should().BeEmpty();
        (await fixture.Store.ReadTaskPageAsync(first.Authority.SessionId, null, 25, fixture.Token)).Records
            .Should().ContainSingle().Which.State.Should().Be(HostTaskState.Succeeded);
        (await fixture.Store.ReadGrantsAsync(fixture.Token)).Should().BeEmpty();
        fixture.Count("security_audit_events").Should().Be(audits + 2);
        fixture.Reopen();
        var rows = new List<Kora.Core.Storage.SessionWorkspaceEntry>();
        Guid? cursor = null;
        do
        {
            var page = await fixture.Store.ReadMetadataPageAsync(cursor, 1, fixture.Token);
            page.Records.Length.Should().BeLessThanOrEqualTo(1);
            rows.AddRange(page.Records);
            cursor = page.Next;
        } while (cursor is not null);
        rows.Should().HaveCount(3);
        rows.Single(row => row.Authority.SessionId == first.Authority.SessionId).Should().Be(first);
        rows.Single(row => row.Authority.SessionId == second.Authority.SessionId).Should().Be(second);
        rows.Single(row => row.Authority.SessionId == fixture.Request.SessionId).Metadata.Should().BeNull();
        using var connection = fixture.OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT envelope FROM security_audit_events;";
        using var reader = command.ExecuteReader();
        while (reader.Read()) { reader.GetString(0).Should().NotContain(name.Value); }
    }

    [WindowsFact]
    public async Task Rename_preserves_Done_generation_typed_history_and_independent_grants_and_rejects_stale_tokens()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync(named: false);
        var perpetual = await fixture.GrantAsync("perpetual");
        await WindowsSqliteSessionWorkspaceTests.FinishAsync(fixture, HostTaskState.Succeeded);
        var service = WindowsSqliteSessionWorkspaceTests.Service(fixture, new());
        var done = await service.ChangeLifecycleAsync(fixture.Request.SessionId, new(1), false, RequestOrigin.LocalUi, fixture.Token);
        var questions = await fixture.Store.ReadQuestionsAsync(done.SessionId, fixture.Token);
        var first = await service.RenameAsync(done.SessionId, done.Generation, 0, new("Done name"), RequestOrigin.LocalUi, fixture.Token);
        first.Authority.Should().Be(done);
        first.Metadata!.Revision.Value.Should().Be(1);
        var stale = () => service.RenameAsync(done.SessionId, done.Generation, 0, new("Stale"), RequestOrigin.LocalUi, fixture.Token);
        await stale.Should().ThrowAsync<InvalidOperationException>();
        var wrongGeneration = () => service.RenameAsync(done.SessionId, new(1), 1, new("Stale"), RequestOrigin.LocalUi, fixture.Token);
        await wrongGeneration.Should().ThrowAsync<InvalidOperationException>();
        var second = await service.RenameAsync(done.SessionId, done.Generation, 1, new("Done renamed"), RequestOrigin.ActivatedVoice, fixture.Token);
        second.Authority.Should().Be(done);
        second.Metadata!.Revision.Value.Should().Be(2);
        fixture.Reopen();
        (await fixture.Store.ReadMetadataPageAsync(null, 25, fixture.Token)).Records.Single().Should().Be(second);
        (await fixture.Store.ReadQuestionsAsync(done.SessionId, fixture.Token)).Should().BeEquivalentTo(questions, options => options.WithStrictOrdering());
        (await fixture.Store.ReadGrantsAsync(fixture.Token)).Should().ContainSingle().Which.Should().Be(perpetual);
        var absent = () => service.RenameAsync(new(Guid.NewGuid()), new(1), 0, new("Missing"), RequestOrigin.LocalUi, fixture.Token);
        await absent.Should().ThrowAsync<InvalidDataException>();
    }

    [WindowsFact]
    public async Task V1_migration_preserves_exact_authority_audit_questions_grants_and_tasks_without_invented_names()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync(named: false);
        var grant = await fixture.GrantAsync("session");
        var authority = await fixture.Store.ReadSessionAsync(fixture.Request.SessionId, fixture.Token);
        var questions = await fixture.Store.ReadQuestionsAsync(fixture.Request.SessionId, fixture.Token);
        var audits = fixture.Count("security_audit_events");
        fixture.StageLegacy(1);
        fixture.Reopen();
        await fixture.Store.InitializeAsync(fixture.Token);
        var row = (await fixture.Store.ReadMetadataPageAsync(null, 25, fixture.Token)).Records.Single();
        row.Authority.Should().Be(authority);
        row.Metadata.Should().BeNull();
        (await fixture.Store.ReadQuestionsAsync(fixture.Request.SessionId, fixture.Token)).Should().BeEquivalentTo(questions, options => options.WithStrictOrdering());
        (await fixture.Store.ReadGrantsAsync(fixture.Token)).Should().ContainSingle().Which.Should().Be(grant);
        fixture.Count("security_audit_events").Should().Be(audits);
        (await fixture.Tasks.ReadTaskAsync(fixture.Request.TaskId, fixture.Token))!.State.Should().Be(HostTaskState.IntentRecorded);
        await WindowsSqliteSessionWorkspaceTests.Service(fixture, new()).RenameAsync(row.Authority.SessionId,
            row.Authority.Generation, 0, new("Migrated name"), RequestOrigin.LocalUi, fixture.Token);
        fixture.Reopen();
        (await fixture.Store.ReadMetadataPageAsync(null, 25, fixture.Token)).Records.Single().Metadata!.Name.Value.Should().Be("Migrated name");
    }

    [Theory]
    [InlineData("PRAGMA user_version=99;")]
    [InlineData("PRAGMA user_version=0;")]
    [InlineData("PRAGMA application_id=1;")]
    [InlineData("UPDATE session_metadata SET name='altered';")]
    [InlineData("UPDATE session_metadata SET name='e' || char(769);")]
    [InlineData("DELETE FROM session_metadata;")]
    [InlineData("DROP TABLE session_metadata;")]
    [InlineData("DROP TABLE session_metadata; PRAGMA user_version=1;")]
    public async Task Unknown_corrupt_or_missing_metadata_refuses_without_replacement(string sql)
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync(named: false);
        await WindowsSqliteSessionWorkspaceTests.Service(fixture, new()).RenameAsync(fixture.Request.SessionId,
            new(1), 0, new("Original"), RequestOrigin.LocalUi, fixture.Token);
        fixture.Mutate(sql);
        fixture.Reopen();
        var read = () => fixture.Store.ReadMetadataPageAsync(null, 25, fixture.Token).AsTask();
        await read.Should().ThrowAsync<InvalidDataException>();
    }

    [Theory]
    [InlineData("UPDATE session_metadata_source SET source=0,audit_sequence=NULL WHERE audit_sequence IS NOT NULL;")]
    [InlineData("UPDATE session_metadata_source SET source=0 WHERE audit_sequence IS NOT NULL;")]
    [InlineData("UPDATE session_metadata_source SET source=3 WHERE audit_sequence IS NOT NULL;")]
    [InlineData("UPDATE session_metadata_source SET audit_sequence=NULL WHERE audit_sequence IS NOT NULL;")]
    [InlineData("UPDATE session_metadata_source SET source=2 WHERE audit_sequence IS NULL;")]
    [InlineData("DELETE FROM session_metadata_source WHERE audit_sequence IS NOT NULL;")]
    public async Task Tampered_or_rolled_back_name_sources_refuse_startup(string sql)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync(named: false);
        await WindowsSqliteSessionWorkspaceTests.FinishAsync(f, HostTaskState.Succeeded);
        var service = WindowsSqliteSessionWorkspaceTests.Service(f, new());
        await service.CreateAsync(new("Manual"), RequestOrigin.LocalUi, f.Token);
        var automatic = await service.CreateAutomaticChatAsync(RequestOrigin.LocalUi, f.Token);
        automatic.Metadata!.NameSource.Should().Be(SessionNameSource.AutomaticPlaceholder);
        f.Mutate(sql);
        f.Reopen();
        await f.Store.Invoking(store => store.InitializeAsync(f.Token).AsTask()).Should().ThrowAsync<InvalidDataException>();
    }

    [WindowsFact]
    public async Task Cancelling_a_list_read_during_authority_validation_reports_cancellation()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync(named: false);
        // Enough committed audit history for validation to reach SQLite's progress (cancellation) callback.
        var service = WindowsSqliteSessionWorkspaceTests.Service(fixture, new());
        for (var i = 0; i < 20; i++) { await service.CreateAsync(new("Listed"), RequestOrigin.LocalUi, fixture.Token); }
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(fixture.Token);
        var validations = 0;
        fixture.Reopen(new InteractionTransactionCheckpoint
        {
            AuthorityValidation = () => { validations++; cancellation.Cancel(); },
        });

        var read = () => fixture.Store.ReadMetadataPageAsync(null, 25, cancellation.Token).AsTask();

        await read.Should().ThrowAsync<OperationCanceledException>();
        validations.Should().Be(1);
    }

    [WindowsFact]
    public async Task Missing_partitions_and_invalid_original_lineage_cannot_create_replacement_authority()
    {
        using var fixture = new InteractionStorageFixture();
        var service = WindowsSqliteSessionWorkspaceTests.Service(fixture, new());
        var create = () => service.CreateAsync(new("New"), RequestOrigin.LocalUi, fixture.Token);
        await create.Should().ThrowAsync<FileNotFoundException>();
        Directory.Exists(Path.Combine(fixture.Paths.LocalRoot, HostInteractionSchema.Partition)).Should().BeFalse();
        await fixture.InitializeAsync(named: false);
        var invalid = () => service.CreateAsync(new("New"), RequestOrigin.HostSystem, fixture.Token);
        await invalid.Should().ThrowAsync<InvalidOperationException>();
        var invalidRename = () => service.RenameAsync(fixture.Request.SessionId, new(1), 0,
            new("New"), RequestOrigin.HostSystem, fixture.Token);
        await invalidRename.Should().ThrowAsync<InvalidOperationException>();
        var passive = () => fixture.Store.ReadMetadataPageAsync(Guid.Empty, 51, fixture.Token).AsTask();
        await passive.Should().ThrowAsync<ArgumentOutOfRangeException>();
        fixture.Count("session_metadata").Should().Be(0);
        File.Delete(fixture.DatabasePath);
        await create.Should().ThrowAsync<InvalidDataException>();
        File.Exists(fixture.DatabasePath).Should().BeFalse();
    }

    [WindowsFact]
    public async Task Creating_renaming_and_finishing_a_session_notify_list_subscribers_after_commit()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync(named: false);
        var service = WindowsSqliteSessionWorkspaceTests.Service(fixture, new());
        var changes = 0;
        service.SessionListChanged += (_, _) => changes++;

        var created = await service.CreateAsync(new("Listed"), RequestOrigin.LocalUi, fixture.Token);
        changes.Should().Be(1, "a new session appears in every list");
        var renamed = await service.RenameAsync(created.Authority.SessionId, created.Authority.Generation, 1, new("Renamed"),
            RequestOrigin.LocalUi, fixture.Token);
        changes.Should().Be(2);
        await service.ChangeLifecycleAsync(renamed.Authority.SessionId, renamed.Authority.Generation, active: false,
            RequestOrigin.LocalUi, fixture.Token);
        changes.Should().Be(3);
        (await fixture.Store.ReadMetadataPageAsync(null, 25, fixture.Token)).Records
            .Single(row => row.Authority.SessionId == created.Authority.SessionId).Metadata!.Name.Value.Should().Be("Renamed");
    }

    [WindowsFact]
    public async Task Identical_names_do_not_transfer_rename_authority_or_permit_duplicate_identity_creation()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync(named: false);
        var service = WindowsSqliteSessionWorkspaceTests.Service(fixture, new());
        var first = await service.CreateAsync(new("Same"), RequestOrigin.LocalUi, fixture.Token);
        var second = await service.CreateAsync(new("Same"), RequestOrigin.LocalUi, fixture.Token);
        await service.RenameAsync(first.Authority.SessionId, first.Authority.Generation, 1, new("Changed"),
            RequestOrigin.LocalUi, fixture.Token);
        var rows = (await fixture.Store.ReadMetadataPageAsync(null, 25, fixture.Token)).Records;
        rows.Single(row => row.Authority.SessionId == second.Authority.SessionId).Should().Be(second);
        var request = InteractionStorageFixture.NewRequest(first.Authority.SessionId);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await fixture.Store.RecordControlIntentAsync(request, fixture.Token);
        var duplicate = () => fixture.Store.CreateNamedSessionAsync(request, new("Same"), () => true, fixture.Token).AsTask();
        await duplicate.Should().ThrowAsync<InvalidOperationException>();
        var negativeRevision = () => fixture.Store.RenameSessionAsync(request, first.Authority.Generation, -1,
            new("Same"), () => true, fixture.Token).AsTask();
        await negativeRevision.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [WindowsFact]
    public async Task Rolling_metadata_back_to_an_older_valid_audit_commit_is_detected()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync(named: false);
        var service = WindowsSqliteSessionWorkspaceTests.Service(fixture, new());
        await service.RenameAsync(fixture.Request.SessionId, new(1), 0, new("First"), RequestOrigin.LocalUi, fixture.Token);
        var firstSequence = fixture.Count("security_audit_events");
        await service.RenameAsync(fixture.Request.SessionId, new(1), 1, new("Second"), RequestOrigin.LocalUi, fixture.Token);
        fixture.Mutate(FormattableString.Invariant($"UPDATE session_metadata SET name='First',revision=1,audit_sequence={firstSequence};"));
        fixture.Reopen();
        var read = () => fixture.Store.ReadMetadataPageAsync(null, 25, fixture.Token).AsTask();
        await read.Should().ThrowAsync<InvalidDataException>().WithMessage("*Committed session metadata is missing*");
    }

    [WindowsFact]
    public async Task Invalid_v1_authority_is_not_migrated_or_reinterpreted_as_unnamed()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync(named: false);
        fixture.Mutate("DROP TABLE session_metadata; PRAGMA user_version=1; UPDATE authority_head SET sequence=0;");
        fixture.Reopen();
        var initialize = () => fixture.Store.InitializeAsync(fixture.Token).AsTask();
        await initialize.Should().ThrowAsync<InvalidDataException>();
        using var connection = fixture.OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        ((long)command.ExecuteScalar()!).Should().Be(1);
        command.CommandText = "SELECT count(*) FROM sqlite_schema WHERE name='session_metadata';";
        ((long)command.ExecuteScalar()!).Should().Be(0);
    }

    [WindowsFact]
    public async Task Cancelled_migration_keeps_v1_schema_and_all_authority_for_a_later_valid_reopen()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync(named: false);
        var audits = fixture.Count("security_audit_events");
        fixture.StageLegacy(1);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(fixture.Token);
        var checkpoint = new InteractionTransactionCheckpoint { Commit = (_, _) => cancelled.Cancel() };
        fixture.Reopen(checkpoint);
        var initialize = () => fixture.Store.InitializeAsync(cancelled.Token).AsTask();
        await initialize.Should().ThrowAsync<OperationCanceledException>();
        using (var connection = fixture.OpenRaw())
        {
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version;";
            ((long)command.ExecuteScalar()!).Should().Be(1);
            command.CommandText = "SELECT count(*) FROM sqlite_schema WHERE name='session_metadata';";
            ((long)command.ExecuteScalar()!).Should().Be(0);
        }
        fixture.Reopen();
        await fixture.Store.InitializeAsync(fixture.Token);
        fixture.Count("security_audit_events").Should().Be(audits);
        (await fixture.Store.ReadMetadataPageAsync(null, 25, fixture.Token)).Records.Single().Metadata.Should().BeNull();
    }

    [WindowsFact]
    public async Task Scoped_authority_pending_questions_and_uncertain_work_are_not_changed_by_rename()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync(named: false);
        var grant = await fixture.GrantAsync("session");
        var pending = await fixture.RunAsync(() => fixture.Questions.CreateAsync(fixture.Request,
            new("Still pending", QuestionKind.Text, [], maximumTextLength: 32), fixture.Time.Now.AddMinutes(5), fixture.Token));
        await WindowsSqliteSessionWorkspaceTests.FinishAsync(fixture, HostTaskState.Unknown);
        var service = WindowsSqliteSessionWorkspaceTests.Service(fixture, new());
        await service.RenameAsync(fixture.Request.SessionId, new(1), 0, new("Only a label"), RequestOrigin.LocalUi, fixture.Token);
        (await fixture.Store.ReadGrantsAsync(fixture.Token)).Should().ContainSingle().Which.Should().Be(grant);
        (await fixture.Store.ReadQuestionsAsync(fixture.Request.SessionId, fixture.Token)).Single(question => question.Key.Equals(pending.Question!.Key))
            .Status.Should().Be(QuestionStatus.Pending);
        (await fixture.Tasks.ReadTaskAsync(fixture.Request.TaskId, fixture.Token))!.State.Should().Be(HostTaskState.Unknown);
        var done = () => service.ChangeLifecycleAsync(fixture.Request.SessionId, new(1), false, RequestOrigin.LocalUi, fixture.Token);
        await done.Should().ThrowAsync<InvalidOperationException>().WithMessage("*blocked*");
    }

    [WindowsFact]
    public async Task Stale_competing_renames_have_one_durable_revision_and_names_never_enter_activity_tags()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync(named: false);
        var service = WindowsSqliteSessionWorkspaceTests.Service(fixture, new());
        var stopped = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity => { lock (stopped) { stopped.Add(activity); } },
        };
        ActivitySource.AddActivityListener(listener);
        async Task<bool> RenameAsync(string name)
        {
            try
            {
                await service.RenameAsync(fixture.Request.SessionId, new(1), 0, new(name), RequestOrigin.LocalUi, fixture.Token);
                return true;
            }
            catch (InvalidOperationException) { return false; }
        }
        var outcomes = await Task.WhenAll(RenameAsync("Private first"), RenameAsync("Private second"));
        outcomes.Count(success => success).Should().Be(1);
        fixture.Reopen();
        (await fixture.Store.ReadMetadataPageAsync(null, 25, fixture.Token)).Records.Single().Metadata!.Revision.Value.Should().Be(1);
        Activity[] completed;
        lock (stopped) { completed = [.. stopped]; }
        completed.Should().NotBeEmpty();
        completed.SelectMany(activity => activity.Tags).Should().NotContain(tag =>
            tag.Value != null && tag.Value.Contains("Private", StringComparison.Ordinal));
        completed.Select(activity => activity.OperationName).Should().NotContain(name => name.Contains("Private", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("create", "audit")]
    [InlineData("rename", "audit")]
    [InlineData("create", "privacy")]
    [InlineData("rename", "privacy")]
    [InlineData("create", "call-revision")]
    [InlineData("rename", "call-revision")]
    [InlineData("create", "cancel")]
    [InlineData("rename", "cancel")]
    public async Task Audit_gate_races_and_cancellation_roll_back_metadata_and_authority_together(string operation, string failure)
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync(named: false);
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var checkpoint = new InteractionTransactionCheckpoint();
        fixture.Reopen(checkpoint);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(fixture.Token);
        if (failure is "audit") { checkpoint.Audit = (_, _) => throw new IOException("required audit failed"); }
        else
        {
            checkpoint.Commit = (_, _) =>
            {
                if (failure is "privacy") { access.CanControl = false; }
                else if (failure is "call-revision") { access.ControlRevision++; }
                else { cancellation.Cancel(); }
            };
        }
        var service = WindowsSqliteSessionWorkspaceTests.Service(fixture, access);
        var audits = fixture.Count("security_audit_events");
        var act = () => operation is "create"
            ? service.CreateAsync(new("Sensitive name"), RequestOrigin.LocalUi, cancellation.Token)
            : service.RenameAsync(fixture.Request.SessionId, new(1), 0, new("Sensitive name"), RequestOrigin.LocalUi, cancellation.Token);
        await act.Should().ThrowAsync<Exception>();
        fixture.Count("security_audit_events").Should().Be(audits);
        fixture.Count("work_sessions").Should().Be(1);
        fixture.Count("session_metadata").Should().Be(0);
        (await fixture.Store.ReadSessionAsync(fixture.Request.SessionId, fixture.Token))!.Generation.Value.Should().Be(1);
    }

    [WindowsFact]
    public async Task Native_create_and_exact_selected_rename_clear_name_content_on_privacy_and_do_not_dispatch_work()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync(named: false);
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var sink = new WindowsSqliteEvidenceSink(fixture.Paths);
        sink.Initialize();
        var evidence = new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, fixture.Time,
            NullLogger<DurableEvidenceQuery>.Instance);
        var model = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(fixture, access),
            evidence, access, NullLogger<SessionsViewModel>.Instance);
        model.NameDraft = "Native name";
        model.CanCreate.Should().BeTrue();
        model.CanRename.Should().BeFalse();
        await model.CreateAsync();
        model.Status.Should().BeEmpty();
        model.Detail.Should().Contain("| Active").And.Contain("Native name");
        fixture.Count("work_sessions").Should().Be(2);
        await model.RefreshAsync();
        var target = model.Sessions.Single(row => row.Metadata is not null);
        var before = fixture.Count("security_audit_events");
        await model.SelectAsync(target);
        model.NameDraft.Should().Be("Native name");
        fixture.Count("security_audit_events").Should().Be(before);
        model.NameDraft = "Renamed native";
        await model.RenameAsync();
        model.Detail.Should().Contain("Renamed native").And.Contain("generation 1");
        await model.RenameAsync();
        model.Detail.Should().Contain("Metadata revision: 3");
        model.NameDraft = "a\nb";
        await model.RenameAsync();
        model.Status.Should().Be("Sessions could not be read. The cause is unknown. No current list is confirmed. Refresh the session list before choosing another operation.")
            .And.NotContain("single-line");
        model.NameDraft.Should().BeEmpty();
        model.Sessions.Should().BeEmpty();
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == target.Authority.SessionId));
        access.CanInspect = false;
        await model.RefreshAsync();
        model.NameDraft.Should().BeEmpty();
        model.Detail.Should().BeEmpty();
        model.Close();
    }
}
