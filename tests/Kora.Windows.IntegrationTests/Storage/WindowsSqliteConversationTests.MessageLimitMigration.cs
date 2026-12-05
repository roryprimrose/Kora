using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Tools;
using Kora.Windows.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed partial class WindowsSqliteConversationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VersionTwentyTwoMigrationKeepsEveryStoredMessageByteExactAndThenHoldsTheLargestAnswer(bool interrupted)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await FinishInitial(f);
        await Submit(f, f.Request.SessionId, "An unavailable original request");
        var cited = await CompleteAnswer(f, "A short answer with its sources.");
        cited.Message.ResourceLineage.Should().NotBeNull();
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var reviews = await f.Store.ReadAnswerReviewsAsync(target, ConversationAnswerReviewFilter.NotMarkedReviewed, null, 1, f.Token);
        var control = Fresh(f.Request.SessionId);
        using (HostActivity.BeginRoot(control, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RecordControlIntentAsync(control, f.Token);
            await f.Store.SetAnswerReviewedAsync(control, reviews, reviews.Rows[0], true, static () => true, f.Token);
        }
        var reviewRows = ReadRows(f, "SELECT rowid,* FROM conversation_answer_reviews ORDER BY rowid;");
        reviewRows.Should().ContainSingle("the answer review references a stored message");
        var rows = ReadMessageRows(f);
        var audits = AuditText(f);
        f.RestoreLegacyConversationMessageSchema();
        f.Mutate("PRAGMA user_version=22;");
        ReadMessageRows(f).Should().Equal(rows, "the fixture's version 22 table keeps every row");
        MessageTableSql(f).Should().Contain("BETWEEN 1 AND 32768");

        if (interrupted)
        {
            f.Reopen(new InteractionTransactionCheckpoint { Commit = (_, _) => throw new IOException("migration interrupted") });
            await FluentActions.Awaiting(() => f.Store.InitializeAsync(f.Token).AsTask()).Should().ThrowAsync<IOException>();
            UserVersion(f).Should().Be(22L);
            ReadMessageRows(f).Should().Equal(rows);
            MessageTableSql(f).Should().Contain("BETWEEN 1 AND 32768");
        }
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);

        UserVersion(f).Should().Be(HostInteractionSchema.Version).And.Be(23L);
        MessageTableSql(f).Should().Contain("BETWEEN 1 AND " + ConversationMessage.MaximumStorageUtf8Bytes);
        ReadMessageRows(f).Should().Equal(rows, "row identity, revisions and payload bytes are copied exactly");
        ReadRows(f, "SELECT rowid,* FROM conversation_answer_reviews ORDER BY rowid;").Should().Equal(reviewRows);
        ReadRows(f, "PRAGMA foreign_key_check;").Should().BeEmpty();
        AuditText(f).Should().Be(audits);
        var migrated = await f.Store.ReadConversationMessageAsync(f.Request.SessionId, cited.Message.Request.RequestId, f.Token);
        System.Text.Json.JsonSerializer.Serialize(migrated).Should().Be(System.Text.Json.JsonSerializer.Serialize(cited.Message));
        migrated.ResourceLineage.Should().Be(cited.Message.ResourceLineage);

        // Heavily escaped text: every '<' is six stored bytes, filling the largest reply size once serialized.
        var escaped = new string('<', 10_000) + new string('a', 5_000);
        var ascii = new string('a', ModelReplySizes.MaximumOutputUtf8Bytes - 66);
        foreach (var answer in new[] { escaped, ascii })
        {
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new LocalModelResponse(answer, null)).Length
                .Should().BeLessThanOrEqualTo(ModelReplySizes.MaximumOutputUtf8Bytes);
            var stored = await CompleteAnswer(f, answer);
            f.Reopen();
            await f.Store.InitializeAsync(f.Token);
            var read = await f.Store.ReadConversationMessageAsync(f.Request.SessionId, stored.Message.Request.RequestId, f.Token);
            read.AssistantResponse!.Body.Should().Be(answer);
            var page = await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, ConversationText.MaximumPageRecords, f.Token);
            page.Messages.Should().Contain(message => message.Request == stored.Message.Request);
            page.Next.Should().BeNull("every stored message fits a page");
        }
    }

    [Theory]
    [InlineData("newer")]
    [InlineData("unmigrated-shape")]
    [InlineData("malformed-row")]
    public async Task VersionTwentyTwoMigrationRefusesANewerMalformedOrMismatchedStoreWithoutChangingIt(string fault)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await FinishInitial(f);
        await Submit(f, f.Request.SessionId, "An unavailable original request");
        switch (fault)
        {
            case "newer":
                f.Mutate("PRAGMA user_version=" + (HostInteractionSchema.Version + 1) + ";");
                break;
            case "unmigrated-shape":
                // Version 22 with the widened table: the step's exact previous schema doesn't match.
                f.Mutate("PRAGMA user_version=22;");
                break;
            default:
                f.RestoreLegacyConversationMessageSchema();
                f.Mutate("UPDATE conversation_messages SET payload='{}' WHERE sequence=1; PRAGMA user_version=22;");
                break;
        }
        var rows = ReadMessageRows(f);
        var version = UserVersion(f);
        f.Reopen();

        await FluentActions.Awaiting(() => f.Store.InitializeAsync(f.Token).AsTask()).Should().ThrowAsync<InvalidDataException>();

        UserVersion(f).Should().Be(version);
        ReadMessageRows(f).Should().Equal(rows);
    }

    private static async Task<ConversationSubmissionReceipt> CompleteAnswer(InteractionStorageFixture f, string answer)
    {
        var request = Fresh(f.Request.SessionId);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request,
            ModelProviderSelection.OllamaCandidate with { Provider = ModelProviderIdentity.Claude });
        var lineage = new ConversationResourceLineage(1, provenance,
            [new(SessionMetadataTool.Id, new(Guid.NewGuid()), new string('b', 64))]);
        var result = new ModelTurnResult(ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome, provenance,
            new(answer, null)) { ResourceLineage = lineage };
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var metadata = (await f.Store.ReadMetadataAsync(request.SessionId, f.Token)).Metadata?.Revision.Value ?? 0;
        await f.Store.RetainConversationMessageAsync(request, new(1), metadata, "Write it all out.", static () => true, f.Token);
        await f.Store.BeginConversationExecutionAsync(request, provenance, metadata, static () => true, f.Token);
        return await f.Store.CompleteConversationExecutionAsync(request, result, static () => true, f.Token);
    }

    internal static RetainedLocalObservations CellFiller() => new(1, [RetainedLocalObservation.Capture(
        ReadOnlyCapabilityCatalog.Version, "{}", new(CapabilityOutcome.Succeeded, "observed",
            Version: new("1.0", new string('c', 3900))), DateTimeOffset.UnixEpoch)]);

    private static List<string> ReadMessageRows(InteractionStorageFixture f) => ReadRows(f, """
        SELECT rowid,request_id,session_id,sequence,revision,hex(CAST(payload AS BLOB)),audit_sequence
        FROM conversation_messages ORDER BY rowid;
        """);

    private static List<string> ReadRows(InteractionStorageFixture f, string sql)
    {
        using var connection = f.OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
        {
            rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount)
                .Select(index => Convert.ToString(reader.GetValue(index), System.Globalization.CultureInfo.InvariantCulture))));
        }
        return rows;
    }

    private static string MessageTableSql(InteractionStorageFixture f)
    {
        using var connection = f.OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT sql FROM sqlite_schema WHERE name='conversation_messages';";
        return (string)command.ExecuteScalar()!;
    }

    private static long UserVersion(InteractionStorageFixture f)
    {
        using var connection = f.OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        return (long)command.ExecuteScalar()!;
    }
}
