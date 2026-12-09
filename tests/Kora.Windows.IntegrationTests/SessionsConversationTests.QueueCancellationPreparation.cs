using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(RequestOrigin.ActivatedVoice, true)]
    [InlineData(RequestOrigin.ActivatedVoice, false)]
    [InlineData(RequestOrigin.LocalUi, true)]
    [InlineData(RequestOrigin.ActivatedVoice, true, RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.LocalUi, true, RequestOrigin.ActivatedVoice)]
    public async Task PreparedCancellationKeepsItsChannelThroughNativeReviewAndDecision(
        RequestOrigin origin, bool confirm, RequestOrigin? answerChannel = null)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var h = new QueuePreparationHarness(f);
        await h.InitializeAsync();
        var original = h.Model.QueueRecords.ToArray();
        var prepared = await h.Workspace.PrepareQueueCancellationAsync(new(f.Request.SessionId.Value,
            [.. original.Select(entry => entry.Request.TaskId.Value)]), origin, () => true, f.Token);
        var roots = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity => { if (activity.ParentId is null) { roots.Add(activity); } },
        };
        ActivitySource.AddActivityListener(listener);
        (await h.Model.PrepareQueueCancellationAsync(prepared, () => true, f.Token)).Should().BeTrue();
        var channel = answerChannel ?? origin;
        var decision = h.Model.CaptureQueueCancellationDecision(channel)!;
        decision.SessionId.Should().Be(f.Request.SessionId);
        decision.ReviewOrigin.Should().Be(origin);
        decision.Readback.Should().Contain("Test conversation").And.Contain("2 waiting messages")
            .And.Contain("Nothing has been cancelled yet").And.Contain("dependents stay blocked");
        foreach (var entry in original)
        { decision.Readback.Should().NotContain(entry.Request.TaskId.Value.ToString("D")); }
        roots.Should().NotBeEmpty().And.OnlyContain(activity => Equals(activity.GetTagItem("kora.origin"), origin.ToString()));
        roots.Clear();
        (await decision.Execute(confirm, channel, () => true, f.Token)).Should().BeTrue(h.Model.Status);
        roots.Should().NotBeEmpty().And.OnlyContain(activity => Equals(activity.GetTagItem("kora.origin"), channel.ToString()));
        roots.Should().Contain(activity => activity.Links.Any());
        decision.IsCurrent().Should().BeFalse();
        var stored = await f.Store.ReadQueueAsync(f.Request.SessionId, f.Token);
        if (confirm)
        {
            stored.Entries.Should().BeEmpty();
            using var raw = f.OpenRaw();
            using var audit = raw.CreateCommand();
            audit.CommandText = "SELECT envelope FROM security_audit_events WHERE json_extract(envelope,'$.Audit.ActionId')='queue.cancel-selected';";
            var envelope = (string)audit.ExecuteScalar()!;
            using var json = System.Text.Json.JsonDocument.Parse(envelope);
            json.RootElement.GetProperty("Audit").GetProperty("Initiator").GetInt32()
                .Should().Be((int)(channel == RequestOrigin.ActivatedVoice
                    ? Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand : Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand));
            json.RootElement.GetProperty("QueueCancelReceipt").GetProperty("ReviewOrigin").GetInt32().Should().Be((int)origin);
        }
        else { stored.Entries.Should().Equal(original); }
        h.Action.Reads.Should().Be(0);
    }

    [Fact]
    public async Task ClickPreparedCancellationAcceptsVoiceWithoutReplacingTheNativeReview()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var h = new QueuePreparationHarness(f);
        await h.InitializeAsync();
        var original = h.Model.QueueRecords.ToArray();
        (await h.Model.PrepareQueueCancellationAsync(await h.PrepareAsync(original), () => true, f.Token)).Should().BeTrue();
        var native = h.Model.CaptureQueueCancellationDecision(RequestOrigin.LocalUi)!;
        var voice = h.Model.CaptureQueueCancellationDecision(RequestOrigin.ActivatedVoice);
        voice.Should().NotBeNull();
        voice!.ReviewId.Should().Be(native.ReviewId);
        h.Model.CanConfirmPendingCancellation.Should().BeTrue();
        native.IsCurrent().Should().BeTrue();
        (await f.Store.ReadQueueAsync(f.Request.SessionId, f.Token)).Entries.Should().Equal(original);
        (await voice.Execute(true, RequestOrigin.ActivatedVoice, () => true, f.Token)).Should().BeTrue();
        (await f.Store.ReadQueueAsync(f.Request.SessionId, f.Token)).Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task PreparationNavigatesExactActiveQueueFromDoneOnlyFilterWithoutLatestSelectionFallback()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var h = new QueuePreparationHarness(f);
        await h.InitializeAsync();
        var entries = h.Model.QueueRecords.ToArray();
        h.Model.SessionFilter = SessionListFilter.Done;
        h.Model.SelectedSessionRecord.Should().BeNull();
        var preparation = await h.PrepareAsync(entries);
        (await h.Model.PrepareQueueCancellationAsync(preparation, () => true, f.Token)).Should().BeTrue();
        h.Model.SessionFilter.Should().Be(SessionListFilter.All);
        h.Model.Sessions.Should().ContainSingle().Which.Authority.SessionId.Should().Be(f.Request.SessionId);
        h.Model.CanConfirmPendingCancellation.Should().BeTrue();
        h.Action.Reads.Should().Be(0);
    }

    [Fact]
    public async Task PreparationUsesSameNativeSelectorAndCompleteReviewWithoutChangingIndependentWorkSelection()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var h = new QueuePreparationHarness(f);
        await h.InitializeAsync();
        var model = h.Model;
        var original = model.QueueRecords.ToArray();
        model.SelectWorkRecord(model.WorkRecords.Single(row => row.TaskId == original[1].Request.TaskId.Value));
        var selectedWork = model.SelectedWorkRecord;
        model.NameDraft = "unrelated name draft";
        var prepared = await h.PrepareAsync([original[1], original[0]]);
        var tasks = f.Count("host_tasks");
        var audits = f.Count("security_audit_events");
        var source = model.CaptureQueueCancellationInputEligibility();
        (await model.PrepareQueueCancellationAsync(prepared, () => true, f.Token)).Should().BeTrue();
        source().Should().BeFalse("the explicit pending subset changed");
        model.SelectedWorkRecord.Should().BeSameAs(selectedWork);
        model.NameDraft.Should().Be("unrelated name draft");
        model.CanConfirmPendingCancellation.Should().BeTrue();
        model.PendingCancellationStatus.Should().Contain("subset: 2").And.Contain("prerequisite None")
            .And.Contain("queue revision").And.Contain("run ").And.Contain("paused False").And.Contain("held False");
        foreach (var entry in original)
        {
            model.PendingCancellationStatus.Should().Contain(entry.Request.TaskId.Value.ToString("D"))
                .And.Contain(Kora.Application.Presentation.LocalTimeDisplay.Format(entry.ExpiresAt));
        }
        model.PendingCancellationStatus.IndexOf(original[0].Request.TaskId.Value.ToString("D"), StringComparison.Ordinal)
            .Should().BeLessThan(model.PendingCancellationStatus.IndexOf(original[1].Request.TaskId.Value.ToString("D"), StringComparison.Ordinal));
        f.Count("host_tasks").Should().Be(tasks);
        f.Count("security_audit_events").Should().Be(audits);
        (await f.Store.ReadQueueAsync(f.Request.SessionId, f.Token)).Entries.Should().Equal(original);
        await model.DiscardPendingCancellationAsync();
        model.PendingCancellationStatus.Should().Contain("Selected 2");
        model.CanConfirmPendingCancellation.Should().BeFalse();
        await model.ReviewPendingCancellationAsync();
        model.CanConfirmPendingCancellation.Should().BeTrue("the existing native review remains reusable after discard");
        h.Action.Reads.Should().Be(0);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("save")]
    [InlineData("discard")]
    [InlineData("unconfirmed")]
    [InlineData("revoked")]
    [InlineData("control")]
    [InlineData("closed")]
    public async Task PreparationUsesOriginalDirtyComposerAdmissionAndNeverCommitsOrRetriesOnUncertainty(string choice)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var h = new QueuePreparationHarness(f);
        await h.InitializeAsync();
        var model = h.Model;
        await model.ReadConversationAsync();
        model.ComposerBody = "original private unsaved buffer";
        var original = model.QueueRecords.ToArray();
        var prepared = await h.PrepareAsync(original);
        var admitted = true;
        model.DecideComposerDraft = () =>
        {
            if (choice is "unconfirmed") { throw new IOException("unconfirmed original save"); }
            if (choice is "revoked") { admitted = false; }
            if (choice is "control") { h.Access.ControlRevision++; }
            if (choice is "closed") { model.Close(); }
            return Task.FromResult(choice is "discard" ? ComposerDraftDecision.Discard : ComposerDraftDecision.Cancel);
        };
        var tasks = f.Count("host_tasks");
        (await model.PrepareQueueCancellationAsync(prepared, () => admitted, f.Token)).Should().BeTrue();
        model.CanConfirmPendingCancellation.Should().BeTrue();
        if (choice is not "closed")
        { model.ComposerBody.Should().Be("original private unsaved buffer"); }
        (await f.Store.ReadQueueAsync(f.Request.SessionId, f.Token)).Entries.Should().Equal(original);
        (await f.Store.ReadConversationDraftAsync(f.Request.SessionId, f.Token)).Draft.Body
            .Should().BeNull();
        f.Count("host_tasks").Should().Be(tasks, "preparation preserves unsent input without saving");
        f.Count("conversation_messages").Should().Be(0);
        h.Action.Reads.Should().Be(0);
    }

    [Theory]
    [InlineData("queue")]
    [InlineData("pause")]
    [InlineData("task")]
    [InlineData("control")]
    [InlineData("admission")]
    [InlineData("token")]
    public async Task FrozenPreparationNeverSelectsRemainingOrLatestSourceAfterChange(string change)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var h = new QueuePreparationHarness(f);
        await h.InitializeAsync();
        var original = h.Model.QueueRecords.ToArray();
        var preparation = await h.PrepareAsync(original);
        var snapshot = preparation.Work.Queue;
        if (change is "queue")
        {
            await h.ChangeQueueAsync(SessionCommandOperation.QueueEnqueue);
        }
        if (change is "pause") { await h.ChangeQueueAsync(SessionCommandOperation.QueuePause); }
        if (change is "task")
        {
            h.Model.SelectQueueEntry(original[1]);
            await h.Model.CancelQueueEntryAsync();
        }
        if (change is "control") { h.Access.ControlRevision++; }
        using var cancel = new CancellationTokenSource();
        if (change is "token") { cancel.Cancel(); }
        var current = (await f.Store.ReadQueueAsync(f.Request.SessionId, f.Token)).Entries.ToArray();
        var count = f.Count("host_tasks");
        (await h.Model.PrepareQueueCancellationAsync(preparation, () => change is not "admission", cancel.Token)).Should().BeFalse();
        h.Model.CanConfirmPendingCancellation.Should().BeFalse();
        h.Model.Status.Should().ContainAny("isn't sure", "stopped");
        f.Count("host_tasks").Should().Be(count);
        (await f.Store.ReadQueueAsync(f.Request.SessionId, f.Token)).Entries.Should().Equal(current);
        snapshot.Entries.Should().Equal(original);
        h.Action.Reads.Should().Be(0);
    }

    [Fact]
    public async Task BufferAndNativeAdmissionAreExactLifetimesAndCannotConfirmAfterRevocation()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        await using var h = new QueuePreparationHarness(f);
        await h.InitializeAsync();
        var model = h.Model;
        var source = model.CaptureQueueCancellationInputEligibility();
        source().Should().BeTrue();
        model.ComposerBody = "edited";
        model.ComposerBody = "";
        source().Should().BeFalse("a changed-and-restored input is not the original lifetime");
        var native = true;
        var prepared = await h.PrepareAsync(model.QueueRecords);
        (await model.PrepareQueueCancellationAsync(prepared, () => native, f.Token)).Should().BeTrue();
        var before = f.Count("host_tasks");
        native = false;
        model.CanConfirmPendingCancellation.Should().BeFalse();
        await model.ConfirmPendingCancellationAsync();
        f.Count("host_tasks").Should().Be(before);
        model.QueueRecords.Should().BeEmpty("failed confirmation revokes uncertain local presentation, not storage");
        (await f.Store.ReadQueueAsync(f.Request.SessionId, f.Token)).Entries.Should().HaveCount(2);
        h.Action.Reads.Should().Be(0);
    }

    private sealed class QueuePreparationHarness : IAsyncDisposable
    {
        private readonly InteractionStorageFixture fixture;
        private readonly Composition conversation;
        private readonly SessionQueueService queue;
        internal WindowsSqliteSessionWorkspaceTests.Access Access => conversation.Access;
        internal PreparationVersionAction Action { get; } = new();
        internal SessionsViewModel Model { get; }
        internal SessionWorkspaceService Workspace { get; }
        internal QueuePreparationHarness(InteractionStorageFixture fixture)
        {
            this.fixture = fixture;
            conversation = new(fixture);
            queue = new(fixture.Store, fixture.Store, new(fixture.Tasks), Access, Action,
                new(), NullLogger<SessionQueueService>.Instance, fixture.Time);
            Workspace = new(fixture.Store, new(fixture.Tasks), Access, NullLogger<SessionWorkspaceService>.Instance, queue);
            var sink = new WindowsSqliteEvidenceSink(fixture.Paths);
            sink.Initialize();
            Model = new(Workspace, new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), Access, fixture.Time,
                NullLogger<DurableEvidenceQuery>.Instance), Access, NullLogger<SessionsViewModel>.Instance, conversation: conversation.Conversation);
        }
        internal async Task InitializeAsync()
        {
            await Model.RefreshAsync();
            await Model.SelectAsync(Model.Sessions.Single());
            await ChangeQueueAsync(SessionCommandOperation.QueueEnqueue);
            await ChangeQueueAsync(SessionCommandOperation.QueueEnqueue, SessionQueueReadProfile.Capabilities);
        }
        internal async Task ChangeQueueAsync(SessionCommandOperation operation,
            SessionQueueReadProfile profile = SessionQueueReadProfile.Version)
        {
            var snapshot = await fixture.Store.ReadQueueAsync(fixture.Request.SessionId, fixture.Token);
            await queue.ExecuteCommandAsync(new(operation, snapshot.SessionId.Value, snapshot.Generation.Value)
            {
                QueueRevision = snapshot.Revision, WorkRequestId = Guid.NewGuid(), TaskId = Guid.NewGuid(),
                QueueProfile = profile, QueueRunId = snapshot.DispatchControl!.RunId,
                QueueControlRevision = snapshot.DispatchControl.Revision,
            }, RequestOrigin.LocalUi, () => true, fixture.Token);
            await Model.RefreshWorkAsync();
        }
        internal Task<SessionQueueCancellationPreparation> PrepareAsync(IReadOnlyList<SessionQueueEntry> entries) =>
            Workspace.PrepareQueueCancellationAsync(new(fixture.Request.SessionId.Value,
                [.. entries.Select(entry => entry.Request.TaskId.Value)]), RequestOrigin.LocalUi, () => true, fixture.Token);
        public async ValueTask DisposeAsync()
        {
            Model.Close();
            await queue.DisposeAsync();
            await conversation.DisposeAsync();
        }
    }
    private sealed class PreparationVersionAction : IDeterministicVersionQueueAction
    {
        internal int Reads { get; private set; }
        public CapabilityReply Observe(SessionQueueReadProfile profile, CancellationToken token, SessionQueueCapabilityTarget? target = null)
        {
            Reads++;
            return new(CapabilityOutcome.Succeeded, "observed", Version: new("1.0.0", "Fixed local read."));
        }
    }
}
