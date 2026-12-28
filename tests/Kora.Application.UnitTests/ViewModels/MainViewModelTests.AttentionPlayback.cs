using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Authorization;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SessionsListenReadsTheExactNotificationOnceAndKeepsItInSessions(bool interrupt)
    {
        var f = await CreateReadableResponseAsync();
        await f.RaiseActivatedTranscriptAsync("Kora, what can you do", 1);
        f.Voice.IsSpeechInterruptionAvailable = true;
        var inner = new SessionCommandStore(f);
        var request = new HostRequest(new(Guid.NewGuid()), inner.Session.Authority.SessionId, new(Guid.NewGuid()),
            RequestOrigin.LocalUi);
        var store = new AttentionPlaybackStore(inner)
        {
            Item = new(inner.Session, request.RequestId.Value, 2, SessionAttentionKind.Notice, 1),
            Content = new(request, "Private reminder."),
        };
        var sessions = new SessionWorkspaceService(store, new(f.HostStore), inner, NullLogger<SessionWorkspaceService>.Instance);
        f.ViewModel.BindSessionCommands(sessions);
        f.ViewModel.PublishForegroundConversationTarget(new(inner.Session, () => true));
        f.WindowActions.Clear();
        if (interrupt)
        {
            f.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            f.TextToSpeech.SpeakStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        async Task<string> Listen()
        {
            using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
            return await sessions.ActOnAttentionAsync(store.Item, SessionAttentionAction.Listen,
                RequestOrigin.LocalUi, static () => true, TestContext.Current.CancellationToken);
        }
        var listen = Listen();
        if (interrupt)
        {
            await f.TextToSpeech.SpeakStarted!.Task.WaitAsync(TestContext.Current.CancellationToken);
            f.WindowActions.Should().BeEmpty();
            await f.RunAsync("stop speaking");
        }
        (await listen).Should().Be(interrupt ? "Playback stopped. The item is still in Sessions."
            : "Playback finished. The item is still in Sessions.");
        f.TextToSpeech.SpokenText.Should().Be("Private reminder.");
        f.TextToSpeech.IsSpeaking.Should().BeFalse();
        store.ContentReads.Should().BeGreaterThan(1);
        if (!interrupt) { f.WindowActions.Should().BeEmpty(); }
        await f.ViewModel.DisposeAsync();
    }

    private sealed class AttentionPlaybackStore(SessionCommandStore inner) : ISessionWorkspaceStore, ISessionAttentionStore
    {
        private readonly ISessionWorkspaceStore workspace = inner;
        internal required SessionAttentionItem Item { get; init; }
        internal required SessionAttentionContent Content { get; init; }
        internal int ContentReads { get; private set; }

        public ValueTask<IReadOnlyList<SessionAttentionItem>> ReadAttentionAsync(CancellationToken token) =>
            ValueTask.FromResult<IReadOnlyList<SessionAttentionItem>>([Item]);
        public ValueTask<SessionAttentionContent> ReadAttentionContentAsync(SessionAttentionItem item, CancellationToken token)
        {
            item.Should().Be(Item);
            ContentReads++;
            return ValueTask.FromResult(Content);
        }
        public ValueTask<bool> RecordNoticeAsync(ModelTurnProvenance execution, HostRevision generation, string message,
            Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask RecordDeliveryAsync(ConversationMessage message, ReplyDelivery delivery, CancellationToken token) =>
            throw new NotSupportedException();
        public ValueTask<bool> ChangeAttentionAsync(HostRequest control, SessionAttentionItem item, SessionAttentionAction action,
            Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();

        public ValueTask<SessionDispositionPreview> PreviewDispositionAsync(HostId<SessionIdentity> session,
            HostRevision expectedGeneration, long expectedMetadataRevision, CancellationToken cancellationToken) =>
            workspace.PreviewDispositionAsync(session, expectedGeneration, expectedMetadataRevision, cancellationToken);
        public ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview,
            Func<bool> canControl, CancellationToken cancellationToken) =>
            workspace.DisposeSessionAsync(request, preview, canControl, cancellationToken);
        public ValueTask<HostTaskRecord> RecordControlIntentAsync(HostRequest request, CancellationToken cancellationToken) =>
            workspace.RecordControlIntentAsync(request, cancellationToken);
        public ValueTask<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit,
            CancellationToken cancellationToken) => workspace.ReadSessionsAsync(after, limit, cancellationToken);
        public ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit,
            CancellationToken cancellationToken) => workspace.ReadMetadataPageAsync(after, limit, cancellationToken);
        public ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session,
            CancellationToken cancellationToken) => workspace.ReadMetadataAsync(session, cancellationToken);
        public ValueTask<HostTaskObservation?> ReadTaskAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task,
            CancellationToken cancellationToken) => workspace.ReadTaskAsync(session, task, cancellationToken);
        public ValueTask<HostTaskObservation> CancelWaitingTaskAsync(HostRequest control, HostTaskCancellationTarget target,
            Func<bool> canControl, CancellationToken cancellationToken) =>
            workspace.CancelWaitingTaskAsync(control, target, canControl, cancellationToken);
        public ValueTask<SessionWorkspaceEntry> CreateNamedSessionAsync(HostRequest request, SessionName name,
            Func<bool> canControl, CancellationToken cancellationToken) =>
            workspace.CreateNamedSessionAsync(request, name, canControl, cancellationToken);
        public ValueTask<SessionWorkspaceEntry> RenameSessionAsync(HostRequest request, HostRevision expectedGeneration,
            long expectedMetadataRevision, SessionName name, Func<bool> canControl, CancellationToken cancellationToken) =>
            workspace.RenameSessionAsync(request, expectedGeneration, expectedMetadataRevision, name, canControl, cancellationToken);
        public ValueTask<SessionPage<HostQuestionRecord>> ReadQuestionPageAsync(HostId<SessionIdentity> session, Guid? after,
            int limit, CancellationToken cancellationToken) => workspace.ReadQuestionPageAsync(session, after, limit, cancellationToken);
        public ValueTask<SessionPage<HostTaskRecord>> ReadTaskPageAsync(HostId<SessionIdentity> session, Guid? after,
            int limit, CancellationToken cancellationToken) => workspace.ReadTaskPageAsync(session, after, limit, cancellationToken);
        public ValueTask<WorkSessionAuthorization> ChangeIdleLifecycleAsync(HostRequest request, HostRevision expectedGeneration,
            bool active, Func<bool> canControl, CancellationToken cancellationToken) =>
            workspace.ChangeIdleLifecycleAsync(request, expectedGeneration, active, canControl, cancellationToken);
    }
}
