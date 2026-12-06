using System.Collections.Immutable;
using System.Text;

using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Screen;
using Kora.Core.Storage;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed class WindowsSqliteSessionScreenshotTests
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Fact]
    public async Task RunningTurnScreenshotsSurviveRestartInCaptureOrderWithExactContentAndNoActivityRenewal()
    {
        using var f = await Initialize();
        var turn = await BeginTurn(f, f.Request.SessionId);
        var first = await Retain(f, turn.Request, Image("first-a"), Image("first-b"));
        f.Time.Now = f.Time.Now.AddSeconds(5);
        var second = await Retain(f, turn.Request, Image("second"));
        await CompleteTurn(f, turn);
        var retention = await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token);
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);

        first.Select(item => item.Index).Should().Equal(0, 1);
        second.Single().Index.Should().Be(2, "one turn's captures share its bounded image positions");
        var listed = await f.Store.ListAsync(f.Request.SessionId, f.Token);
        listed.Should().Equal([.. first, .. second]);
        listed.Should().OnlyContain(item => item.Request == turn.Request.RequestId && item.Session == f.Request.SessionId
            && item.CapturedAt.Offset == TimeSpan.Zero);
        var read = await f.Store.ReadAsync(f.Request.SessionId, second[0].Id, f.Token);
        read!.Summary.Should().Be(second[0]);
        read.Png.Should().Equal(Image("second").Png);
        (await f.Store.ReadAsync(f.Request.SessionId, Guid.NewGuid(), f.Token)).Should().BeNull();
        (await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token)).Should().Be(retention);
    }

    [Fact]
    public async Task AnotherSessionCannotListOrReadScreenshotsByExactIdentity()
    {
        using var f = await Initialize();
        var owner = f.Request.SessionId;
        var turn = await BeginTurn(f, owner);
        var retained = await Retain(f, turn.Request, Image("private"));
        f.Request = InteractionStorageFixture.NewRequest();
        await f.AdmitAsync(newSession: true);
        await WindowsSqliteConversationTests.FinishInitial(f);

        (await f.Store.ListAsync(f.Request.SessionId, f.Token)).Should().BeEmpty();
        (await f.Store.ReadAsync(f.Request.SessionId, retained[0].Id, f.Token)).Should().BeNull();
        (await f.Store.ListAsync(owner, f.Token)).Should().Equal(retained);
    }

    [Theory]
    [InlineData("no-context")]
    [InlineData("wrong-context")]
    [InlineData("stopped-context")]
    [InlineData("completed-turn")]
    [InlineData("pre-dispatch")]
    [InlineData("cross-session")]
    [InlineData("commit-cancelled")]
    public async Task OnlyTheExactRunningTurnOfAnActiveSessionRetainsScreenshots(string fault)
    {
        using var f = await Initialize();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(f.Token);
        var checkpoint = new InteractionTransactionCheckpoint();
        f.Reopen(checkpoint);
        await f.Store.InitializeAsync(f.Token);
        var turn = await BeginTurn(f, f.Request.SessionId, dispatch: fault is not "pre-dispatch");
        var request = turn.Request;
        if (fault is "completed-turn") { await CompleteTurn(f, turn); }
        if (fault is "commit-cancelled") { checkpoint.Commit = (_, _) => cancellation.Cancel(); }
        var target = fault is "cross-session"
            ? new HostRequest(request.RequestId, new(Guid.NewGuid()), request.TaskId, request.Origin) : request;
        using var host = fault is "no-context" ? null : HostActivity.BeginRoot(
            fault is "wrong-context" ? HostRequest.Create(RequestOrigin.LocalUi) : target,
            HostActivityLayer.Application, HostOperation.Storage);
        if (fault is "stopped-context") { host!.Activity!.Stop(); }

        var retain = () => f.Store.RetainAsync(target, [Image("refused")], f.Time.Now, cancellation.Token);

        await retain.Should().ThrowAsync<Exception>();
        f.Count("session_screenshots").Should().Be(0);
        Encoding.UTF8.GetString(File.ReadAllBytes(f.DatabasePath)).Should().NotContain("refused");
    }

    [Fact]
    public async Task RequestAndSessionBoundsRejectWholeCapturesWithoutEviction()
    {
        using var f = await Initialize();
        var session = f.Request.SessionId;
        var empty = () => f.Store.RetainAsync(f.Request, [], f.Time.Now, f.Token);
        await empty.Should().ThrowAsync<ArgumentException>();
        var oversized = () => f.Store.RetainAsync(f.Request, [.. Enumerable.Range(0, 9).Select(i => Image("over" + i))],
            f.Time.Now, f.Token);
        await oversized.Should().ThrowAsync<ArgumentException>();

        var turn = await BeginTurn(f, session);
        await Retain(f, turn.Request, [.. Enumerable.Range(0, 5).Select(i => Image("turn" + i))]);
        var overTurn = () => Retain(f, turn.Request, [.. Enumerable.Range(0, 4).Select(i => Image("late" + i))]);
        await overTurn.Should().ThrowAsync<InvalidOperationException>();
        f.Count("session_screenshots").Should().Be(5, "a rejected capture retains none of its images");
        await Retain(f, turn.Request, [.. Enumerable.Range(0, 3).Select(i => Image("fill" + i))]);
        await CompleteTurn(f, turn);
        for (var capture = 1; capture < WindowsSqliteHostInteractionStore.MaximumScreenshotsPerSession / 8; capture++)
        {
            var next = await BeginTurn(f, session);
            await Retain(f, next.Request, [.. Enumerable.Range(0, 8).Select(i => Image($"c{capture}-{i}"))]);
            await CompleteTurn(f, next);
        }
        var full = await BeginTurn(f, session);
        var overSession = () => Retain(f, full.Request, Image("beyond-session"));
        await overSession.Should().ThrowAsync<InvalidOperationException>();

        var listed = await f.Store.ListAsync(session, f.Token);
        listed.Should().HaveCount(WindowsSqliteHostInteractionStore.MaximumScreenshotsPerSession);
        listed.Select(item => item.Label).Should().Contain("Screen turn0").And.NotContain("Screen beyond-session");
    }

    [Theory]
    [InlineData("UPDATE session_screenshots SET png=CAST(png||x'00' AS BLOB);", true)]
    [InlineData("UPDATE session_screenshots SET png=CAST('not-a-png-signature' AS BLOB);", true)]
    [InlineData("UPDATE session_screenshots SET generation=generation+1;", false)]
    [InlineData("UPDATE session_screenshots SET audit_sequence=audit_sequence+1;", false)]
    [InlineData("UPDATE session_screenshots SET image_index=3;", false)]
    [InlineData("UPDATE session_screenshots SET session_id=(SELECT session_id FROM work_sessions WHERE session_id<>session_screenshots.session_id LIMIT 1);", false)]
    [InlineData("UPDATE session_screenshots SET request_id='11111111-1111-1111-1111-111111111111';", false)]
    public async Task CorruptContentOrCrossBoundMetadataFailsExplicitly(string mutation, bool contentOnly)
    {
        using var f = await Initialize();
        var turn = await BeginTurn(f, f.Request.SessionId);
        var retained = await Retain(f, turn.Request, Image("digest-target"));
        await CompleteTurn(f, turn);
        var session = f.Request.SessionId;
        f.Request = InteractionStorageFixture.NewRequest();
        await f.AdmitAsync(newSession: true);
        f.Mutate(mutation);
        f.Reopen();

        if (contentOnly)
        {
            await f.Store.InitializeAsync(f.Token);
            (await f.Store.ListAsync(session, f.Token)).Should().ContainSingle();
            await f.Store.Invoking(store => store.ReadAsync(session, retained[0].Id, f.Token))
                .Should().ThrowAsync<InvalidDataException>();
        }
        else
        {
            await f.Store.Invoking(store => store.InitializeAsync(f.Token).AsTask()).Should().ThrowAsync<InvalidDataException>();
            await f.Store.Invoking(store => store.ListAsync(session, f.Token)).Should().ThrowAsync<InvalidDataException>();
        }
    }

    [Theory]
    [InlineData("disposition")]
    [InlineData("retention")]
    public async Task SessionRemovalInventoriesAndPurgesScreenshotsWhileRetainingOtherSessions(string path)
    {
        using var f = await Initialize();
        var target = f.Request.SessionId;
        var turn = await BeginTurn(f, target);
        await Retain(f, turn.Request, Image("REMOVED_SCREENSHOT_7F3A1"), Image("REMOVED_SCREENSHOT_7F3A2"));
        await CompleteTurn(f, turn);
        f.Time.Now = (await f.Store.ReadRetentionAsync(target, f.Token)).DeleteDue;
        f.Request = InteractionStorageFixture.NewRequest();
        await f.AdmitAsync(newSession: true);
        await WindowsSqliteConversationTests.FinishInitial(f);
        var other = await BeginTurn(f, f.Request.SessionId);
        var kept = await Retain(f, other.Request, Image("kept"));
        await CompleteTurn(f, other);
        if (path is "disposition")
        {
            var preview = await f.Store.PreviewDispositionAsync(target, new(1), (await f.Store.ReadMetadataAsync(target, f.Token)).Metadata?.Revision.Value ?? 0, f.Token);
            preview.Screenshots.Should().Be(2);
            SessionDispositionPreview.Scope.Should().Contain("screenshots");
            var control = WindowsSqliteConversationTests.Fresh(target);
            using var root = HostActivity.BeginRoot(control, HostActivityLayer.Application, HostOperation.Request);
            await f.Store.RecordControlIntentAsync(control, f.Token);
            await f.Store.DisposeSessionAsync(control, preview, static () => true, f.Token);
        }
        else
        {
            using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
                HostActivityLayer.Application, HostOperation.Retention);
            (await f.Store.ApplyRetentionAsync(static () => true, static (_, _) => ValueTask.CompletedTask, f.Token))
                .Deleted.Should().Be(1);
        }
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);

        await f.Store.Invoking(store => store.ListAsync(target, f.Token)).Should().ThrowAsync<InvalidOperationException>();
        (await f.Store.ListAsync(f.Request.SessionId, f.Token)).Should().Equal(kept);
        f.Count("session_screenshots").Should().Be(1);
        Encoding.UTF8.GetString(File.ReadAllBytes(f.DatabasePath)).Should().NotContain("REMOVED_SCREENSHOT_7F3A");
        new FileInfo(f.DatabasePath + "-journal").Length.Should().Be(0);
    }

    [Fact]
    public async Task Version18MigratesWithoutFabricatedScreenshotsAndAcceptsNewRetention()
    {
        using var f = await Initialize();
        var audits = WindowsSqliteConversationTests.AuditText(f);
        f.DropEmptyScreenshotSchemaForLegacy();
        f.Mutate("PRAGMA user_version=18;");
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);

        (await f.Store.ListAsync(f.Request.SessionId, f.Token)).Should().BeEmpty();
        WindowsSqliteConversationTests.AuditText(f).Should().Be(audits);
        var turn = await BeginTurn(f, f.Request.SessionId);
        (await Retain(f, turn.Request, Image("migrated"))).Should().ContainSingle();
        using var migrated = f.OpenRaw();
        using var schema = migrated.CreateCommand();
        schema.CommandText = "PRAGMA user_version;";
        schema.ExecuteScalar().Should().Be((long)HostInteractionSchema.Version);
    }

    private static async Task<InteractionStorageFixture> Initialize()
    {
        var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        return f;
    }

    private static async Task<(HostRequest Request, ModelTurnProvenance Turn)> BeginTurn(InteractionStorageFixture f,
        HostId<SessionIdentity> session, bool dispatch = true)
    {
        var request = WindowsSqliteConversationTests.Fresh(session);
        var turn = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.RetainConversationMessageAsync(request, new(1), 1, "capture my screen", static () => true, f.Token);
        if (dispatch) { await f.Store.BeginConversationExecutionAsync(request, turn, 1, static () => true, f.Token); }
        return (request, turn);
    }

    private static async Task CompleteTurn(InteractionStorageFixture f, (HostRequest Request, ModelTurnProvenance Turn) turn)
    {
        using var root = HostActivity.BeginRoot(turn.Request, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.CompleteConversationExecutionAsync(turn.Request,
            new(ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome, turn.Turn, new("described", null)),
            static () => true, f.Token);
    }

    private static async Task<IReadOnlyList<RetainedScreenshotSummary>> Retain(InteractionStorageFixture f, HostRequest request,
        params CapturedScreenImage[] images)
    {
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Storage);
        return await f.Store.RetainAsync(request, images, f.Time.Now, f.Token);
    }

    private static CapturedScreenImage Image(string marker) =>
        new("Screen " + marker, 64, 32, ImmutableArray.Create([.. PngSignature, .. Encoding.UTF8.GetBytes(marker)]));
}
