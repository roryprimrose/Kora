using System.Text.Json;

using Avalonia.Controls;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    private static Composition WithRetryProfile(InteractionStorageFixture f, FailedRetryAdapter adapter)
    {
        var profile = new ProviderProfileTuple(ProviderService.Local, new("account"), new(1), new("model"), new("effort"), new("window"));
        new LocalProviderProfilePreferences(f.Paths).Save(new(ProviderService.Local, [profile]));
        return new(f, adapter: adapter, localRequestCatalogue: new SessionsProviderProfileTests.Catalogue(f.Time));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeFailedRetryUsesTheOriginalModelOnceAcrossComposerChangesAndReopen(bool reopen)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new FailedRetryAdapter();
            const string body = "  original failed USER e\u0301\r\ninput  ";
            if (reopen)
            {
                await using (var initial = WithRetryProfile(f, adapter))
                {
                    var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
                    await initial.Conversation.SubmitAsync(target, body, static () => true, f.Token);
                }
                f.Reopen();
                await f.Store.InitializeAsync(f.Token);
            }
            await using var composed = WithRetryProfile(f, adapter);
            var model = composed.Model;
            await using var hosted = await OpenHostedActionAsync(model);
            var chat = hosted.Chat;
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                if (!reopen)
                {
                    model.ComposerBody = body;
                    ClickHostedAction(chat, "SubmitMessage");
                    await chat.Operation;
                    await WhenModelAsync(model, () => model.CanResumePendingConversation);
                }
                await model.ReadConversationAsync();
                var failed = model.ConversationMessages.Single();
                failed.Outcome.Should().Be(ModelTurnOutcome.QuotaExceeded);
                failed.Execution!.Selection.Should().Be(ModelProviderSelection.OllamaCandidate);
                model.ComposerBody = "unrelated unsent input must survive";
                await model.OpenChatModelsAsync();
                var next = model.ChatModelGroups.Single(group => group.Service == ProviderService.Local)
                    .Rows.Single(row => row.Model?.Id.Value is "model-next");
                model.OpenChatModelDetail(next);
                model.ChatDetailReasoning = model.ChatDetailReasonings.Single(item => item.Id.Value is "effort-next");
                model.ChatDetailContext = model.ChatDetailContexts.Single(item => item.Id.Value is "window-next");
                await model.ApplyChatDetailAsync();
                model.CloseChatModels();
                var changed = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
                changed.Desired.Model!.Value.Should().Be("model-next");
                var reread = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
                reread.Desired.Should().NotBeSameAs(changed.Desired);
                reread.Desired.Serialize().Should().Be(changed.Desired.Serialize());
                f.Count("conversation_messages").Should().Be(1);
                adapter.Calls.Should().Be(1);
                var source = model.ConversationMessages.Single();
                chat.UpdateLayout();
                chat.GetVisualDescendants().OfType<Button>().Where(button => ReferenceEquals(button.DataContext, source)
                    && button.IsEffectivelyVisible && button.Content is "Retry").Should().ContainSingle();
                await ClickMessageAction(chat, "RetryFailedMessage", source);
                model.HasNativeRetryReview.Should().BeFalse();
                adapter.Calls.Should().Be(2, model.ConversationStatus);
                adapter.Profiles[1].Should().Be(adapter.Profiles[0]);
                adapter.Profiles[1]!.Model.Value.Should().Be("model");
                SessionProviderProfileConfigurationService.SameProfile(changed,
                    await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token)).Should().BeTrue();
                await model.ReadConversationAsync();
                var answer = model.ConversationMessages.Should().ContainSingle().Which;
                answer.Body.Should().Be(body);
                answer.AssistantResponse!.Body.Should().Be("genuine new answer");
                answer.Request.SessionId.Should().Be(failed.Request.SessionId);
                answer.Request.Origin.Should().Be(failed.Request.Origin);
                answer.Request.TaskId.Should().NotBe(failed.Request.TaskId);
                answer.Request.RequestId.Should().NotBe(failed.Request.RequestId);
                (await f.Store.ReadConversationMessageAsync(failed.Request.SessionId, failed.Request.RequestId, f.Token))
                    .Should().Be(failed);
                await model.RetryFailedMessageAsync(source, static () => true);
                adapter.Calls.Should().Be(2, "a stale second click cannot replay the retired message");
                model.ComposerBody.Should().Be("unrelated unsent input must survive");
                f.Count("conversation_drafts").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
                f.Count("host_questions").Should().Be(0);
                WindowsSqliteConversationTests.AuditText(f).Should().NotContain(body).And.NotContain("genuine new answer");
                composed.Turns.IsQuiescent.Should().BeTrue();
            }
            finally { hosted.Window.Hide(); }
        });
    }

    [Fact]
    public Task NativeFailedRetryDoesNotReleaseOtherWorkOrAManualPause() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            f.Time.UseFrozenTimers = true;
            var adapter = new FailedRetryAdapter();
            await using var composed = WithRetryProfile(f, adapter);
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "first failed prompt";
                ClickHostedAction(window.Chat, "SubmitMessage");
                await window.Chat.Operation;
                await model.ReadConversationAsync();
                var failed = model.ConversationMessages.Single();
                var target = model.SelectedSessionRecord!;
                await model.RefreshPendingConversationAsync();
                await model.ResumePendingConversationAsync();
                await WhenModelAsync(model, () => model.CanHoldConversationDispatch);
                await model.HoldConversationDispatchAsync();
                await WhenModelAsync(model, () => model.CanReleaseConversationDispatch);
                model.CanRetryFailedMessage(failed).Should().BeFalse();
                await model.RetryFailedMessageAsync(failed, static () => true);
                model.CanReleaseConversationDispatch.Should().BeTrue();
                var waiting = await composed.Conversation.SubmitQueuedAsync(target, "independent waiting prompt", static () => true, f.Token);
                await model.RefreshPendingConversationAsync();
                await model.RetryFailedMessageAsync(failed, static () => true);
                var held = await composed.Conversation.ReadPendingConversationAsync(target, static () => true, f.Token);
                held.ManualHoldReason.Should().Be(Kora.Core.Conversation.ConversationDispatchHoldReason.OriginalUser);
                held.Turns.Single().Submission.Should().Be(waiting.Receipt);
                waiting.Completion.IsCompleted.Should().BeFalse();
                f.Count("conversation_retry_links").Should().Be(0);
                adapter.Calls.Should().Be(1);
                await composed.Conversation.CancelPendingConversationAsync(target, held.Turns.Single(), held.Revision, static () => true, f.Token);
                adapter.Calls.Should().Be(1);
            }
            finally { window.ClosePrivate(); }
        });

    [Fact]
    public async Task NativeLegacyFailureWithoutRecordedProviderIsExplicitlyUnavailableAndCannotReplaceUnsentInput()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var model = composed.Model;
            await using var hosted = await OpenHostedActionAsync(model);
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "original unavailable request";
                await model.SubmitConversationAsync();
                await model.ReadConversationAsync();
                model.SelectedAnswerRecord = model.ConversationMessages.Single();
                model.ComposerBody = "still unsent";
                await model.RetryFailedMessageAsync(model.ConversationMessages.Single(), static () => true);
                model.ConversationStatus.Should().Contain("Not sent");
                model.HasNativeRetryReview.Should().BeFalse();
                model.ComposerBody.Should().Be("still unsent");
                f.Count("conversation_messages").Should().Be(1);
                f.Count("conversation_drafts").Should().Be(0);
            }
            finally { hosted.Window.Hide(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeFailedRetryCancellationOrPrivateWithdrawalJoinsPhysicalProviderAndRejectsIgnoredLateAnswer(bool withdraw)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new FailedRetryAdapter { HoldSecond = true };
            await using var composed = WithRetryProfile(f, adapter);
            var model = composed.Model;
            await using var hosted = await OpenHostedActionAsync(model);
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "original failure for cancelled retry";
                await model.SubmitConversationAsync();
                var failed = model.ConversationMessages.Single();
                await model.ReadConversationAsync();
                var source = model.ConversationMessages.Single();
                var operation = model.RetryFailedMessageAsync(source, static () => true);
                (await Task.WhenAny(operation, adapter.Started.Task).WaitAsync(f.Token)).Should().BeSameAs(adapter.Started.Task,
                    model.ConversationStatus);
                var provenance = await adapter.Started.Task.WaitAsync(f.Token);
                await model.RetryFailedMessageAsync(source, static () => true);
                adapter.Calls.Should().Be(2);
                await model.RefreshRunningConversationAsync();
                Task? physicalJoin = null;
                if (withdraw)
                {
                    hosted.Revoke();
                    physicalJoin = composed.Conversation.DisposeAsync().AsTask();
                    physicalJoin.IsCompleted.Should().BeFalse("private withdrawal does not prove a non-cooperative provider stopped");
                }
                else
                {
                    ClickHostedAction(hosted.Chat, "StopLocalAnswer");
                    await hosted.Chat.CancellationOperation;
                    model.RunningConversationStatus.Should().Contain("Stopping");
                }
                operation.IsCompleted.Should().BeFalse();
                composed.Turns.IsQuiescent.Should().BeFalse();
                adapter.Release.TrySetResult(new(ModelTurnOutcome.Succeeded, provenance.Selection, new("forbidden late retry answer", null)));
                await operation;
                if (physicalJoin is not null) { await physicalJoin; }
                var retry = await f.Store.ReadConversationMessageAsync(provenance.Request.SessionId, provenance.Request.RequestId, f.Token);
                retry.AssistantResponse.Should().BeNull();
                (await f.Store.ReadConversationMessageAsync(failed.Request.SessionId, failed.Request.RequestId, f.Token)).Should().Be(failed);
                adapter.Calls.Should().Be(2);
                composed.Turns.IsQuiescent.Should().BeTrue();
                f.Count("scoped_grants").Should().Be(0);
                f.Count("conversation_drafts").Should().Be(0);
                WindowsSqliteConversationTests.AuditText(f).Should().NotContain("forbidden late retry answer");
            }
            finally
            {
                adapter.Release.TrySetResult(new(ModelTurnOutcome.Unknown, ModelProviderSelection.OllamaCandidate));
                hosted.Revoke();
                await composed.Conversation.DisposeAsync();
            }
        });
    }

    private sealed class FailedRetryAdapter : IModelTurnAdapter
    {
        internal int Calls { get; private set; }
        internal List<ProviderProfileTuple?> Profiles { get; } = [];
        internal bool HoldSecond { get; init; }
        internal TaskCompletionSource<ModelTurnProvenance> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<ModelProviderReply> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
            CancellationToken token)
        {
            Calls++;
            Profiles.Add(profile);
            using var wire = JsonDocument.Parse(context);
            wire.RootElement.GetProperty("Evidence").GetArrayLength().Should().Be(0);
            if (Calls == 2 && HoldSecond)
            {
                Started.SetResult(provenance);
                return await Release.Task;
            }
            return Calls == 1
                ? new ModelProviderReply(ModelTurnOutcome.QuotaExceeded, provenance.Selection)
                : new(ModelTurnOutcome.Succeeded, provenance.Selection, new("genuine new answer", null));
        }
    }
}
