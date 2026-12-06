using AwesomeAssertions;

using Kora.Core.Diagnostics;
using Kora.Core.Storage;
using Kora.Application.Hosting;
using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Hosting;
using Kora.Core.Configuration;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Hosting;

public sealed partial class SessionWorkspaceServiceTests
{
    [Theory]
    [InlineData(SessionRetentionApplyEffect.DeadlinesOnly)]
    [InlineData(SessionRetentionApplyEffect.Archive)]
    [InlineData(SessionRetentionApplyEffect.Delete)]
    public async Task VoiceRetentionNeedsConsumedReadbackAndSeparateSingleUseSameChannelDecision(SessionRetentionApplyEffect effect)
    {
        using var f = new ConversationOnlyFixture();
        await using var environment = new RetentionApplyEnvironment(f, effect);
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        var review = await environment.Apply.ReviewAsync(f.Retention, () => true, f.Token);
        f.RetentionApplyRequest.Should().BeNull();
        await environment.Apply.Invoking(s => s.ConfirmAsync(review, () => true, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.TaskWrites.Should().BeEmpty();
        environment.Apply.IsPending(review).Should().BeFalse();
        review = await environment.Apply.ReviewAsync(f.Retention, () => true, f.Token);
        environment.Apply.CompleteVoiceReadback(review);
        f.RetentionApplyRequest.Should().BeNull();
        var receipt = await environment.Apply.ConfirmAsync(review, () => true, f.Token);
        receipt.Effect.Should().Be(effect);
        f.RetentionApplyRequest!.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        f.RetentionApplyRequest.SessionId.Should().Be(f.Session.SessionId);
        environment.Apply.IsPending(review).Should().BeFalse();
        await environment.Apply.Invoking(s => s.ConfirmAsync(review, () => true, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData("native")]
    [InlineData("missing")]
    [InlineData("other-review")]
    [InlineData("control")]
    [InlineData("revision")]
    [InlineData("source")]
    [InlineData("policy")]
    public async Task RetentionReadbackCannotAdmitStaleForeignOrNonVoiceReview(string boundary)
    {
        using var f = new ConversationOnlyFixture();
        await using var environment = new RetentionApplyEnvironment(f, SessionRetentionApplyEffect.DeadlinesOnly);
        using var root = HostActivity.BeginRoot(HostRequest.Create(boundary is "native" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        var current = true;
        var review = await environment.Apply.ReviewAsync(f.Retention, () => current, f.Token);
        if (boundary is "missing") { environment.Apply.Discard(review); }
        if (boundary is "other-review") { review = review with { Id = Guid.NewGuid() }; }
        if (boundary is "control") { f.CanControl = false; }
        if (boundary is "revision") { f.AdvanceRevision(); }
        if (boundary is "source") { current = false; }
        if (boundary is "policy") { environment.Configuration.Observe(); }
        var readback = () => environment.Apply.CompleteVoiceReadback(review);
        readback.Should().Throw<InvalidOperationException>();
        f.TaskWrites.Should().BeEmpty();
        f.RetentionApplyRequest.Should().BeNull();
    }

    [Fact]
    public async Task NativeRetentionConfirmationKeepsOriginalUiAfterItsReviewActivityEnds()
    {
        using var f = new ConversationOnlyFixture();
        await using var environment = new RetentionApplyEnvironment(f, SessionRetentionApplyEffect.DeadlinesOnly);
        SessionRetentionApplyReview review;
        using (var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request))
        { review = await environment.Apply.ReviewAsync(f.Retention, () => true, f.Token); }
        HostActivity.HasScope.Should().BeFalse();
        f.RetentionApplyRequest.Should().BeNull();
        var receipt = await environment.Apply.ConfirmAsync(review, () => true, f.Token);
        receipt.Effect.Should().Be(SessionRetentionApplyEffect.DeadlinesOnly);
        f.RetentionApplyRequest!.Origin.Should().Be(RequestOrigin.LocalUi);
        f.RetentionApplyRequest.SessionId.Should().Be(f.Session.SessionId);
        environment.Apply.IsPending(review).Should().BeFalse();
    }

    [Fact]
    public async Task CompletedVoiceReadbackCannotRelabelItsReviewAsNativeConfirmation()
    {
        using var f = new ConversationOnlyFixture();
        await using var environment = new RetentionApplyEnvironment(f, SessionRetentionApplyEffect.DeadlinesOnly);
        SessionRetentionApplyReview review;
        using (var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request))
        {
            review = await environment.Apply.ReviewAsync(f.Retention, () => true, f.Token);
            environment.Apply.CompleteVoiceReadback(review);
        }
        using var native = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        await environment.Apply.Invoking(s => s.ConfirmAsync(review, () => true, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.TaskWrites.Should().BeEmpty();
    }

    [Fact]
    public async Task WorkspaceRetentionCannotBypassVoiceReadbackEvenWithAnAdmittedCallback()
    {
        using var f = new Fixture();
        using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        await f.Service.Invoking(s => s.ApplyReviewedRetentionAsync(null!, () => true, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.TaskWrites.Should().BeEmpty();
    }

    [Fact]
    public async Task MissingRetentionApplicationContractAndRevokedNativeAdmissionNeverCreateControlIntent()
    {
        using var f = new Fixture();
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        var unavailable = new Kora.Application.Hosting.SessionWorkspaceService(
            new Kora.Application.UnitTests.Configuration.AudioControlTestStore(), new(f), f, f.Logger);
        await unavailable.Invoking(s => s.ReviewRetentionApplyAsync(f.Session.SessionId, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
        await f.Service.Invoking(s => s.ApplyReviewedRetentionAsync(null!, () => false, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.TaskWrites.Should().BeEmpty();
    }

    [Fact]
    public async Task RetentionApplicationUsesExistingAttachmentRevocationAndJoinBeforeCommit()
    {
        using var f = new Fixture();
        var audit = new FileAudit();
        var action = FileAction(new FileCapture(), audit);
        await using var attachments = FileService(f, action, audit);
        f.Service.BindAttachmentLifecycle(attachments);
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        var before = f.Retention;
        var review = new SessionRetentionApplyReview(Guid.NewGuid(), before,
            before.State with { DeleteDue = DateTimeOffset.UnixEpoch }, Kora.Core.Configuration.SessionRetentionSettings.Default,
            1, new(Guid.NewGuid(), new(f.Session, null), "source", 0, 0, 0, 0), DateTimeOffset.UnixEpoch, "head", "source");
        var revoked = false;
        attachments.Revoked += _ => revoked = true;
        await f.Service.ApplyReviewedRetentionAsync(review, () => true, f.Token);
        revoked.Should().BeTrue();
        attachments.IsQuiescent.Should().BeTrue();
    }

    private partial class Fixture : ISessionRetentionApplyStore
    {
        internal SessionRetentionApplyReview? RetentionApplication { get; set; }
        internal HostRequest? RetentionApplyRequest { get; private set; }
        public ValueTask<SessionRetentionApplyReview> ReviewRetentionApplyAsync(Kora.Core.Hosting.HostId<Kora.Core.Hosting.SessionIdentity> session,
            CancellationToken token) => ValueTask.FromResult(RetentionApplication ?? throw new InvalidOperationException("No confirmed native review."));
        public ValueTask ValidateRetentionApplyAsync(SessionRetentionApplyReview review, CancellationToken token) => ValueTask.CompletedTask;
        public ValueTask<SessionRetentionApplyReceipt> ApplyReviewedRetentionAsync(Kora.Core.Hosting.HostRequest request,
            SessionRetentionApplyReview review, Func<bool> admitted, CancellationToken token) =>
            CaptureRetentionApplication(request, review);
        private ValueTask<SessionRetentionApplyReceipt> CaptureRetentionApplication(HostRequest request, SessionRetentionApplyReview review)
        {
            RetentionApplyRequest = request;
            return ValueTask.FromResult(new SessionRetentionApplyReceipt(review, review.Before, review.Effect));
        }
    }

    private sealed class RetentionApplyEnvironment : IAsyncDisposable
    {
        private readonly DiagnosticRetentionAdmission admission;
        private readonly SessionConversationService conversation;
        internal SessionRetentionConfigurationService Configuration { get; }
        internal SessionRetentionApplyService Apply { get; }
        internal RetentionApplyEnvironment(ConversationOnlyFixture f, SessionRetentionApplyEffect effect)
        {
            var store = new AudioControlTestStore();
            admission = new(store, store, new(store));
            var policy = new SessionRetentionPolicy();
            Configuration = new(new RetentionApplyPreferences(), policy, admission, new RetentionApplyAudit());
            Configuration.Observe();
            conversation = new(f, f, f.Service, f, new RetentionApplyNoModel(), TimeProvider.System,
                NullLogger<SessionConversationService>.Instance);
            Apply = new(f.Service, conversation, Configuration, f);
            var after = f.Retention.State;
            if (effect == SessionRetentionApplyEffect.Archive) { after = after with { ArchiveDue = DateTimeOffset.UnixEpoch }; }
            if (effect == SessionRetentionApplyEffect.Delete) { after = after with { DeleteDue = DateTimeOffset.UnixEpoch }; }
            f.RetentionApplication = new(Guid.NewGuid(), f.Retention, after, SessionRetentionSettings.Default,
                policy.Observe().Revision, new(Guid.NewGuid(), new(f.Session, null), "source", 0, 0, 0, 0),
                DateTimeOffset.UnixEpoch, "head", "snapshot");
        }
        public async ValueTask DisposeAsync() { await conversation.DisposeAsync(); await admission.DisposeAsync(); }
    }

    private sealed class RetentionApplyPreferences : ISessionRetentionPreferences
    {
        public SessionRetentionSettings? Load() => null;
        public SessionRetentionSettings? ReadBack() => null;
        public void BeginWrite() => throw new NotSupportedException();
        public void ConfirmWrite() => throw new NotSupportedException();
        public void Save(SessionRetentionSettings value) => throw new NotSupportedException();
        public void Reset() => throw new NotSupportedException();
    }

    private sealed class RetentionApplyAudit : ISecurityAuditLog
    {
        public void Write(SecurityAuditEvent auditEvent) => throw new InvalidOperationException("Apply-now cannot write preferences.");
    }

    private sealed class RetentionApplyNoModel : IModelTurnAdmission
    {
        public bool IsQuiescent => true;
        public Task<ModelTurnAdmission> AdmitAsync(ModelTurnChoice choice, ModelContextEnvelope context,
            ModelHandoffReview? review, CancellationToken token) => throw new InvalidOperationException("Apply-now cannot call a model.");
    }
}
