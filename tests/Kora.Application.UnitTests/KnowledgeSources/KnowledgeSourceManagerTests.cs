using System.Diagnostics;
using System.Text;
using AwesomeAssertions;
using Kora.Application.KnowledgeSources;
using Kora.Core.Auditing;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;

namespace Kora.Application.UnitTests.KnowledgeSources;

[Collection("Host tracing")]
public sealed partial class KnowledgeSourceManagerTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    public KnowledgeSourceManagerTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActivatedVoiceManagementReadsOnlyMetadataAndAuditsTheDestructiveEffect(bool remove)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.ActivatedVoice);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        var exact = await manager.SelectForManagementAsync("NOTES", () => true, Token);
        if (remove) { await manager.RemoveAsync(exact, fixture.Time.GetUtcNow(), () => true, Token); }
        else { await manager.DisableAsync(exact, () => true, Token); }
        fixture.Reads.Should().Be(0);
        fixture.Inspections.Should().Be(0);
        fixture.Removed.Should().Be(remove);
        fixture.Disabled.Should().Be(!remove);
        fixture.Events.Select(item => item.Initiator).Should().Equal(SecurityAuditInitiator.VoiceCommand, SecurityAuditInitiator.VoiceCommand);
        fixture.Events.Select(item => item.ActionId).Should().OnlyContain(item => item == (remove ? "knowledge.remove" : "knowledge.disable"));
        fixture.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        await FluentActions.Awaiting(() => manager.ListAsync(() => true, Token)).Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => manager.CaptureAsync(Guid.NewGuid(), () => true, Token)).Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => manager.OpenAsync(exact, () => true, Token)).Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => manager.PublishAsync(null!, () => true, Token)).Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("ambiguous")]
    [InlineData("revoked")]
    public async Task ManagementSelectionNeverSubstitutesAnotherSourceOrDisclosesAfterRevocation(string boundary)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.ActivatedVoice);
        var fixture = new Fixture();
        var exact = fixture.Source();
        fixture.Listed = boundary is "ambiguous" ? [exact, exact with { Id = Guid.NewGuid(), Name = "NOTES" }] : [exact];
        var current = true;
        if (boundary is "revoked") { fixture.AfterList = () => current = false; }
        using var manager = fixture.Manager();
        await FluentActions.Awaiting(() => manager.SelectForManagementAsync(boundary is "missing" ? "Other" : "notes",
            () => current, Token)).Should().ThrowAsync<InvalidOperationException>();
        fixture.Disabled.Should().BeFalse();
        fixture.Removed.Should().BeFalse();
        fixture.Events.Should().BeEmpty();
        fixture.Reads.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoiceDisableRevalidatesAfterRequestedAuditBeforeMutation(bool terminal)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.ActivatedVoice);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        var current = true;
        fixture.AfterAudit = entry =>
        {
            if (entry.Outcome != SecurityAuditOutcome.Requested) { return; }
            if (terminal) { host.Complete(HostOperationOutcome.Completed); }
            else { current = false; }
        };
        await FluentActions.Awaiting(() => manager.DisableAsync(fixture.Source(), () => current, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        fixture.Disabled.Should().BeFalse();
        fixture.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Failed);
    }

    [Fact]
    public async Task HostSystemCannotSelectDisableOrRemoveARegisteredSource()
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.HostSystem);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        await FluentActions.Awaiting(() => manager.SelectForManagementAsync("notes", () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => manager.DisableAsync(fixture.Source(), () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => manager.RemoveAsync(fixture.Source(), fixture.Time.GetUtcNow(), () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        fixture.Disabled.Should().BeFalse();
        fixture.Removed.Should().BeFalse();
        fixture.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task ExactNativeReviewReadsOnlyAfterConsentAndPublishesOnlyAfterSnapshotConfirmation()
    {
        using var host = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        var review = await manager.ReviewAsync("  Team notes  ", @"C:\Team", null, () => true, Token);
        fixture.Reads.Should().Be(0);
        fixture.Published.Should().BeNull();
        review.Metadata.Files.Should().Equal(fixture.Metadata.Files);
        var snapshot = await manager.CaptureAsync(review.ReviewId, () => true, Token);
        fixture.Reads.Should().Be(1);
        manager.Review.Should().BeNull();
        manager.Candidate.Should().BeSameAs(snapshot);
        fixture.Published.Should().BeNull();
        var source = await manager.PublishAsync(snapshot, () => true, Token);
        source.Name.Should().Be("Team notes");
        fixture.Published.Should().BeSameAs(snapshot);
        fixture.BytesAtPublish.Should().Equal(Encoding.UTF8.GetBytes("synthetic notes"));
        fixture.CapturedBytes!.Should().OnlyContain(value => value == 0);
        manager.Candidate.Should().BeNull();
        fixture.Disposed.Should().BeTrue();
        fixture.Events.Count(item => item.Outcome == SecurityAuditOutcome.Succeeded).Should().Be(2);
        var inspected = await manager.OpenAsync(source, () => true, Token);
        inspected.Should().BeSameAs(snapshot);
        (await manager.ListAsync(() => true, Token)).Should().ContainSingle();
        await manager.DisableAsync(source, () => true, Token);
        fixture.Disabled.Should().BeTrue();
        await manager.RemoveAsync(source, fixture.Time.GetUtcNow(), () => true, Token);
        fixture.Removed.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("bad\nname")]
    [InlineData("xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx")]
    public async Task InvalidNamesCannotInspectOrRead(string name)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        await FluentActions.Awaiting(() => manager.ReviewAsync(name, @"C:\Team", null, () => true, Token))
            .Should().ThrowAsync<InvalidDataException>();
        fixture.Inspections.Should().Be(0);
        fixture.Reads.Should().Be(0);
    }

    [Theory]
    [InlineData(Scenario.Origin)]
    [InlineData(Scenario.Invocation)]
    [InlineData(Scenario.Gate)]
    [InlineData(Scenario.Terminal)]
    public async Task UnknownOrForeignAdmissionCannotRead(Scenario scenario)
    {
        var request = HostRequest.Create(scenario == Scenario.Origin ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        if (scenario == Scenario.Invocation)
        { request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid())); }
        using var host = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        if (scenario == Scenario.Terminal) { host.Complete(HostOperationOutcome.Completed); }
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        await FluentActions.Awaiting(() => manager.ReviewAsync("notes", @"C:\Team", null, () => scenario != Scenario.Gate, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        fixture.Inspections.Should().Be(0);
    }

    [Theory]
    [InlineData(Scenario.Root)]
    [InlineData(Scenario.Identity)]
    [InlineData(Scenario.Inspection)]
    [InlineData(Scenario.Revoked)]
    public async Task RefreshRetiresOldRevisionBeforeInspectionAndNeverExpandsRoot(Scenario scenario)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        var source = fixture.Source();
        fixture.ThrowInspect = scenario == Scenario.Inspection;
        if (scenario == Scenario.Identity) { fixture.DirectoryIdentity = "replaced-root"; }
        var eligible = true;
        if (scenario == Scenario.Revoked) { fixture.AfterInspect = () => eligible = false; }
        var action = () => manager.ReviewAsync(source.Name, scenario == Scenario.Root ? @"C:\Other" : @"C:\Team",
            source, () => eligible, Token);
        if (scenario == Scenario.Revoked) { await action.Should().ThrowAsync<InvalidOperationException>(); }
        else if (scenario == Scenario.Inspection) { await action.Should().ThrowAsync<IOException>(); }
        else { await action.Should().ThrowAsync<InvalidDataException>(); }
        fixture.RefreshStarted.Should().Be(scenario != Scenario.Root);
        fixture.Reads.Should().Be(0);
        manager.Review.Should().BeNull();
        if (scenario != Scenario.Root && scenario != Scenario.Inspection) { fixture.Disposed.Should().BeTrue(); }
    }

    [Fact]
    public async Task RefreshOfExactPhysicalRootPublishesOnlyItsNewCompleteRevision()
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        var source = fixture.Source();
        var review = await manager.ReviewAsync(source.Name, @"C:\Team", source, () => true, Token);
        fixture.RefreshStarted.Should().BeTrue();
        review.SourceId.Should().Be(source.Id);
        var snapshot = await manager.CaptureAsync(review.ReviewId, () => true, Token);
        var published = await manager.PublishAsync(snapshot, () => true, Token);
        published.Id.Should().Be(source.Id);
        fixture.ExpectedAtPublish!.State.Should().Be(KnowledgeSourceState.Unavailable);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DiscoveryCannotReturnAnotherRootOrSilentlyChangeExplicitTraversalConsent(bool wrongRoot)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        await FluentActions.Awaiting(() => manager.ReviewAsync("notes", wrongRoot ? @"C:\Other" : @"C:\Team", null,
            wrongRoot ? KnowledgeSourceScope.ImmediateFiles : KnowledgeSourceScope.BoundedDescendants, () => true, Token))
            .Should().ThrowAsync<InvalidDataException>();
        fixture.Reads.Should().Be(0);
        fixture.Published.Should().BeNull();
        fixture.Disposed.Should().BeTrue();
    }

    [Fact]
    public async Task RefreshCannotWidenOrNarrowPinnedTraversalPolicy()
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        await FluentActions.Awaiting(() => manager.ReviewAsync("notes", @"C:\Team", fixture.Source(),
            KnowledgeSourceScope.BoundedDescendants, () => true, Token)).Should().ThrowAsync<InvalidDataException>();
        fixture.RefreshStarted.Should().BeFalse();
        fixture.Inspections.Should().Be(0);
        fixture.Reads.Should().Be(0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RefreshRejectsAnyDifferentAuthoritativeRootOrPolicyBeforeDiscovery(int field)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        var source = fixture.Source();
        var actual = field switch
        {
            0 => new KnowledgeSourceMetadata(@"C:\Team", "physical-root", KnowledgeSourceScope.BoundedDescendants,
                [new(@"C:\Team", "physical-root")], source.Folder.Files),
            1 => KnowledgeSourceMetadata.FromImmediate(new(@"C:\Other", "physical-root",
                [new(@"C:\Other\notes.md", "file-identity", 0, fixture.Time.GetUtcNow())])),
            _ => KnowledgeSourceMetadata.FromImmediate(new(@"C:\Team", "different-root", source.Folder.Files)),
        };
        fixture.RefreshResult = source with { Folder = actual, State = KnowledgeSourceState.Unavailable };
        await FluentActions.Awaiting(() => manager.ReviewAsync(source.Name, @"C:\Team", source, () => true, Token))
            .Should().ThrowAsync<InvalidDataException>();
        fixture.RefreshStarted.Should().BeTrue();
        fixture.Inspections.Should().Be(0);
    }

    [Fact]
    public async Task CancellationAfterAdmittedRefreshStillJoinsRevocationBeforeAnyDiscovery()
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await FluentActions.Awaiting(() => manager.ReviewAsync("notes", @"C:\Team", fixture.Source(), () => true, cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        fixture.RefreshStarted.Should().BeTrue();
        fixture.RefreshWasCancellable.Should().BeFalse();
        fixture.Inspections.Should().Be(0);
        fixture.Reads.Should().Be(0);
        fixture.Published.Should().BeNull();
    }

    [Fact]
    public async Task RecursiveSourceKeepsItsWholeTreeAndPinnedPolicyThroughRefreshAndInspection()
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture { Scope = KnowledgeSourceScope.BoundedDescendants };
        using var manager = fixture.Manager();
        var review = await manager.ReviewAsync("nested", @"C:\Team", null, fixture.Scope, () => true, Token);
        review.Metadata.Directories.Count.Should().Be(2);
        fixture.Reads.Should().Be(0);
        var candidate = await manager.CaptureAsync(review.ReviewId, () => true, Token);
        var source = await manager.PublishAsync(candidate, () => true, Token);
        (await manager.OpenAsync(source, () => true, Token)).Should().BeSameAs(candidate);
        fixture.DescendantIdentity = "replaced-descendant";
        await FluentActions.Awaiting(() => manager.OpenAsync(source, () => true, Token)).Should().ThrowAsync<InvalidDataException>();
        fixture.ThrowInspect = true;
        await FluentActions.Awaiting(() => manager.ReviewAsync(source.Name, @"C:\Team", source, () => true, Token))
            .Should().ThrowAsync<IOException>();
        fixture.RefreshStarted.Should().BeTrue();
        fixture.LastInspectedScope.Should().Be(KnowledgeSourceScope.BoundedDescendants);
        fixture.Reads.Should().Be(1);
        manager.Candidate.Should().BeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task FiniteWorkDeadlineRejectsLateDiscoveryReadSaveAndInspectionWithoutFallback(int stage)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        if (stage == 0)
        {
            fixture.AfterInspect = fixture.Time.ExpireWork;
            await FluentActions.Awaiting(() => manager.ReviewAsync("notes", @"C:\Team", null, () => true, Token))
                .Should().ThrowAsync<OperationCanceledException>();
        }
        else
        {
            var review = await manager.ReviewAsync("notes", @"C:\Team", null, () => true, Token);
            if (stage == 1)
            {
                fixture.AfterRead = fixture.Time.ExpireWork;
                await FluentActions.Awaiting(() => manager.CaptureAsync(review.ReviewId, () => true, Token))
                    .Should().ThrowAsync<OperationCanceledException>();
            }
            else
            {
                var candidate = await manager.CaptureAsync(review.ReviewId, () => true, Token);
                if (stage == 2)
                {
                    fixture.AfterPublish = fixture.Time.ExpireWork;
                    await FluentActions.Awaiting(() => manager.PublishAsync(candidate, () => true, Token))
                        .Should().ThrowAsync<OperationCanceledException>();
                    fixture.Disabled.Should().BeTrue();
                }
                else
                {
                    var source = await manager.PublishAsync(candidate, () => true, Token);
                    fixture.AfterReadStore = fixture.Time.ExpireWork;
                    await FluentActions.Awaiting(() => manager.OpenAsync(source, () => true, Token))
                        .Should().ThrowAsync<OperationCanceledException>();
                }
            }
        }
        manager.Candidate.Should().BeNull();
        fixture.Disposed.Should().BeTrue();
        if (fixture.CapturedBytes is not null) { fixture.CapturedBytes.Should().OnlyContain(value => value == 0); }
    }

    [Theory]
    [InlineData(Scenario.Expired)]
    [InlineData(Scenario.Wrong)]
    [InlineData(Scenario.Validate)]
    [InlineData(Scenario.Read)]
    [InlineData(Scenario.Changed)]
    [InlineData(Scenario.Cancelled)]
    [InlineData(Scenario.Revoked)]
    public async Task InvalidCapturePublishesNothingAndReleasesExactHandles(Scenario scenario)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        var review = await manager.ReviewAsync("notes", @"C:\Team", null, () => true, Token);
        if (scenario == Scenario.Expired) { fixture.Time.Advance(); }
        fixture.ThrowValidationAt = scenario == Scenario.Validate ? 1 : scenario == Scenario.Changed ? 2 : 0;
        fixture.ThrowRead = scenario == Scenario.Read;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        if (scenario == Scenario.Cancelled) { fixture.AfterRead = cancellation.Cancel; }
        var gate = true;
        if (scenario == Scenario.Revoked) { fixture.AfterRead = () => gate = false; }
        var action = () => manager.CaptureAsync(scenario == Scenario.Wrong ? Guid.NewGuid() : review.ReviewId, () => gate, cancellation.Token);
        if (scenario == Scenario.Cancelled) { await action.Should().ThrowAsync<OperationCanceledException>(); }
        else if (scenario is Scenario.Validate or Scenario.Changed) { await action.Should().ThrowAsync<InvalidDataException>(); }
        else if (scenario == Scenario.Read) { await action.Should().ThrowAsync<IOException>(); }
        else { await action.Should().ThrowAsync<InvalidOperationException>(); }
        manager.Candidate.Should().BeNull();
        fixture.Published.Should().BeNull();
        fixture.Disposed.Should().BeTrue();
        if (fixture.CapturedBytes is not null) { fixture.CapturedBytes.Should().OnlyContain(value => value == 0); }
    }

    [Theory]
    [InlineData(Scenario.Wrong)]
    [InlineData(Scenario.Expired)]
    [InlineData(Scenario.Changed)]
    [InlineData(Scenario.Revoked)]
    [InlineData(Scenario.TerminalAudit)]
    [InlineData(Scenario.Publish)]
    public async Task InvalidPublicationCannotLeaveAnEnabledSource(Scenario scenario)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        var review = await manager.ReviewAsync("notes", @"C:\Team", null, () => true, Token);
        var snapshot = await manager.CaptureAsync(review.ReviewId, () => true, Token);
        if (scenario == Scenario.Expired) { fixture.Time.Advance(); }
        if (scenario == Scenario.Changed) { fixture.ThrowValidationAt = 3; }
        var gate = true;
        if (scenario == Scenario.Revoked) { fixture.AfterPublish = () => gate = false; }
        if (scenario == Scenario.TerminalAudit) { fixture.ThrowAuditAt = fixture.Events.Count + 2; }
        fixture.ThrowPublish = scenario == Scenario.Publish;
        var action = () => manager.PublishAsync(scenario == Scenario.Wrong ? new(snapshot.Review, snapshot.Files) : snapshot, () => gate, Token);
        if (scenario is Scenario.TerminalAudit or Scenario.Publish) { await action.Should().ThrowAsync<IOException>(); }
        else if (scenario == Scenario.Changed) { await action.Should().ThrowAsync<InvalidDataException>(); }
        else { await action.Should().ThrowAsync<InvalidOperationException>(); }
        fixture.Disabled.Should().Be(scenario is Scenario.Revoked or Scenario.TerminalAudit);
        fixture.Disposed.Should().BeTrue();
        manager.Candidate.Should().BeNull();
    }

    [Theory]
    [InlineData(Scenario.Members)]
    [InlineData(Scenario.Identity)]
    [InlineData(Scenario.Revoked)]
    public async Task InspectionFailsClosedAfterOriginalAccessOrPrivateAdmissionChanges(Scenario scenario)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        var source = fixture.Source();
        if (scenario == Scenario.Identity) { fixture.DirectoryIdentity = "foreign"; }
        if (scenario == Scenario.Members) { fixture.Body = "changed"; }
        var gate = true;
        if (scenario == Scenario.Revoked) { fixture.AfterReadStore = () => gate = false; }
        var action = () => manager.OpenAsync(source, () => gate, Token);
        if (scenario == Scenario.Revoked) { await action.Should().ThrowAsync<InvalidOperationException>(); }
        else { await action.Should().ThrowAsync<InvalidDataException>(); }
        fixture.Disposed.Should().BeTrue();
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(1)]
    public async Task RemovalRequiresUnexpiredInventoryReview(int minutes)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        await FluentActions.Awaiting(() => manager.RemoveAsync(fixture.Source(), fixture.Time.GetUtcNow().AddMinutes(minutes),
            () => true, Token)).Should().ThrowAsync<InvalidOperationException>();
        fixture.Removed.Should().BeFalse();
    }

    [Theory]
    [InlineData(RemovalChange.Expired)]
    [InlineData(RemovalChange.Future)]
    [InlineData(RemovalChange.PrivateControl)]
    [InlineData(RemovalChange.Cancelled)]
    [InlineData(RemovalChange.Terminal)]
    [InlineData(RemovalChange.Current)]
    public async Task RemovalJoinsOwnedSourceWorkThenRevalidatesBeforeDeletingCopies(RemovalChange change)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        var review = await manager.ReviewAsync("notes", @"C:\Team", null, () => true, Token);
        var snapshot = await manager.CaptureAsync(review.ReviewId, () => true, Token);
        var source = await manager.PublishAsync(snapshot, () => true, Token);
        var use = await manager.OpenAnswerUseAsync(source, () => true, Token);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var work = use.RunAsync(_ => release.Task, Token);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var eligible = true;
        var removal = manager.RemoveAsync(source, fixture.Time.GetUtcNow(), () => eligible, cancellation.Token);
        try
        {
            removal.IsCompleted.Should().BeFalse();
            use.IsCurrent.Should().BeFalse();
            fixture.Removed.Should().BeFalse();
            await FluentActions.Awaiting(() => manager.ListAsync(() => true, Token))
                .Should().ThrowAsync<InvalidOperationException>();
            FluentActions.Invoking(manager.Dispose).Should().Throw<InvalidOperationException>();
            switch (change)
            {
                case RemovalChange.Expired: fixture.Time.Advance(); break;
                case RemovalChange.Future: fixture.Time.Advance(TimeSpan.FromTicks(-1)); break;
                case RemovalChange.PrivateControl: eligible = false; break;
                case RemovalChange.Cancelled: cancellation.Cancel(); break;
                case RemovalChange.Terminal: host.Complete(HostOperationOutcome.Completed); break;
                case RemovalChange.Current: fixture.Time.Advance(TimeSpan.FromMinutes(2) - TimeSpan.FromTicks(1)); break;
            }
        }
        finally { release.TrySetResult(true); }
        await work;
        if (change == RemovalChange.Current) { await removal; }
        else if (change == RemovalChange.Cancelled)
        { await FluentActions.Awaiting(() => removal).Should().ThrowAsync<OperationCanceledException>(); }
        else
        { await FluentActions.Awaiting(() => removal).Should().ThrowAsync<InvalidOperationException>(); }
        fixture.Removed.Should().Be(change == RemovalChange.Current);
        fixture.Disposed.Should().BeTrue();
        fixture.Reads.Should().Be(1);
        fixture.Events.Where(item => string.Equals(item.ActionId, "knowledge.remove", StringComparison.Ordinal)).Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested,
                change == RemovalChange.Current ? SecurityAuditOutcome.Succeeded :
                change == RemovalChange.Cancelled ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Failed);
    }

    [Theory]
    [InlineData(RemovalChange.Expired)]
    [InlineData(RemovalChange.PrivateControl)]
    [InlineData(RemovalChange.Cancelled)]
    [InlineData(RemovalChange.Terminal)]
    public async Task RemovalRevalidatesAfterRequestedAuditBeforeStoreMutation(RemovalChange change)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var eligible = true;
        fixture.AfterAudit = entry =>
        {
            if (!string.Equals(entry.ActionId, "knowledge.remove", StringComparison.Ordinal)
                || entry.Outcome != SecurityAuditOutcome.Requested) { return; }
            switch (change)
            {
                case RemovalChange.Expired: fixture.Time.Advance(); break;
                case RemovalChange.PrivateControl: eligible = false; break;
                case RemovalChange.Cancelled: cancellation.Cancel(); break;
                case RemovalChange.Terminal: host.Complete(HostOperationOutcome.Completed); break;
            }
        };
        var removal = () => manager.RemoveAsync(fixture.Source(), fixture.Time.GetUtcNow(), () => eligible, cancellation.Token);
        if (change == RemovalChange.Cancelled)
        { await removal.Should().ThrowAsync<OperationCanceledException>(); }
        else
        { await removal.Should().ThrowAsync<InvalidOperationException>(); }
        fixture.Removed.Should().BeFalse();
        fixture.Reads.Should().Be(0);
        fixture.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested,
            change == RemovalChange.Cancelled ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Failed);
    }

    [Fact]
    public async Task NoncooperativeSelectionRemainsOwnedUntilJoinedAndLateResultCannotPublish()
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.InspectWait = barrier.Task;
        using var manager = fixture.Manager();
        var eligible = true;
        var pending = manager.ReviewAsync("notes", @"C:\Team", null, () => eligible, Token);
        await FluentActions.Awaiting(() => manager.ListAsync(() => true, Token)).Should().ThrowAsync<InvalidOperationException>();
        FluentActions.Invoking(manager.Dispose).Should().Throw<InvalidOperationException>();
        eligible = false;
        barrier.SetResult();
        await FluentActions.Awaiting(() => pending).Should().ThrowAsync<InvalidOperationException>();
        fixture.Disposed.Should().BeTrue();
        fixture.Reads.Should().Be(0);
        manager.Dispose();
        await FluentActions.Awaiting(() => manager.ListAsync(() => true, Token)).Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public async Task ConsumedReadConfirmationCannotReadAgain()
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        var review = await manager.ReviewAsync("notes", @"C:\Team", null, () => true, Token);
        _ = await manager.CaptureAsync(review.ReviewId, () => true, Token);
        await FluentActions.Awaiting(() => manager.CaptureAsync(review.ReviewId, () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        fixture.Reads.Should().Be(1);
        fixture.Published.Should().BeNull();
    }

    [Fact]
    public async Task FailedFinalAuditRetainsOwnershipThroughAsynchronousDisableCleanup()
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        using var manager = fixture.Manager();
        var review = await manager.ReviewAsync("notes", @"C:\Team", null, () => true, Token);
        var snapshot = await manager.CaptureAsync(review.ReviewId, () => true, Token);
        fixture.ThrowAuditAt = fixture.Events.Count + 2;
        var cleanup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.DisableWait = cleanup.Task;
        var publication = manager.PublishAsync(snapshot, () => true, Token);
        publication.IsCompleted.Should().BeFalse();
        FluentActions.Invoking(manager.Dispose).Should().Throw<InvalidOperationException>();
        cleanup.SetResult();
        await FluentActions.Awaiting(() => publication).Should().ThrowAsync<IOException>();
        fixture.Disabled.Should().BeTrue();
        fixture.Disposed.Should().BeTrue();
    }

    [Fact]
    public async Task NextExplicitRefreshFreezesDesiredLimitsAndPinnedAnswerIgnoresLaterPreferenceChanges()
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        var preferences = new LimitsPreferences { Desired = new(2, 100, 200) };
        using var manager = new KnowledgeSourceManager(fixture, fixture, fixture, fixture.Time, preferences);
        var source = fixture.Source();
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.InspectWait = released.Task;
        var reviewing = manager.ReviewAsync("notes", @"C:\Team", source, () => true, Token);
        preferences.Desired = new(1, 1, 1);
        released.SetResult();
        var review = await reviewing;
        review.Metadata.CaptureLimits.Should().Be(new KnowledgeSourceCaptureLimits(2, 100, 200));
        var snapshot = await manager.CaptureAsync(review.ReviewId, () => true, Token);
        var published = await manager.PublishAsync(snapshot, () => true, Token);
        preferences.Desired = KnowledgeSourceCaptureLimits.HardMaximum;
        (await manager.OpenAsync(published, () => true, Token)).Should().BeSameAs(snapshot);
        await using var use = await manager.OpenAnswerUseAsync(published, () => true, Token);
        await use.ValidateAsync(Token);
        use.Sources.Single().Revision.Review.Metadata.CaptureLimits.Should().Be(new KnowledgeSourceCaptureLimits(2, 100, 200));
        fixture.CaptureLimits.Should().Be(snapshot.Review.Metadata.CaptureLimits);
        var reads = fixture.Reads;
        preferences.Desired = new(1, 1, 1);
        await use.ValidateAsync(Token);
        fixture.Reads.Should().Be(reads);
        await use.DisposeAsync();
        await FluentActions.Awaiting(() => manager.ReviewAsync("notes", @"C:\Team", published, () => true, Token))
            .Should().ThrowAsync<InvalidDataException>();
        fixture.Reads.Should().Be(reads);
        fixture.Published.Should().BeSameAs(snapshot);
        manager.Review.Should().BeNull();
    }

    [Fact]
    public async Task MalformedDesiredPreferenceFailsBeforeRevocationOrInspectionAndAddKeepsHardDefaults()
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var fixture = new Fixture();
        var preferences = new LimitsPreferences { FailLoad = true };
        using var manager = new KnowledgeSourceManager(fixture, fixture, fixture, fixture.Time, preferences);
        await FluentActions.Awaiting(() => manager.ReviewAsync("notes", @"C:\Team", fixture.Source(), () => true, Token))
            .Should().ThrowAsync<InvalidDataException>();
        fixture.RefreshStarted.Should().BeFalse();
        fixture.Inspections.Should().Be(0);
        var added = await manager.ReviewAsync("notes", @"C:\Team", null, () => true, Token);
        added.Metadata.CaptureLimits.Should().Be(KnowledgeSourceCaptureLimits.HardMaximum);
    }

    private sealed class LimitsPreferences : IKnowledgeSourceCaptureLimitsPreferences
    {
        internal KnowledgeSourceCaptureLimits? Desired;
        internal bool FailLoad;
        public KnowledgeSourceCaptureLimits? Load(Guid sourceId) => FailLoad
            ? throw new InvalidDataException("Synthetic malformed limits.") : Desired;
        public KnowledgeSourceCaptureLimits? ReadBack(Guid sourceId) => Desired;
        public void BeginWrite(Guid sourceId) { }
        public void Save(Guid sourceId, KnowledgeSourceCaptureLimits? limits) => Desired = limits;
        public void ConfirmWrite(Guid sourceId) { }
        public void Remove(Guid sourceId) => Desired = null;
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 10, 26, 0, 0, 0, TimeSpan.Zero);
        private readonly List<ManualTimer> timers = [];
        public override DateTimeOffset GetUtcNow() => now;
        internal void Advance() => Advance(TimeSpan.FromMinutes(2));
        internal void Advance(TimeSpan amount) => now += amount;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            dueTime.Should().Be(KnowledgeSourcePolicy.MaximumOperationTime);
            var timer = new ManualTimer(callback, state);
            timers.Add(timer);
            return timer;
        }
        internal void ExpireWork()
        {
            foreach (var timer in timers.ToArray()) { timer.Fire(); }
        }

        private sealed class ManualTimer(TimerCallback callback, object? state) : ITimer
        {
            private bool disposed;
            internal void Fire() { if (!disposed) { callback(state); } }
            public bool Change(TimeSpan dueTime, TimeSpan period) => !disposed;
            public void Dispose() => disposed = true;
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }

    public enum Scenario { Origin, Invocation, Gate, Terminal, Root, Identity, Inspection, Revoked, Expired, Wrong, Validate,
        Read, Changed, Cancelled, TerminalAudit, Members, Publish }

    public enum RemovalChange { Expired, Future, PrivateControl, Cancelled, Terminal, Current }

    private sealed class Fixture : IKnowledgeSourceInspector, IKnowledgeSourceSelection, IKnowledgeSourceStore, ISecurityAuditLog
    {
        internal readonly Clock Time = new();
        internal string DirectoryIdentity = "physical-root";
        internal KnowledgeSourceScope Scope;
        internal KnowledgeSourceScope LastInspectedScope;
        internal string DescendantIdentity = "descendant";
        internal string Body = "synthetic notes";
        internal int Reads;
        internal int Inspections;
        internal int Validations;
        internal int ThrowValidationAt;
        internal int ThrowAuditAt;
        internal bool ThrowInspect;
        internal Exception? InspectionFailure;
        internal bool ThrowRead;
        internal bool ThrowPublish;
        internal bool Disposed;
        internal bool RefreshStarted;
        internal bool RefreshWasCancellable;
        internal KnowledgeSource? RefreshResult;
        internal bool Disabled;
        internal bool Removed;
        internal Action? AfterInspect;
        internal Action? OnInspect;
        internal Action? AfterRead;
        internal Action? AfterPublish;
        internal Action? AfterReadStore;
        internal Action? AfterList;
        internal IReadOnlyList<KnowledgeSource>? Listed;
        internal Action<SecurityAuditEvent>? AfterAudit;
        internal Task? InspectWait;
        internal Task? DisableWait;
        internal byte[]? CapturedBytes;
        internal byte[]? BytesAtPublish;
        internal KnowledgeSourceRevision? Published;
        internal KnowledgeSource? ExpectedAtPublish;
        internal readonly List<SecurityAuditEvent> Events = [];
        internal KnowledgeSourceCaptureLimits CaptureLimits = KnowledgeSourceCaptureLimits.HardMaximum;
        public KnowledgeSourceMetadata Metadata => new(@"C:\Team", DirectoryIdentity, Scope,
            Scope == KnowledgeSourceScope.ImmediateFiles ? [new(@"C:\Team", DirectoryIdentity)]
                : [new(@"C:\Team", DirectoryIdentity), new(@"C:\Team\Empty", DescendantIdentity)],
            [new(@"C:\Team\notes.md", "file-identity", Encoding.UTF8.GetByteCount(Body), Time.GetUtcNow())], CaptureLimits);
        internal KnowledgeSourceManager Manager() => new(this, this, this, Time);
        internal KnowledgeSource Source() => new(Guid.NewGuid(), 1, "notes", Metadata, KnowledgeSourceState.Enabled, Time.GetUtcNow(), 100);
        public async Task<IKnowledgeSourceSelection> InspectSourceAsync(string selectedPath, KnowledgeSourceScope scope,
            CancellationToken cancellationToken)
        {
            Inspections++;
            LastInspectedScope = scope;
            OnInspect?.Invoke();
            if (InspectWait is not null) { await InspectWait; }
            if (ThrowInspect) { throw new IOException("Synthetic inaccessible source."); }
            if (InspectionFailure is { } failure) { throw failure; }
            AfterInspect?.Invoke();
            return this;
        }
        public Task<IKnowledgeSourceSelection> InspectSourceAsync(string selectedPath, KnowledgeSourceScope scope,
            KnowledgeSourceCaptureLimits limits, CancellationToken cancellationToken)
        {
            CaptureLimits = limits;
            return InspectSourceAsync(selectedPath, scope, cancellationToken);
        }
        public Task ValidateAsync(CancellationToken cancellationToken)
        {
            Validations++;
            if (Validations == ThrowValidationAt) { throw new InvalidDataException("Synthetic changed inventory."); }
            return Task.CompletedTask;
        }
        public Task<byte[]> ReadAsync(LocalFileMetadata exactItem, CancellationToken cancellationToken)
        {
            Reads++;
            if (ThrowRead) { throw new IOException("Synthetic read failure."); }
            CapturedBytes = Encoding.UTF8.GetBytes(Body);
            AfterRead?.Invoke();
            return Task.FromResult(CapturedBytes);
        }
        public void Dispose() => Disposed = true;
        public Task<IReadOnlyList<KnowledgeSource>> ListAsync(CancellationToken cancellationToken)
        {
            AfterList?.Invoke();
            return Task.FromResult(Listed ?? (IReadOnlyList<KnowledgeSource>)[Source()]);
        }
        public Task<KnowledgeSource> BeginRefreshAsync(KnowledgeSource exact, CancellationToken cancellationToken, bool automatic = false)
        {
            RefreshStarted = true;
            RefreshWasCancellable = cancellationToken.CanBeCanceled;
            var next = RefreshResult ?? exact with
            {
                State = automatic ? KnowledgeSourceState.AutomaticRefreshPending : KnowledgeSourceState.Unavailable,
                Version = exact.Version + 1,
            };
            if (automatic && Listed is { } listed) { Listed = listed.Select(item => item.Id == exact.Id ? next : item).ToArray(); }
            return Task.FromResult(next);
        }
        public Task<KnowledgeSource> PublishAsync(KnowledgeSource? expected, string name, KnowledgeSourceRevision snapshot,
            IReadOnlyList<ReadOnlyMemory<byte>> originalBytes, CancellationToken cancellationToken, Action? checkAutomaticAdmission = null)
        {
            checkAutomaticAdmission?.Invoke();
            if (ThrowPublish) { throw new IOException("Synthetic failed publication."); }
            ExpectedAtPublish = expected;
            Published = snapshot;
            BytesAtPublish = originalBytes[0].ToArray();
            AfterPublish?.Invoke();
            var result = new KnowledgeSource(snapshot.Review.SourceId,
                expected?.State == KnowledgeSourceState.AutomaticRefreshPending ? expected.Version + 1 : 1, name,
                snapshot.Review.Metadata, KnowledgeSourceState.Enabled, Time.GetUtcNow(), 100);
            if (expected?.State == KnowledgeSourceState.AutomaticRefreshPending && Listed is { } listed)
            { Listed = listed.Select(item => item.Id == result.Id ? result : item).ToArray(); }
            return Task.FromResult(result);
        }
        public Task<KnowledgeSourceRevision> ReadAsync(KnowledgeSource exact, CancellationToken cancellationToken)
        {
            AfterReadStore?.Invoke();
            return Task.FromResult(Published!);
        }
        public async Task DisableAsync(KnowledgeSource exact, CancellationToken cancellationToken)
        {
            if (DisableWait is not null) { await DisableWait; }
            Disabled = true;
        }
        public Task RemoveAsync(KnowledgeSource exact, CancellationToken cancellationToken) { Removed = true; return Task.CompletedTask; }
        public void Write(SecurityAuditEvent auditEvent)
        {
            Events.Add(auditEvent);
            if (Events.Count == ThrowAuditAt) { throw new IOException("Synthetic unavailable audit."); }
            AfterAudit?.Invoke(auditEvent);
        }
    }
}
