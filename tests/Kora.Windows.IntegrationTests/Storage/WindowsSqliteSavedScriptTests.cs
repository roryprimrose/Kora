using AwesomeAssertions;

using Kora.Application.Interaction;
using Kora.Application.Scripts;
using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Scripts;
using Kora.Windows.IntegrationTests.Audio;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed class WindowsSqliteSavedScriptTests
{
    private const string Source = "  Write-Output 'private-review-\u2603'\r\n";
    private const string Purpose = "Show a symbol.";

    [Theory]
    [InlineData("never")]
    [InlineData("perpetual")]
    public async Task Persistent_choice_survives_restart_and_chat_deletion_until_its_own_removal(string choice)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = (await DecideAsync(f, choice)).Grant!;
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        var original = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        var script = await f.Store.ReadSavedScriptAsync(original, null, static () => true, f.Token);
        script.Should().Be(new SavedScriptInspection(Source, "model-a", Purpose, "Claude"));
        (await f.Store.ReadSavedScriptAsync(original, null, static () => false, f.Token)).Should().BeNull();
        var checks = 0;
        (await f.Store.ReadSavedScriptAsync(original, null, () => ++checks < 3, f.Token)).Should().BeNull();
        (await f.Store.InspectExactGrantAsync(grant.Id, f.Token)).Should().Be(original);
        using (var connection = f.OpenRaw())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT instr(ciphertext, CAST('private-review' AS BLOB)) FROM saved_scripts
                UNION ALL SELECT instr(payload,'private-review') FROM perpetual_grants
                UNION ALL SELECT instr(envelope,'private-review') FROM security_audit_events;
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read()) { reader.GetInt64(0).Should().Be(0); }
        }
        await DeleteChatAsync(f);
        (await f.Store.ReadSavedScriptAsync(original, null, static () => true, f.Token)).Should().BeNull();
        var current = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        current.OriginSessionRemoved.Should().BeTrue();
        (await f.Store.ReadSavedScriptAsync(current, null, static () => true, f.Token)).Should().Be(script);
        await using var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
        (await control.RevokeAsync(current, static () => true, f.Token)).Outcome.Should().Be(HostInteractionOutcome.Revoked);
        f.Count("saved_scripts").Should().Be(0);
        (await f.Store.ReadSavedScriptAsync(current, null, static () => true, f.Token)).Should().BeNull();
    }

    [WindowsFact]
    public async Task Session_snapshot_requires_its_active_chat_and_ends_with_it()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = (await DecideAsync(f, "session")).Grant!;
        var exact = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        (await f.Store.ReadSavedScriptAsync(exact, null, static () => true, f.Token)).Should().BeNull();
        (await f.Store.ReadSavedScriptAsync(exact, f.Request.SessionId, static () => true, f.Token))!.ScriptText.Should().Be(Source);
        await f.RunAsync(() => f.Store.SetSessionLifecycleAsync(f.Request, new(1), false, false, f.Token));
        f.Count("saved_scripts").Should().Be(0);
        (await f.Store.ReadSavedScriptAsync(exact, f.Request.SessionId, static () => true, f.Token)).Should().BeNull();
    }

    [WindowsFact]
    public async Task Deleting_an_active_chat_removes_its_session_snapshot()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await DecideAsync(f, "session");
        f.Count("saved_scripts").Should().Be(1);
        await DeleteChatAsync(f);
        f.Count("saved_scripts").Should().Be(0);
    }

    [Theory]
    [InlineData("once")]
    [InlineData("cancel")]
    public async Task One_time_and_cancelled_answers_do_not_retain_a_script(string choice)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var result = await DecideAsync(f, choice);
        result.Outcome.Should().Be(choice is "cancel" ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Approved);
        f.Count("saved_scripts").Should().Be(0);
    }

    [WindowsFact]
    public async Task Failed_commit_rolls_back_script_grant_and_answer()
    {
        using var f = new InteractionStorageFixture();
        var checkpoint = new InteractionTransactionCheckpoint();
        f.Reopen(checkpoint);
        await f.InitializeAsync();
        var save = () => DecideAsync(f, "perpetual", () => checkpoint.Commit = (connection, transaction) =>
        {
            using var query = connection.CreateCommand();
            query.Transaction = transaction;
            query.CommandText = "SELECT count(*) FROM saved_scripts;";
            query.ExecuteScalar().Should().Be(1L);
            throw new IOException("Interrupted before commit.");
        });
        await save.Should().ThrowAsync<IOException>();
        f.Count("saved_scripts").Should().Be(0);
        f.Count("perpetual_grants").Should().Be(0);
    }

    [WindowsFact]
    public async Task Legacy_migration_keeps_choices_without_reconstructing_a_script()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = (await DecideAsync(f, "never")).Grant!;
        f.RestoreVersion27Schema();
        f.Mutate("DROP TABLE saved_scripts; PRAGMA user_version=26;");
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        var retained = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        retained.Grant.Should().Be(grant);
        f.Count("saved_scripts").Should().Be(0);
        (await f.Store.ReadSavedScriptAsync(retained, null, static () => true, f.Token)).Should().BeNull();
    }

    [WindowsFact]
    public async Task Corrupted_snapshot_is_not_disclosed_or_needed_for_removal()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var grant = (await DecideAsync(f, "perpetual")).Grant!;
        var current = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!;
        f.Mutate("UPDATE saved_scripts SET tag=zeroblob(16);");
        var read = () => f.Store.ReadSavedScriptAsync(current, null, static () => true, f.Token).AsTask();
        await read.Should().ThrowAsync<InvalidDataException>();
        await using var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
        (await control.RevokeAsync(current, static () => true, f.Token)).Outcome.Should().Be(HostInteractionOutcome.Revoked);
        f.Count("saved_scripts").Should().Be(0);
    }

    private static async Task<HostInteractionDecision> DecideAsync(InteractionStorageFixture f, string choice,
        Action? beforeAnswer = null)
    {
        var identity = ScriptIdentity.ForModelText("Claude", Source, Purpose, "model-a");
        var review = ScriptPermissionReview.ForScript(f.Request, identity, new(identity.Name, Source, TimeSpan.FromMinutes(1)),
            new([], []));
        f.Proposal = review.Proposal;
        await f.PublishAsync();
        var presentation = await f.Authorization.PresentScriptAsync(review, async (live, admitted, token) =>
        {
            var asked = await f.RunAsync(() => f.Authorization.RequestScriptPermissionAsync(live, token));
            var question = asked.Question!;
            question.Spec.Text.Should().Contain("even after you delete the conversation").And.NotContain(Source);
            beforeAnswer?.Invoke();
            var decision = await f.RunAsync(() => choice switch
            {
                "cancel" => f.Questions.CancelAsync(question.Key, token),
                "session" => f.Authorization.ApproveAsync(question, new([choice]), RequestOrigin.ActivatedVoice, admitted, token),
                _ => f.Authorization.ApproveAsync(question.Key, new([choice]), RequestOrigin.LocalUi, token),
            });
            return new(question, decision);
        }, static () => true, f.Token);
        return presentation.Decision;
    }

    private static async Task DeleteChatAsync(InteractionStorageFixture f)
    {
        await WindowsSqliteSessionWorkspaceTests.FinishAsync(f, HostTaskState.Succeeded);
        var session = f.Request.SessionId;
        var metadata = (await f.Store.ReadMetadataAsync(session, f.Token)).Metadata;
        var disposition = await f.Store.PreviewDispositionAsync(session, new(1), metadata?.Revision.Value ?? 0, f.Token);
        f.Request = InteractionStorageFixture.NewRequest(session);
        await f.RunAsync(async () =>
        {
            await f.Store.RecordControlIntentAsync(f.Request, f.Token);
            await f.Store.DisposeSessionAsync(f.Request, disposition, static () => true, f.Token);
        });
    }
}
