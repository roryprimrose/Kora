using AwesomeAssertions;

using Kora.Application.Interaction;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Auditing;
using Kora.Application.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

namespace Kora.Application.UnitTests.Interaction;

[Collection("Host tracing")]
public sealed partial class ExactGrantsViewModelTests
{
    [Theory]
    [InlineData("origin")]
    [InlineData("invocation")]
    [InlineData("completed")]
    [InlineData("stopped")]
    [InlineData("declined")]
    [InlineData("session")]
    [InlineData("identity")]
    public async Task BatchAnswerAdmissionRefusesForeignOrRetiredHostDecision(string boundary)
    {
        await using var f = new Fixture();
        var exact = new ExactGrantBatch(Guid.NewGuid(), [f.Preview]);
        var request = HostRequest.Create(RequestOrigin.ActivatedVoice);
        if (boundary is "invocation") { request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid())); }
        DecisionAnswer answer;
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Application, HostOperation.Request))
        {
            answer = boundary is "session" ? DecisionAnswer.Capture(exact.PreviewId, new(Guid.NewGuid()), 0, RequestOrigin.LocalUi, true)
                : DecisionAnswer.CaptureHost(boundary is "identity" ? Guid.NewGuid() : exact.PreviewId, 0,
                    RequestOrigin.LocalUi, boundary is not "declined");
        }
        using var input = HostActivity.BeginRoot(boundary is "origin" ? HostRequest.Create(RequestOrigin.LocalUi) : request,
            HostActivityLayer.Application, HostOperation.Request);
        if (boundary is "completed") { input.Complete(HostOperationOutcome.Completed); }
        if (boundary is "stopped") { input.Activity!.Stop(); }
        var act = () => f.Control.RevokeBatchAnswerAsync(exact, answer, static () => true, f.Token);
        await act.Should().ThrowAsync<InvalidOperationException>();
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task StoppingInputCannotAuthorizeBatchFromItsLifecycleCallback()
    {
        await using var f = new Fixture();
        var exact = new ExactGrantBatch(Guid.NewGuid(), [f.Preview]);
        using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        var answer = DecisionAnswer.CaptureHost(exact.PreviewId, 0, RequestOrigin.LocalUi, true);
        var checkedCallback = false;
        using var listener = new System.Diagnostics.ActivityListener
        {
            ShouldListenTo = static source => source.Name is "Kora.Application",
            ActivityStopped = activity =>
            {
                if (!ReferenceEquals(activity, input.Activity)) { return; }
                checkedCallback = true;
                var commit = () => { _ = f.Control.RevokeBatchAnswerAsync(exact, answer, static () => true, f.Token); };
                commit.Should().Throw<InvalidOperationException>();
            },
        };
        System.Diagnostics.ActivitySource.AddActivityListener(listener);
        input.Activity!.Stop();
        checkedCallback.Should().BeTrue();
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task FreshNativeBatchAdmissionStillCommitsWithoutAmbientIntent()
    {
        await using var f = new Fixture();
        var exact = new ExactGrantBatch(Guid.NewGuid(), [f.Preview]);
        await f.Control.RevokeBatchAsync(exact, static () => true, f.Token);
        f.Store.Revokes.Should().Be(1);
        f.Store.Audit!.Initiator.Should().Be(SecurityAuditInitiator.LocalUser);
    }

    [Theory]
    [InlineData("stale")]
    [InlineData("ineligible")]
    [InlineData("busy")]
    public async Task BatchVoiceReviewCannotPresentOrAuthorizeAfterAdmissionLoss(string boundary)
    {
        await using var f = new Fixture();
        f.State.CaptureBatchVoicePreview().Should().BeNull();
        await f.State.RefreshAsync(f.Token);
        f.State.SetBatchSelection([f.Preview]);
        await f.State.PreviewBatchAsync(f.Token);
        var exact = f.State.CaptureBatchVoicePreview()!;
        void Check()
        {
            var complete = () => f.State.CompleteBatchVoiceReview(exact, () => boundary is not "ineligible");
            complete.Should().Throw<InvalidOperationException>();
            var answer = () => { _ = f.State.AnswerBatchVoiceAsync(exact, true, () => boundary is not "ineligible", f.Token); };
            answer.Should().Throw<InvalidOperationException>();
        }
        using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        if (boundary is "stale")
        {
            f.State.SetBatchSelection([]);
            var read = () => f.State.BatchVoiceReadback(exact);
            read.Should().Throw<InvalidOperationException>();
            Check();
        }
        else if (boundary is "busy")
        {
            f.Store.BeforePreview = () => { f.State.CaptureBatchVoicePreview().Should().BeNull(); Check(); };
            await f.State.PreviewBatchAsync(f.Token);
        }
        else { Check(); }
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task VoiceBatchAnswerCannotRelabelNativeInputAndNativeAnswerKeepsItsChannel()
    {
        await using var f = new Fixture();
        await f.State.RefreshAsync(f.Token);
        f.State.SetBatchSelection([f.Preview]);
        await f.State.PreviewBatchAsync(f.Token);
        var exact = f.State.CaptureBatchVoicePreview()!;
        f.State.CompleteBatchVoiceReview(exact, static () => true);
        using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        var voice = () => { _ = f.State.AnswerBatchVoiceAsync(exact, true, static () => true, f.Token); };
        voice.Should().Throw<InvalidOperationException>();
        await f.State.RevokeBatchAsync(f.Token);
        f.Store.Audit!.Initiator.Should().Be(SecurityAuditInitiator.LocalUser);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task BatchVoiceReadbackBindsCompleteSelectionAndSymmetricAnswerChannel(bool voicePreview, bool voiceAnswer)
    {
        await using var f = new Fixture();
        var second = f.Preview with { Grant = f.Preview.Grant with { Id = new(Guid.NewGuid()), Scope = OperationGrantScope.Session } };
        f.Store.Additional = [second];
        await f.State.RefreshAsync(f.Token);
        f.State.SetBatchSelection([f.Preview, second]);
        using (HostActivity.BeginRoot(HostRequest.Create(voicePreview ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request))
        { await f.State.PreviewBatchAsync(f.Token); }
        var exact = f.State.CaptureBatchVoicePreview()!;
        f.State.BatchVoiceReadback(exact).Should().Contain("2 permission grants").And.Contain("Session: 1")
            .And.Contain("Perpetual: 1").And.Contain("BoundedRead").And.Contain("not stopped or rolled back")
            .And.NotContain(f.Preview.Grant.Id.Value.ToString("D")).And.NotContain(second.Grant.Id.Value.ToString("D"))
            .And.NotContain("bounded.read").And.NotContain("store");
        f.State.CompleteBatchVoiceReview(exact, static () => true);
        f.State.BatchReviewed.Should().BeFalse();
        f.State.CanRevokeBatch.Should().BeTrue();
        if (voiceAnswer)
        {
            using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Request);
            await f.State.AnswerBatchVoiceAsync(exact, true, static () => true, f.Token);
        }
        else { await f.State.RevokeBatchAsync(f.Token); }
        f.Store.Revokes.Should().Be(1);
        f.Store.Audit!.Initiator.Should().Be(voiceAnswer ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser);
        f.Store.RevokeRequest!.Origin.Should().Be(voiceAnswer ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        f.Store.Current!.Grant.Status.Should().Be(OperationGrantStatus.Revoked);
        f.Store.Additional[0].Grant.Status.Should().Be(OperationGrantStatus.Revoked);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("selection")]
    [InlineData("policy")]
    [InlineData("review")]
    [InlineData("conflict")]
    public async Task BatchVoiceNeverRevokesUnreviewedRetiredOrRejectedSelection(string boundary)
    {
        await using var f = new Fixture();
        await f.State.RefreshAsync(f.Token);
        f.State.SetBatchSelection([f.Preview]);
        await f.State.PreviewBatchAsync(f.Token);
        var exact = f.State.CaptureBatchVoicePreview()!;
        if (boundary is not "review") { f.State.CompleteBatchVoiceReview(exact, static () => true); }
        using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        if (boundary is "selection") { f.State.SetBatchSelection([]); }
        if (boundary is "policy")
        {
            f.Access.ControlRevision++;
            f.State.CaptureBatchVoicePreview().Should().BeNull();
        }
        if (boundary is "conflict") { f.Store.Conflict = true; }
        var answer = () => f.State.AnswerBatchVoiceAsync(exact, boundary is not "cancel", static () => true, f.Token);
        if (boundary is "cancel" or "conflict") { await answer(); }
        else { await answer.Should().ThrowAsync<InvalidOperationException>(); }
        f.Store.Revokes.Should().Be(0);
        f.Store.Current!.Grant.Should().Be(f.Preview.Grant);
    }

    [Theory]
    [InlineData(OperationGrantScope.Once)]
    [InlineData(OperationGrantScope.Session)]
    [InlineData(OperationGrantScope.Perpetual)]
    public async Task VoicePreviewNamesLifetimeAndSingleGrantAndKeepsTypedAudit(OperationGrantScope scope)
    {
        await using var f = new Fixture();
        f.Store.Current = f.Preview with { Grant = f.Preview.Grant with { Scope = scope } };
        await f.InspectAsync();
        var exact = f.State.CaptureVoicePreview()!;
        f.State.VoiceReadback(exact).Should().Contain(exact.Grant.Id.Value.ToString("D"))
            .And.Contain(scope == OperationGrantScope.Perpetual ? "Always" : scope == OperationGrantScope.Session ? "This session" : "Once");
        using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        await f.State.RevokeVoiceAsync(exact, static () => true, f.Token);
        f.Store.Revokes.Should().Be(1);
        f.Store.Audit!.Initiator.Should().Be(SecurityAuditInitiator.VoiceCommand);
        f.State.CaptureVoicePreview().Should().BeNull();
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.HostSystem)]
    public async Task VoiceControlCannotConvertAnotherOrigin(RequestOrigin origin)
    {
        await using var f = new Fixture();
        using var input = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Application, HostOperation.Request);
        var revoke = () => f.Control.RevokeVoiceAsync(f.Preview, static () => true, f.Token);
        await revoke.Should().ThrowAsync<InvalidOperationException>();
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoiceControlRejectsCompletedOrInvokedInputAndCannotEnterDuringAnOwnedRead(bool invocation)
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        var request = HostRequest.Create(RequestOrigin.ActivatedVoice);
        if (invocation) { request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid())); }
        using var input = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        if (!invocation) { input.Complete(HostOperationOutcome.Completed); }
        var revoke = () => f.Control.RevokeVoiceAsync(f.Preview, static () => true, f.Token);
        await revoke.Should().ThrowAsync<InvalidOperationException>();
        var observedBusy = false;
        f.Store.BeforeRead = () =>
        {
            observedBusy = true;
            f.State.Busy.Should().BeTrue();
            f.State.CaptureVoicePreview().Should().BeNull();
            var nested = () => { _ = f.State.RevokeVoiceAsync(f.Preview, static () => true, f.Token); };
            nested.Should().Throw<InvalidOperationException>();
        };
        await f.State.InspectAsync(f.Token);
        observedBusy.Should().BeTrue();
        f.Store.Revokes.Should().Be(0);
    }

    [Fact]
    public async Task RetiredOrUninspectedVoicePreviewCannotGenerateReadbackOrAuthority()
    {
        await using var f = new Fixture();
        f.State.CaptureVoicePreview().Should().BeNull();
        var readback = () => f.State.VoiceReadback(f.Preview);
        readback.Should().Throw<InvalidOperationException>();
        var revoke = () => f.State.RevokeVoiceAsync(f.Preview, static () => true, f.Token);
        await revoke.Should().ThrowAsync<InvalidOperationException>();
        await f.InspectAsync();
        f.State.IsVoicePreviewCurrent(f.Preview).Should().BeTrue();
        f.Access.CanInspect = false;
        f.State.CaptureVoicePreview().Should().BeNull();
        f.Access.CanInspect = true;
        var denied = () => f.State.RevokeVoiceAsync(f.Preview, static () => false, f.Token);
        await denied.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task AutomaticManagedScopeKeepsItsOwnExactPolicyWithoutFollowingSelectedConversation()
    {
        await using var f = new Fixture(managementView: true, managementSession: new(Guid.NewGuid()), automatic: true);
        using (HostActivity.BeginRoot(new(new(Guid.NewGuid()), f.PermissionStore!.Subject.SessionId,
            new(Guid.NewGuid()), RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Policy))
        {
            await f.InspectAsync();
        }
        f.PermissionTarget = null;
        f.State.CanRevoke.Should().BeTrue();
        await f.State.RevokeAsync(f.Token);
        f.PermissionStore.Audits.Should().ContainSingle().Which.Policy.SessionId.Should().Be(f.PermissionStore.Subject.SessionId);
        f.Store.Revokes.Should().Be(1);
    }

    [Fact]
    public async Task MissingCurrentConversationNeverSuppliesAutomaticGrantManagementAuthority()
    {
        await using var f = new Fixture(automatic: true);
        f.PermissionTarget = null;
        await f.InspectAsync();
        f.State.CanRevoke.Should().BeFalse();
        f.PermissionStore!.Audits.Should().BeEmpty();
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData("single")]
    [InlineData("batch")]
    [InlineData("audit-failure")]
    [InlineData("policy")]
    [InlineData("control-intent-policy")]
    [InlineData("target")]
    public async Task AutomaticGrantManagementSkipsConfirmationButRevalidatesAtActualControl(string operation)
    {
        await using var f = new Fixture(automatic: true);
        await f.InspectAsync();
        f.State.Reviewed.Should().BeFalse();
        f.State.CanRevoke.Should().BeTrue();
        if (operation is "batch")
        {
            f.State.SetBatchSelection([f.Preview]);
            await f.State.PreviewBatchAsync(f.Token);
            f.State.BatchReviewed.Should().BeFalse();
            f.State.CanRevokeBatch.Should().BeTrue();
            await f.State.RevokeBatchAsync(f.Token);
        }
        else
        {
            f.PermissionStore!.FailAudit = operation is "audit-failure";
            if (operation is "policy")
            { f.PermissionStore.AfterAudit = () => f.PermissionStore.Policy = f.PermissionStore.Policy with { Revision = new(3) }; }
            if (operation is "control-intent-policy")
            { f.Intents.BeforeCommit = _ => f.PermissionStore.Policy = f.PermissionStore.Policy with { Revision = new(3) }; }
            if (operation is "target") { f.PermissionTarget = null; }
            var revoke = () => f.State.RevokeAsync(f.Token);
            if (operation is "single") { await revoke(); }
            else { await revoke.Should().ThrowAsync<Exception>(); }
        }
        if (operation is "single" or "batch")
        {
            f.Store.Revokes.Should().Be(1);
            var audit = f.PermissionStore!.Audits.Should().ContainSingle().Subject;
            audit.ActionId.Should().Be(operation is "single" ? "grant.revoke" : "grant.revoke-batch");
            audit.Policy.Level.Should().Be(SessionPermissionLevel.ApproveAll);
            audit.GrantsEvaluated.Should().BeFalse();
            audit.ContentDigest.Should().HaveLength(64);
        }
        else { f.Store.Revokes.Should().Be(0); }
    }

    [Fact]
    public async Task NativeExplicitCompleteBatchRequiresSeparateConfirmationAndRetainsAllReadbackRevisions()
    {
        await using var f = new Fixture();
        var second = f.Preview with { Grant = f.Preview.Grant with { Id = new(Guid.NewGuid()) } };
        f.Store.Additional = [second];
        await f.State.RefreshAsync(f.Token);
        f.State.SetBatchSelection([f.Preview, second]);
        f.State.PreviewBatchCommand.CanExecute(null).Should().BeTrue();
        f.State.BatchReviewed = true;
        f.State.CanRevokeBatch.Should().BeFalse();
        await f.State.PreviewBatchCommand.ExecuteAsync();
        f.State.BatchReviewed.Should().BeFalse();
        f.State.BatchInspection.Should().Contain(f.Preview.Grant.Id.Value.ToString("D"))
            .And.Contain(second.Grant.Id.Value.ToString("D")).And.Contain("revision: 1")
            .And.Contain("Perpetual").And.Contain("bounded.read").And.Contain("Active");
        f.State.CanRevokeBatch.Should().BeFalse();
        f.State.BatchReviewed = true;
        f.State.CanRevokeBatch.Should().BeTrue();
        await f.State.RevokeBatchCommand.ExecuteAsync();
        f.State.Message.Should().Contain("ALL selected IDs").And.Contain("unknown");
        f.Store.Current!.Grant.Revision.Value.Should().Be(2);
        f.Store.Additional[0].Grant.Revision.Value.Should().Be(2);
        f.Store.RevokeRequest!.SessionId.Should().NotBe(f.Preview.Grant.ApprovedProposal.Request.SessionId);
        f.Store.CapturedAdmission!().Should().BeFalse();
        f.State.BatchReviewed.Should().BeFalse();
        f.State.CanRevokeBatch.Should().BeFalse();
        f.State.BatchInspection.Should().Contain("Select explicit");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public async Task BatchPreviewAndConfirmationAreRetiredBySelectionReorderPageControlPrivacyAndClose(int change)
    {
        await using var f = new Fixture();
        var second = f.Preview with { Grant = f.Preview.Grant with { Id = new(Guid.NewGuid()) } };
        f.Store.Additional = [second];
        await f.State.RefreshAsync(f.Token);
        f.State.SetBatchSelection([f.Preview, second]);
        await f.State.PreviewBatchAsync(f.Token);
        f.State.BatchReviewed = true;
        if (change == 0) { f.State.SetBatchSelection([second, f.Preview]); }
        else if (change == 1) { await f.State.RefreshAsync(f.Token); }
        else if (change == 2) { f.Access.ControlRevision++; f.State.SynchronizeAuthority(); }
        else if (change == 3) { f.Eligible = false; f.State.SynchronizeAuthority(); }
        else if (change == 4) { f.Access.CanInspect = false; f.State.SynchronizeAuthority(); }
        else if (change == 5) { f.State.Dispose(); }
        else { f.Access.CanControl = false; f.State.SynchronizeAuthority(); }
        f.State.BatchReviewed.Should().BeFalse();
        f.State.BatchInspection.Should().Contain("Select explicit");
        f.State.CanRevokeBatch.Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task BatchLatePreviewNeverPresentsPrivateOutputOrRetainsConfirmation(int change)
    {
        await using var f = new Fixture();
        await f.State.RefreshAsync(f.Token);
        f.State.SetBatchSelection([f.Preview]);
        using var cancel = new CancellationTokenSource();
        f.Store.BeforePreview = () =>
        {
            if (change == 0) { f.State.SetBatchSelection([]); }
            else if (change == 1) { f.Access.ControlRevision++; }
            else if (change == 2) { f.Access.CanControl = false; }
            else if (change == 3) { f.State.Dispose(); }
            else { cancel.Cancel(); }
        };
        var preview = () => f.State.PreviewBatchAsync(cancel.Token);
        await preview.Should().ThrowAsync<Exception>();
        f.State.BatchInspection.Should().Contain("Select explicit");
        f.State.BatchReviewed.Should().BeFalse();
    }

    [Fact]
    public async Task BatchSelectionRejectsForeignDuplicateOverBoundEmptyAndUnreviewedInputs()
    {
        await using var f = new Fixture();
        f.State.SynchronizeAuthority();
        await f.State.RefreshAsync(f.Token);
        var foreign = () => f.State.SetBatchSelection([f.Preview with { StoreIdentity = "foreign" }]);
        foreign.Should().Throw<InvalidOperationException>();
        var duplicate = () => f.State.SetBatchSelection([f.Preview, f.Preview]);
        duplicate.Should().Throw<InvalidOperationException>();
        var overBound = () => f.State.SetBatchSelection(Enumerable.Repeat(f.Preview, 51));
        overBound.Should().Throw<InvalidOperationException>();
        var empty = () => f.State.PreviewBatchAsync(f.Token);
        await empty.Should().ThrowAsync<InvalidDataException>();
        var unreviewed = () => f.State.RevokeBatchAsync(f.Token);
        await unreviewed.Should().ThrowAsync<InvalidOperationException>();
        f.State.SetBatchSelection([f.Preview]);
        await f.State.PreviewBatchAsync(f.Token);
        f.State.SynchronizeAuthority();
        f.State.BatchInspection.Should().Contain("Batch preview ID");
        f.State.ReportFailure(new IOException("sensitive"));
        f.State.BatchInspection.Should().Contain("Select explicit");
        f.State.BatchReviewed.Should().BeFalse();
    }

    [Fact]
    public async Task ChangedCompletePreviewIsRefusedInsteadOfAdoptingDifferentSelectedAuthority()
    {
        await using var f = new Fixture();
        await f.State.RefreshAsync(f.Token);
        f.State.SetBatchSelection([f.Preview]);
        f.Store.PreviewResult = new(Guid.NewGuid(),
            [f.Preview with { Grant = f.Preview.Grant with { Id = new(Guid.NewGuid()) } }]);
        var preview = () => f.State.PreviewBatchAsync(f.Token);
        await preview.Should().ThrowAsync<InvalidDataException>();
        f.State.BatchInspection.Should().Contain("Select explicit");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task BatchAuthorizationRequiresExactStoreNativeOriginAndSameHostResolvedRequest(int unavailable)
    {
        await using var f = new Fixture();
        var request = HostRequest.Create(unavailable == 1 ? RequestOrigin.HostSystem : RequestOrigin.LocalUi);
        var activityRequest = unavailable == 2 ? HostRequest.Create(RequestOrigin.LocalUi) : request;
        using var activity = HostActivity.BeginRoot(activityRequest, HostActivityLayer.Application, HostOperation.Request);
        var authorization = unavailable == 0 ? f.Tracing.Authorization : f.Authorization;
        var action = () => authorization.RevokeExactBatchAsync(request, new(1),
            new(Guid.NewGuid(), [f.Preview]), static () => true, f.Token).AsTask();
        await action.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task BatchAuthorizationCancellationTerminatesAuditAndRevokesNothing()
    {
        await using var f = new Fixture();
        await f.State.RefreshAsync(f.Token);
        f.State.SetBatchSelection([f.Preview]);
        await f.State.PreviewBatchAsync(f.Token);
        f.State.BatchReviewed = true;
        f.Store.RevokeFailure = new OperationCanceledException();
        var revoke = () => f.State.RevokeBatchAsync(f.Token);
        await revoke.Should().ThrowAsync<OperationCanceledException>();
        f.Store.Current.Should().Be(f.Preview);
        f.Store.Revokes.Should().Be(0);
        HostActivity.Current.Should().BeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task BatchMutationAdmissionAndUncertainReadbackNeverClaimPartialSuccessOrRollback(int failure)
    {
        await using var f = new Fixture();
        await f.State.RefreshAsync(f.Token);
        f.State.SetBatchSelection([f.Preview]);
        await f.State.PreviewBatchAsync(f.Token);
        f.State.BatchReviewed = true;
        if (failure == 0) { f.Store.BeforeRevoke = () => f.State.SetBatchSelection([]); }
        else if (failure == 1) { f.Store.AfterRevoke = () => f.Eligible = false; }
        else if (failure == 2) { f.Store.AfterRevoke = () => f.Store.ReadFailure = new IOException("read unavailable"); }
        else if (failure == 3) { f.Store.BatchResult = new(HostInteractionOutcome.Revoked, "bad-receipt", []); }
        else if (failure == 4) { f.Store.BatchResult = new(HostInteractionOutcome.Conflict, "bad-receipt", [f.Preview.Grant]); }
        else { f.Store.AfterRevoke = () => f.Store.Current = f.Preview; }
        var revoke = () => f.State.RevokeBatchAsync(f.Token);
        await revoke.Should().ThrowAsync<Exception>();
        f.State.Message.Should().NotContain("ALL selected IDs");
    }

    [Fact]
    public async Task BatchConflictReportsNoRevocationsAndAmbientRequestCannotSupplyBatchControl()
    {
        await using var f = new Fixture();
        await f.State.RefreshAsync(f.Token);
        f.State.SetBatchSelection([f.Preview]);
        await f.State.PreviewBatchAsync(f.Token);
        f.State.BatchReviewed = true;
        f.Store.Conflict = true;
        await f.State.RevokeBatchAsync(f.Token);
        f.State.Message.Should().Contain("NONE revoked");
        var batch = new ExactGrantBatch(Guid.NewGuid(), [f.Preview]);
        using var ambient = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Application, HostOperation.Request);
        var revoke = () => f.Control.RevokeBatchAsync(batch, static () => true, f.Token);
        await revoke.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task PassiveNativeListAndCurrentInspectionRequireNoIntentOrExecutionAndDisplayTruthfulSafeMetadata()
    {
        await using var f = new Fixture();
        f.State.RefreshCommand.CanExecute(null).Should().BeTrue();
        f.State.Reviewed = true;
        f.State.CanRevoke.Should().BeFalse();
        await f.State.RefreshCommand.ExecuteAsync();
        f.State.Records.Should().ContainSingle().Which.Should().Be(f.Preview);
        f.State.Message.Should().Contain("No more");
        f.State.Selected = f.Preview;
        f.State.Selected = f.Preview;
        f.State.InspectCommand.CanExecute(null).Should().BeTrue();
        await f.State.InspectCommand.ExecuteAsync();
        f.State.Inspection.Should().Contain(f.Preview.Grant.Id.Value.ToString("D"));
        f.State.Inspection.Should().Contain("Current applicability and running-work status are unknown");
        f.State.Inspection.Should().Contain("Definition SHA-256");
        f.State.Inspection.Should().Contain("not recorded");
        f.State.CanRevoke.Should().BeFalse();
        f.State.Reviewed = true;
        f.State.CanRevoke.Should().BeTrue();
        f.Eligible = false;
        f.State.CanRevoke.Should().BeFalse();
        f.Eligible = true;
        f.Access.CanControl = false;
        f.State.CanRevoke.Should().BeFalse();
        f.Access.CanControl = true;
        f.Intents.Tasks.Should().BeEmpty();
        f.State.RevokeCommand.CanExecute(null).Should().BeTrue();
        await f.State.RevokeCommand.ExecuteAsync();
        f.State.Message.Should().Contain("committed and read back").And.Contain("unknown");
        f.Store.Current!.Grant.Status.Should().Be(OperationGrantStatus.Revoked);
        f.Store.RevokeRequest!.SessionId.Should().NotBe(f.Preview.Grant.ApprovedProposal.Request.SessionId);
        f.Store.Audit!.ApprovalId.Should().Be(f.Preview.Grant.Id.Value);
        f.Store.CapturedAdmission!().Should().BeFalse();
        f.State.CanRevoke.Should().BeFalse();
        await f.State.RefreshAsync(f.Token);
        f.State.Selected = f.Store.Current;
        await f.State.InspectAsync(f.Token);
        f.State.Inspection.Should().Contain("explicit-user-revocation");
        f.State.Reviewed = true;
        f.State.CanRevoke.Should().BeFalse();
        await f.State.RefreshAsync(f.Token);
        f.State.Inspection.Should().Contain("Select one");
        f.State.InspectCommand.CanExecute(null).Should().BeFalse();
        f.State.NextCommand.CanExecute(null).Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task OriginObservationsAndUseMetadataAreDisplayedWithoutInferringApplicability(int observation)
    {
        await using var f = new Fixture();
        var session = observation == 0 ? null : new WorkSessionAuthorization(
            f.Preview.Grant.ApprovedProposal.Request.SessionId, new(2), observation == 1);
        f.Store.Current = f.Preview with
        {
            OriginSession = session,
            OriginSessionRemoved = observation == 3,
            Grant = f.Preview.Grant with { UseCount = 1, LastUsedAt = DateTimeOffset.UnixEpoch },
        };
        await f.InspectAsync();
        f.State.Inspection.Should().Contain(observation switch { 0 => "unavailable", 1 => "Active", 2 => "Done", _ => "removed" });
        f.State.Inspection.Should().Contain("Use count: 1").And.Contain("1970");
        f.State.Reviewed = true;
        f.State.Selected = null;
        f.State.CanRevoke.Should().BeFalse();
        f.State.Inspection.Should().Contain("Select one");
    }

    [Fact]
    public async Task PaginationConflictAndMissingCurrentRecordAreExplicit()
    {
        await using var f = new Fixture();
        f.Store.Next = new("store", 1, new string('a', 64), f.Preview.Grant.Id.Value);
        await f.State.RefreshAsync(f.Token);
        f.State.NextCommand.CanExecute(null).Should().BeTrue();
        f.State.Message.Should().Contain("Next");
        await f.State.NextCommand.ExecuteAsync();
        f.Store.Next = null;
        await f.State.NextAsync(f.Token);
        var absentNext = () => f.State.NextAsync(f.Token);
        await absentNext.Should().ThrowAsync<InvalidOperationException>();
        await f.InspectAsync();
        f.Store.Conflict = true;
        f.State.Reviewed = true;
        await f.State.RevokeAsync(f.Token);
        f.State.Message.Should().Contain("stale");
        f.Store.Current = null;
        f.State.Selected = f.Preview;
        await f.State.InspectAsync(f.Token);
        f.State.Message.Should().Contain("unavailable");
        var noReview = () => f.State.RevokeAsync(f.Token);
        await noReview.Should().ThrowAsync<InvalidOperationException>();
        f.State.Selected = null;
        var noSelection = () => f.State.InspectAsync(f.Token);
        await noSelection.Should().ThrowAsync<InvalidOperationException>();
        f.State.Busy.Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ReadsRejectSelectionHostPrivacyRevisionAndLateCloseChanges(int change)
    {
        await using var f = new Fixture();
        f.Store.BeforePage = () =>
        {
            if (change == 0) { f.State.Selected = f.Preview; }
            else if (change == 1) { f.Eligible = false; }
            else if (change == 2) { f.Access.ControlRevision++; }
            else { f.State.Dispose(); }
        };
        var read = () => f.State.RefreshAsync(f.Token);
        await read.Should().ThrowAsync<Exception>();
        f.State.Records.Should().BeEmpty();
        f.State.Busy.Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task InspectDiscardsChangedSelectionPrivacyOwnershipAndReadCancellation(int change)
    {
        await using var f = new Fixture();
        await f.State.RefreshAsync(f.Token);
        f.State.Selected = f.Preview;
        using var cancellation = new CancellationTokenSource();
        f.Store.BeforeRead = () =>
        {
            if (change == 0) { f.State.Selected = null; }
            else if (change == 1) { f.Access.CanInspect = false; }
            else if (change == 2) { f.Eligible = false; }
            else { cancellation.Cancel(); }
        };
        var inspect = () => f.State.InspectAsync(cancellation.Token);
        await inspect.Should().ThrowAsync<Exception>();
        f.State.Inspection.Should().Contain("Select one");
        f.State.Reviewed.Should().BeFalse();
    }

    [Fact]
    public async Task BusyCancelledDisposedAndDeniedAdmissionNeverStartAnotherReadOrMutation()
    {
        await using var f = new Fixture();
        f.Eligible = false;
        var read = () => f.State.RefreshAsync(f.Token);
        await read.Should().ThrowAsync<InvalidOperationException>();
        f.Eligible = true;
        f.Access.CanInspect = false;
        await read.Should().ThrowAsync<InvalidOperationException>();
        f.Access.CanInspect = true;
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var cancelled = () => f.State.RefreshAsync(cancellation.Token);
        await cancelled.Should().ThrowAsync<OperationCanceledException>();
        var pending = new TaskCompletionSource<ExactGrantPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Store.PendingPage = pending.Task;
        var running = f.State.RefreshAsync(f.Token);
        await read.Should().ThrowAsync<InvalidOperationException>();
        f.State.RefreshCommand.CanExecute(null).Should().BeFalse();
        f.State.Dispose();
        f.State.Dispose();
        f.State.CanRevoke.Should().BeFalse();
        pending.SetResult(new([f.Preview], null));
        var late = () => running;
        await late.Should().ThrowAsync<OperationCanceledException>();
        await read.Should().ThrowAsync<ObjectDisposedException>();
        f.State.ReportFailure(new IOException("safe test failure"));
        f.State.Message.Should().Contain("Closed");
        f.State.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ExactRevocationRevalidatesControlSelectionReviewAndPrivacyAtCommit(int change)
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        f.State.Reviewed = true;
        f.Store.BeforeRevoke = () =>
        {
            if (change == 0) { f.Access.CanControl = false; }
            else if (change == 1) { f.State.Selected = null; }
            else if (change == 2) { f.State.Reviewed = false; }
            else if (change == 3) { f.Eligible = false; }
            else { f.Access.ControlRevision++; }
        };
        var revoke = () => f.State.RevokeAsync(f.Token);
        await revoke.Should().ThrowAsync<InvalidOperationException>();
        f.Store.Revokes.Should().Be(0);
        f.Store.Current!.Grant.Status.Should().Be(OperationGrantStatus.Active);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task PostCommitReadbackLossIsUncertainRecoveryNeverFalseRollbackOrLateSuccess(int failure)
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        f.State.Reviewed = true;
        f.Store.AfterRevoke = () =>
        {
            if (failure == 0) { f.Eligible = false; }
            else if (failure == 1) { f.Store.Current = null; }
            else if (failure == 2) { f.Store.ReadFailure = new OperationCanceledException(); }
            else { f.Store.BeforeRead = () => f.State.Reviewed = false; }
        };
        var revoke = () => f.State.RevokeAsync(f.Token);
        await revoke.Should().ThrowAsync<IOException>();
        f.Store.Revokes.Should().Be(1);
        f.State.ReportFailure(new IOException());
        f.State.Message.Should().Contain("No success or rollback");
        f.State.Records.Should().BeEmpty();
        f.State.Reviewed.Should().BeFalse();
        f.Store.AfterRevoke = null;
        f.Store.BeforeRead = null;
        f.Store.ReadFailure = null;
        f.Eligible = true;
        var retry = () => f.Control.RevokeAsync(f.Preview, static () => true, f.Token);
        await retry.Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task StorageMalformedAndCancelledMutationsHaveExplicitFailureHandling(int failure)
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        f.State.Reviewed = true;
        f.Store.RevokeFailure = failure switch { 0 => new IOException(), 1 => new InvalidDataException(), _ => new OperationCanceledException() };
        var revoke = () => f.State.RevokeCommand.ExecuteAsync();
        await revoke.Should().ThrowAsync<Exception>();
        f.State.ReportFailure(f.Store.RevokeFailure!);
        f.State.Message.Should().Contain("No success or rollback");
        f.State.RevokeCommand.CanExecute(null).Should().BeFalse();
        f.Store.Revokes.Should().Be(0);
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    [InlineData(RequestOrigin.HostSystem)]
    public async Task AmbientUserModelOrHostSystemRequestsCannotSupplyNativeControlAuthority(RequestOrigin origin)
    {
        await using var f = new Fixture();
        using var ambient = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Application, HostOperation.Request);
        var revoke = () => f.Control.RevokeAsync(f.Preview, static () => true, f.Token);
        await revoke.Should().ThrowAsync<InvalidOperationException>();
        f.Intents.Tasks.Should().BeEmpty();
    }

    [Fact]
    public async Task HostAuthorizationRejectsMissingPersistenceWrongOriginAndForeignHostRequest()
    {
        await using var f = new Fixture();
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        using var host = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var unsupported = new HostAuthorizationService(f.Tracing.Store, TimeProvider.System);
        var rejected = () => unsupported.RevokeExactAsync(request, new(1), f.Preview, static () => true, f.Token).AsTask();
        await rejected.Should().ThrowAsync<InvalidOperationException>();
        var wrongOrigin = () => f.Authorization.RevokeExactAsync(HostRequest.Create(RequestOrigin.HostSystem), new(1), f.Preview, static () => true, f.Token).AsTask();
        await wrongOrigin.Should().ThrowAsync<InvalidOperationException>();
        var foreign = () => f.Authorization.RevokeExactAsync(request with { }, new(1), f.Preview, static () => true, f.Token).AsTask();
        await foreign.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task LateReceiptAfterTaskOutcomeCannotPublishARevokeSuccess()
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        f.State.Reviewed = true;
        f.Intents.BeforeCommit = record =>
        {
            if (record.IsTerminal && f.Store.Revokes == 1) { f.Access.CanControl = false; }
        };
        var revoke = () => f.State.RevokeAsync(f.Token);
        await revoke.Should().ThrowAsync<InvalidOperationException>();
        f.State.Message.Should().NotContain("committed and read back");
    }

    [Fact]
    public async Task ChangedControlEpochCannotReuseAnInspectionEvenAfterOwnershipAppearsAvailableAgain()
    {
        await using var f = new Fixture();
        await f.InspectAsync();
        f.State.Reviewed = true;
        f.Access.ControlRevision++;
        f.State.CanRevoke.Should().BeFalse();
        var stale = () => f.State.RevokeAsync(f.Token);
        await stale.Should().ThrowAsync<InvalidOperationException>();
        f.Store.Revokes.Should().Be(0);
        await f.State.InspectAsync(f.Token);
        f.State.Reviewed.Should().BeFalse();
        f.State.Reviewed = true;
        f.State.CanRevoke.Should().BeTrue();
    }

    [Fact]
    public async Task FailureDiagnosticsContainOnlyFailureTypeAndNoPrivateExceptionBody()
    {
        var logger = new EnabledLogger();
        await using var f = new Fixture(logger);
        f.State.ReportFailure(new IOException("private-sensitive-body"));
        logger.Last.Should().Contain(nameof(IOException)).And.NotContain("private-sensitive-body");
        logger.Context.Should().NotBeNull();
        logger.Context!.Request.Origin.Should().Be(RequestOrigin.LocalUi);
        logger.Context.Outcome.Should().Be(HostOperationOutcome.Failed);
        HostActivity.Current.Should().BeNull();
    }

    private sealed class EnabledLogger : ILogger<ExactGrantsViewModel>
    {
        internal string? Last { get; private set; }
        internal HostActivity? Context { get; private set; }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Context = HostActivity.RequireCurrent();
            Last = formatter(state, exception);
        }
    }

    internal sealed class Access : ISessionWorkspaceAccess
    {
        public bool CanInspect { get; set; } = true;
        public bool CanControl { get; set; } = true;
        public long ControlRevision { get; set; } = 1;
    }

    internal sealed class Fixture : IAsyncDisposable
    {
        internal InteractionFixture Tracing { get; } = new();
        internal AudioControlTestStore Intents { get; } = new();
        internal Access Access { get; } = new();
        internal bool Eligible { get; set; } = true;
        internal bool UriEligible { get; set; } = true;
        internal CancellationToken Token => TestContext.Current.CancellationToken;
        internal ExactGrantInspection Preview { get; }
        internal ExactGrantTestStore Store { get; }
        internal HostAuthorizationService Authorization { get; }
        internal ExactGrantControlAdmission Control { get; }
        internal ExactGrantsViewModel State { get; }
        internal AutomaticControlStore? PermissionStore { get; }
        internal SessionWorkspaceEntry? PermissionTarget { get; set; }
        private readonly Func<SessionWorkspaceEntry?>? permissionReader;
        internal Fixture(ILogger<ExactGrantsViewModel>? logger = null, Kora.Core.Network.IPreapprovedUriConfiguration? uris = null,
            bool managementView = false, HostId<SessionIdentity>? managementSession = null, bool automatic = false)
        {
            var request = new HostRequest(new(Guid.NewGuid()), managementSession ?? new(Guid.NewGuid()), new(Guid.NewGuid()), RequestOrigin.LocalUi, new(Guid.NewGuid()));
            var grant = new OperationGrant(new(Guid.NewGuid()), new(1),
                new(request, new(Guid.NewGuid()), new(1), InteractionFixture.Binding(), HostOperationEffect.BoundedRead, DateTimeOffset.UnixEpoch),
                managementSession is null ? OperationGrantScope.Perpetual : OperationGrantScope.Session, new(1), RequestOrigin.LocalUi, DateTimeOffset.UnixEpoch);
            Preview = new("store", grant, new(request.SessionId, new(1), true), false);
            Store = new(Intents, Preview);
            Authorization = new(Store, TimeProvider.System);
            Control = new(Intents, Store, new(Intents), Authorization);
            SessionWorkspaceService? workspace = null;
            if (automatic)
            {
                PermissionStore = new(managementSession);
                workspace = new(PermissionStore, new(PermissionStore), Access, NullLogger<SessionWorkspaceService>.Instance);
                PermissionTarget = new(PermissionStore.Subject, null);
                permissionReader = () => PermissionTarget;
                workspace.BindPermissionControlTarget(permissionReader);
            }
            State = new(Store, Control, Access, () => Eligible, logger ?? NullLogger<ExactGrantsViewModel>.Instance,
                new(Store, uris), () => UriEligible, managementView, managementSession, workspace);
        }
        internal async Task InspectAsync()
        {
            await State.RefreshAsync(Token);
            State.Selected = Store.Current;
            await State.InspectAsync(Token);
        }
        public async ValueTask DisposeAsync()
        {
            State.Dispose();
            await Control.DisposeAsync();
            Tracing.Dispose();
        }

        internal sealed class AutomaticControlStore : AudioControlTestStore, ISessionPermissionStore
        {
            internal WorkSessionAuthorization Subject { get; }
            internal SessionPermissionPolicy Policy { get; set; }
            internal List<AutomaticApprovalAudit> Audits { get; } = [];
            internal bool FailAudit { get; set; }
            internal Action? AfterAudit { get; set; }
            internal AutomaticControlStore(HostId<SessionIdentity>? session = null)
            {
                Subject = new(session ?? new(Guid.NewGuid()), new(1), true);
                Policy = SessionPermissionPolicy.Default(Subject) with { Level = SessionPermissionLevel.ApproveAll };
            }
            public override ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken token) =>
                ValueTask.FromResult(new SessionWorkspaceEntry(Subject, null));
            public ValueTask<SessionPermissionPolicy> ReadSessionPermissionAsync(HostId<SessionIdentity> session, CancellationToken token) =>
                ValueTask.FromResult(Policy);
            public ValueTask<SessionPermissionPolicy> SetSessionPermissionAsync(HostRequest request, SessionPermissionPolicy expected,
                SessionPermissionLevel desired, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
            public ValueTask RecordAutomaticApprovalAsync(HostRequest request, SessionPermissionPolicy expected,
                AutomaticApprovalAudit details, Func<bool> admitted, CancellationToken token)
            {
                if (FailAudit) { throw new IOException("Synthetic control audit unavailable."); }
                if (expected != Policy || !admitted()) { throw new InvalidOperationException("Automatic control policy changed."); }
                details.Validate();
                Audits.Add(details);
                AfterAudit?.Invoke();
                return ValueTask.CompletedTask;
            }
        }
    }
}