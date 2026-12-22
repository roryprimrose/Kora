using System.Collections.Immutable;

using AwesomeAssertions;

using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;

namespace Kora.Application.UnitTests.Interaction;

public sealed partial class ExactGrantsViewModelTests
{
    [Fact]
    public async Task VoiceHistoryKeepsExactTargetFiltersAndViewerAcrossPagesAndRetiresRevocation()
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        f.State.HistoryOutcomeFilter = "Succeeded";
        var exact = f.State.CaptureVoiceHistoryTarget()!;
        f.State.IsVoiceHistoryTargetCurrent(exact).Should().BeTrue();
        f.Store.HistoryResult = History(f, "cursor");
        var spoken = new List<string>();
        Task Speak(string text, Func<bool> current, CancellationToken token)
        {
            current().Should().BeTrue();
            spoken.Add(text);
            return Task.CompletedTask;
        }
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        await f.State.ReadHistoryVoiceAsync(false, static () => true, Speak, f.Token);
        var viewer = f.Store.HistoryViewer!;
        viewer.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        viewer.SessionId.Should().NotBe(exact.Grant.ApprovedProposal.Request.SessionId);
        f.Store.HistoryQuery!.Outcome.Should().Be(SecurityAuditOutcome.Succeeded);
        f.Store.HistoryExact.Should().BeSameAs(exact);
        f.State.CaptureVoicePreview().Should().BeNull();
        f.State.Reviewed.Should().BeFalse();
        f.State.HistoryRows.Should().HaveCount(2);
        spoken[0].Should().Contain("2 entries").And.Contain("recorded outcome succeeded")
            .And.Contain("scope no automatic expiry").And.Contain("More history remains").And.Contain("not proof of execution")
            .And.NotContain(exact.Grant.Id.Value.ToString("D")).And.NotContain("approval.revoke").And.NotContain("SHA");
        f.Store.HistoryResult = History(f) with { Records = [] };
        await f.State.ReadHistoryVoiceAsync(true, static () => true, Speak, f.Token);
        f.Store.HistoryViewer.Should().BeSameAs(viewer);
        f.Store.HistoryCursor.Should().Be("cursor");
        spoken[1].Should().Contain("0 entries").And.Contain("No more pages");
        f.Store.HistoryAdmission!().Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData(OperationGrantScope.Once, "one use")]
    [InlineData(OperationGrantScope.Session, "this session")]
    [InlineData(OperationGrantScope.Perpetual, "no automatic expiry")]
    [InlineData(OperationGrantScope.Never, "refusal")]
    public async Task VoiceHistoryInterpretsScopeWithoutReadingResourceOrRequestContent(OperationGrantScope scope, string wording)
    {
        await using var f = new Fixture();
        f.Store.Current = f.Preview with { Grant = f.Preview.Grant with { Scope = scope } };
        await f.InspectAsync();
        f.Store.HistoryResult = History(f) with { Current = f.Store.Current };
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        string? spoken = null;
        await f.State.ReadHistoryVoiceAsync(false, static () => true,
            (text, _, _) => { spoken = text; return Task.CompletedTask; }, f.Token);
        spoken.Should().Contain("scope " + wording).And.Contain("1970")
            .And.NotContain("bounded.read").And.NotContain(f.Preview.Grant.Id.Value.ToString("D"))
            .And.NotContain(f.Preview.Grant.ApprovedProposal.Request.RequestId.Value.ToString("D"));
        f.State.HistoryRows.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("ambient")]
    [InlineData("eligibility")]
    [InlineData("late")]
    [InlineData("playback")]
    [InlineData("after-playback")]
    [InlineData("channel")]
    [InlineData("no-next")]
    [InlineData("no-scope")]
    [InlineData("before-read")]
    public async Task VoiceHistoryRejectsForeignOrRetiredAdmissionAndNeverDisclosesLateRows(string boundary)
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        f.Store.HistoryResult = History(f, "cursor");
        if (boundary is "channel") { await f.State.ReadHistoryAsync(f.Token); }
        var eligible = boundary is not "eligibility";
        if (boundary is "late") { f.Store.BeforeHistory = () => eligible = false; }
        if (boundary is "before-read")
        {
            f.State.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(f.State.Busy) && f.State.Busy) { eligible = false; }
            };
        }
        var speaks = 0;
        Task Speak(string text, Func<bool> current, CancellationToken token)
        {
            speaks++;
            if (boundary is "playback") { throw new IOException("synthetic-private-playback"); }
            if (boundary is "after-playback") { eligible = false; }
            return Task.CompletedTask;
        }
        using var activity = boundary is "no-scope" ? null : HostActivity.BeginRoot(HostRequest.Create(boundary is "ambient"
            ? RequestOrigin.HostSystem : RequestOrigin.ActivatedVoice), HostActivityLayer.Application, HostOperation.Request);
        var read = () => f.State.ReadHistoryVoiceAsync(boundary is "channel" or "no-next", () => eligible, Speak, f.Token);
        await read.Should().ThrowAsync<Exception>();
        f.State.Busy.Should().BeFalse();
        if (boundary is not "channel") { f.State.HistoryRows.Should().BeEmpty(); }
        speaks.Should().Be(boundary is "playback" or "after-playback" ? 1 : 0);
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData("disposed")]
    [InlineData("privacy")]
    [InlineData("inspect")]
    [InlineData("revision")]
    [InlineData("target")]
    public async Task CapturedVoiceHistoryTargetCannotSurviveNativeAdmissionChanges(string boundary)
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        var exact = f.State.CaptureVoiceHistoryTarget()!;
        if (boundary is "disposed") { f.State.Dispose(); }
        else if (boundary is "privacy") { f.Eligible = false; }
        else if (boundary is "inspect") { f.Access.CanInspect = false; }
        else if (boundary is "revision") { f.Access.ControlRevision++; }
        else { f.State.Selected = null; }
        f.State.IsVoiceHistoryTargetCurrent(exact).Should().BeFalse();
        f.State.CaptureVoiceHistoryTarget().Should().BeNull();
    }

    [Fact]
    public async Task MissingVoiceHistoryRecordIsExplicitUnavailableWithoutSpokenSuccess()
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        f.Store.Current = null;
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        await f.State.ReadHistoryVoiceAsync(false, static () => true,
            (_, _, _) => throw new InvalidOperationException("No success speech is allowed."), f.Token);
        f.State.Message.Should().Contain("unavailable");
        f.State.CaptureVoiceHistoryTarget().Should().BeNull();
        f.State.IsVoiceHistoryTargetCurrent(f.Preview).Should().BeFalse();
    }

    [Fact]
    public async Task ExplicitHistoryReadsRetireSingleReviewAndNeverCreateMutationOrOriginSessionAuthority()
    {
        await using var f = new Fixture();
        f.State.ReadHistoryCommand.CanExecute(null).Should().BeFalse();
        var uninspected = () => f.State.ReadHistoryAsync(f.Token);
        await uninspected.Should().ThrowAsync<InvalidOperationException>();
        var noNext = () => f.State.NextHistoryAsync(f.Token);
        await noNext.Should().ThrowAsync<InvalidOperationException>();
        await f.InspectAsync();
        f.State.CanReadHistory.Should().BeTrue();
        f.State.Reviewed = true;
        f.Store.HistoryResult = History(f, next: "cursor");
        await f.State.ReadHistoryCommand.ExecuteAsync();
        f.State.Reviewed.Should().BeFalse();
        f.State.CanRevoke.Should().BeFalse();
        f.State.HistoryRows.Should().HaveCount(2);
        f.State.HistoryRows[0].Should().Contain("Requested (not committed change)")
            .And.Contain("Committed exact grant change").And.Contain("Original question ID/revision")
            .And.Contain("not viewer authority").And.Contain("ExpiredButPresent");
        f.State.HistoryRows[1].Should().Contain("not separately retained");
        f.State.HistorySummary.Should().Contain("finite audit ceiling").And.Contain("scanned rows: 4096")
            .And.Contain("more prefix").And.Contain("not forensic").And.Contain("not reconstructed");
        f.State.NextHistoryCommand.CanExecute(null).Should().BeTrue();
        var viewer = f.Store.HistoryViewer;
        viewer!.SessionId.Should().NotBe(f.Preview.Grant.ApprovedProposal.Request.SessionId);
        f.Store.HistoryAdmission!().Should().BeFalse();
        f.Store.HistoryResult = History(f);
        await f.State.NextHistoryCommand.ExecuteAsync();
        f.State.SynchronizeAuthority();
        f.Store.HistoryViewer.Should().BeSameAs(viewer);
        f.State.HistorySummary.Should().Contain("none in this snapshot");
        f.State.NextHistoryCommand.CanExecute(null).Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
        await f.State.InspectAsync(f.Token);
        f.State.HistoryRows.Should().BeEmpty();
        f.State.Reviewed = true;
        f.State.CanRevoke.Should().BeTrue();
    }

    [Fact]
    public async Task HistoryCanInspectWithoutControlAndCannotReactivateExplicitBatchReview()
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        f.State.SetBatchSelection([f.Preview]);
        await f.State.PreviewBatchAsync(f.Token);
        f.State.BatchReviewed = true;
        await f.State.InspectAsync(f.Token);
        f.Access.CanControl = false;
        f.State.CanReadHistory.Should().BeTrue();
        await f.State.ReadHistoryAsync(f.Token);
        f.State.BatchReviewed.Should().BeFalse();
        f.State.CanRevokeBatch.Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task LateExactHistoryRowsAreSuppressedForCloseSelectionPrivacyOwnershipEpochAndCancellation(int change)
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        f.State.HistoryInitiatorFilter = "LocalUser";
        using var cancellation = new CancellationTokenSource();
        f.Store.HistoryResult = History(f);
        f.Store.BeforeHistory = () =>
        {
            if (change == 0) { f.State.Dispose(); }
            else if (change == 1) { f.State.Selected = f.Preview; }
            else if (change == 2) { f.Eligible = false; }
            else if (change == 3) { f.Access.CanInspect = false; }
            else if (change == 4) { f.Access.ControlRevision++; }
            else { cancellation.Cancel(); }
        };
        var read = () => f.State.ReadHistoryAsync(cancellation.Token);
        await read.Should().ThrowAsync<Exception>();
        f.State.HistoryRows.Should().BeEmpty();
        f.State.CanReadHistory.Should().BeFalse();
        f.State.Reviewed.Should().BeFalse();
        f.Store.HistoryAdmission!().Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task CloseCancelsHeldAsyncReadAndDropsLateReturnedContent()
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        var pending = new TaskCompletionSource<ExactGrantHistoryPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Store.PendingHistory = pending.Task;
        var operation = f.State.ReadHistoryAsync(f.Token);
        f.State.Dispose();
        pending.SetResult(History(f));
        var result = () => operation;
        await result.Should().ThrowAsync<OperationCanceledException>();
        f.State.HistoryRows.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task PreviouslyHeldHistoryIsClearedOnCurrentAuthorityLoss(int change)
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        f.Store.HistoryResult = History(f);
        await f.State.ReadHistoryAsync(f.Token);
        if (change == 0) { f.Access.ControlRevision++; }
        else if (change == 1) { f.Eligible = false; }
        else { f.Access.CanInspect = false; }
        f.State.SynchronizeAuthority();
        f.State.HistoryRows.Should().BeEmpty();
        f.State.CanReadHistory.Should().BeFalse();
        f.State.CanRevoke.Should().BeFalse();
    }

    [Fact]
    public async Task RecordAbsenceIsExplicitUnavailableNotEmptySuccessOrRecreatedAuthority()
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        f.Store.Current = null;
        await f.State.ReadHistoryAsync(f.Token);
        f.State.HistorySummary.Should().Contain("unavailable").And.Contain("No grant");
        f.State.CanReadHistory.Should().BeFalse();
        f.State.CanRevoke.Should().BeFalse();
        f.State.HistoryRows.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ForeignAndOversizedHistoryFailsClosedWithTypedPrivateFreeFailureSurface(int change)
    {
        var logger = new EnabledLogger();
        await using var f = new Fixture(logger);
        await f.InspectAsync();
        f.State.HistoryInitiatorFilter = "LocalUser";
        var page = History(f);
        if (change == 0) { page = page with { Current = f.Preview with { StoreIdentity = "foreign" } }; }
        else if (change == 1) { page = page with { Current = f.Preview with { Grant = f.Preview.Grant with { Id = new(Guid.NewGuid()) } } }; }
        else if (change == 2) { page = page with { Records = Enumerable.Repeat(page.Records[0], 51).ToImmutableArray() }; }
        else { page = page with { Next = new string('x', 66000) }; }
        f.Store.HistoryResult = page;
        f.State.ReadHistoryCommand.Execute(null);
        f.State.Message.Should().Contain("could not be confirmed").And.NotContain(nameof(InvalidDataException));
        logger.Last.Should().Contain(nameof(InvalidDataException));
        f.State.HistoryRows.Should().BeEmpty();
        f.State.Busy.Should().BeFalse();
    }

    [Fact]
    public async Task FailedHistoryReadHasNoEmptySuccessOrPrivateFailureBody()
    {
        var logger = new EnabledLogger();
        await using var f = new Fixture(logger);
        await f.InspectAsync();
        f.State.HistoryInitiatorFilter = "LocalUser";
        f.Store.ReadFailure = new IOException("private-user-provider-body");
        f.State.ReadHistoryCommand.Execute(null);
        f.State.Message.Should().Contain("could not be confirmed").And.NotContain(nameof(IOException))
            .And.NotContain("private-user-provider-body");
        logger.Last.Should().Contain(nameof(IOException)).And.NotContain("private-user-provider-body");
        f.State.HistoryRows.Should().BeEmpty();
        f.State.CanRevoke.Should().BeFalse();
    }

    [Fact]
    public async Task AmbientModelOrHistoricalRequestCannotMintAnOriginalNativeHistoryViewer()
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        using var ambient = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Application, HostOperation.Request);
        var read = () => f.State.ReadHistoryAsync(f.Token);
        await read.Should().ThrowAsync<InvalidOperationException>();
        f.Store.HistoryViewer.Should().BeNull();
    }

    [Fact]
    public async Task HistoryShowsPlainOverviewRowsUntilDiagnosticsAreRequested()
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        f.Store.HistoryResult = History(f);
        await f.State.ReadHistoryAsync(f.Token);
        var overview = f.State.HistoryDisplayRows;
        var expected = Kora.Application.Presentation.LocalTimeDisplay.Format(DateTimeOffset.UnixEpoch) + " · Succeeded · On screen";
        overview.Should().Equal(expected, expected);
        f.State.HistoryRows.Should().HaveCount(2).And.OnlyContain(row => row.StartsWith("Source: security_audit_events", StringComparison.Ordinal));
        var changes = new List<string?>();
        f.State.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        f.State.ShowHistoryDiagnostics = true;
        f.State.HistoryDisplayRows.Should().Equal(f.State.HistoryRows);
        f.State.ShowHistoryDiagnostics = true;
        changes.Should().Equal(nameof(f.State.ShowHistoryDiagnostics), nameof(f.State.HistoryDisplayRows));
        f.State.ShowHistoryDiagnostics = false;
        f.State.HistoryDisplayRows.Should().Equal(overview);
        f.Store.Revokes.Should().Be(0);
    }

    private static ExactGrantHistoryPage History(Fixture f, string? next = null)
    {
        var request = f.Preview.Grant.ApprovedProposal.Request;
        var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval,
            "approval.revoke-exact-batch", SecurityAuditOutcome.Succeeded, SecurityAuditInitiator.LocalUser,
            request.TaskId.Value.ToString("D"));
        var change = new AuthorityAuditChange("grant", f.Preview.Grant.Id.Value.ToString("D"), 1, new string('a', 64));
        var provenance = new AuthorityAuditProvenance(8, "security_audit_events", 1, new string('a', 64),
            new string('b', 32), new string('c', 16), new(1), new(1), HostInteractionOutcome.Revoked,
            new(Guid.NewGuid()), new(1), f.Preview.Grant.Id, new(1), [change],
            audit.WithOutcome(SecurityAuditOutcome.Requested), new(1), [change]);
        var row = new ExactGrantHistoryEntry(request, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1),
            EvidenceSegmentStatus.ExpiredButPresent, audit, provenance, 1, 1);
        return new(f.Preview, [row, row with
            {
                Request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin),
                Provenance = provenance with
                {
                    RequestedAudit = null, RequestedGrants = null, RequestedGrantRevision = null,
                    QuestionId = null, QuestionRevision = null,
                },
            }],
            next, DateTimeOffset.UnixEpoch, 1, new string('a', 64), 1, 4096, true);
    }
}
