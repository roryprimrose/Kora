using Avalonia.Controls;

using AwesomeAssertions;
using Kora.Core.Storage;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Application.Dependencies;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Authorization.SessionPermission;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Fact]
    public async Task SessionMetadata_has_no_separate_submit_control_on_shared_or_management_surfaces()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            await using var composed = new Composition(storage);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            var caller = model.SelectedSessionRecord!;
            var controls = new SessionsWindow(model);
            var shared = new SessionInteractionView { DataContext = model };
            var sharedWindow = new Window { Content = shared };
            controls.Show();
            sharedWindow.Show();
            try
            {
                model.ComposerBody = "unrelated unsent composer";
                var retention = await storage.Store.ReadRetentionAsync(caller.Authority.SessionId, storage.Token);
                controls.FindControl<Button>("ReviewSessionMetadata").Should().BeNull();
                shared.FindControl<Button>("ReviewSessionMetadata").Should().BeNull();
                model.ComposerBody.Should().Be("unrelated unsent composer");
                model.SelectedSessionRecord.Should().Be(caller);
                (await storage.Store.ReadRetentionAsync(caller.Authority.SessionId, storage.Token)).Should().Be(retention);
                storage.Count("conversation_messages").Should().Be(0);
                storage.Count("host_questions").Should().Be(0);
                storage.Count("scoped_grants").Should().Be(0);
            }
            finally
            {
                sharedWindow.Close();
                controls.ClosePrivate();
            }
        });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, false, "session")]
    [InlineData(true, false, "perpetual")]
    [InlineData(true, false, "once", true)]
    public async Task OrdinarySubmitUsesNativeExactMetadataApprovalAndPersistsDerivedAnswerWithoutRawObservation(
        bool spoken, bool approveAll, string scope = "once", bool deny = false)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            f.Time.UseFrozenTimers = true;
            f.Store.BindSessionPermissionDefault(() => approveAll ? SessionPermissionLevel.ApproveAll : SessionPermissionLevel.ReviewAll);
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            using var native = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            native.BindGate(static () => true);
            native.BindAdmissionRevision(static () => 1);
            native.BindPrivateRevision(static () => 1);
            native.BindCallObservation(static () => new(1, CallState.Clear, false, CallAwareSettings.Default));
            await using var transport = new ConversationMetadataTransport();
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            var approvals = 0;
            await using var composed = new Composition(f, adapter: adapter, metadata: tool =>
                tool.BindPresenter(async (review, generation, current, token) =>
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                        native.AskConversationAsync(review.Proposal.Request, generation, review.Spec,
                            review.Proposal.ExpiresAt, current, async state =>
                            {
                                approvals++;
                                state.IsApproval.Should().BeTrue();
                                state.Question.Spec.Text.Should().Contain("after permission");
                                var window = new QuestionWindow(state,
                                    new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance));
                                try
                                {
                                    window.Show();
                                    window.Activate();
                                    await state.ReviewAsync();
                                    if (spoken)
                                    {
                                        var target = native.CaptureSpokenToolApprovals().Should().ContainSingle().Subject;
                                        target.Question.Spec.Text.Should().Contain(review.Subject.Metadata?.Name.Value
                                            ?? review.Subject.Authority.SessionId.Value.ToString("D"));
                                        target.Question.Spec.Options.Select(option => option.Id).Should().Contain(scope);
                                        await target.ReviewAsync(RequestOrigin.ActivatedVoice, static () => true);
                                        (await target.AnswerAsync(new(deny ? SpokenApprovalReply.Operation.Deny
                                            : scope is "perpetual" ? SpokenApprovalReply.Operation.Always
                                            : scope is "session" ? SpokenApprovalReply.Operation.Session : SpokenApprovalReply.Operation.Once),
                                            RequestOrigin.ActivatedVoice, static () => true))
                                            .Outcome.Should().Be(deny ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Approved);
                                    }
                                    else
                                    {
                                        state.Edit(new(["once"]));
                                        state.CanSubmit.Should().BeTrue();
                                        await state.SubmitAsync();
                                    }
                                    state.Completion.IsCompleted.Should().BeTrue();
                                }
                                finally { window.Close(); }
                            }, token, metadataReview: review))));
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "What work is happening in this conversation?";
            await model.SubmitConversationAsync();
            approvals.Should().Be(approveAll ? 0 : 1, model.ConversationStatus);
            var retained = model.ConversationMessages.Should().ContainSingle().Subject;
            retained.Outcome.Should().Be(deny ? ModelTurnOutcome.Denied : ModelTurnOutcome.Succeeded, model.ConversationStatus);
            if (deny)
            {
                retained.AssistantResponse.Should().BeNull();
                retained.ResourceLineage.Should().BeNull();
            }
            else
            {
                retained.AssistantResponse!.Body.Should().Be("The observed session is active.");
                retained.ResourceLineage.Should().NotBeNull();
            }
            retained.Observations.Should().BeNull();
            (await f.Store.ReadConversationMessageAsync(retained.Request.SessionId, retained.Request.RequestId, f.Token))
                .Should().Be(retained);
            transport.Calls.Should().Be(deny ? 1 : 2);
            var questions = await f.Store.ReadQuestionsAsync(retained.Request.SessionId, f.Token);
            if (approveAll)
            {
                questions.Should().BeEmpty();
                (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEmpty();
            }
            else
            {
                var question = questions.Should().ContainSingle().Subject;
                question.AnswerChannel.Should().Be(spoken ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                var grants = await f.Store.ReadGrantsAsync(f.Token);
                if (deny) { grants.Should().BeEmpty(); }
                else
                {
                    var grant = grants.Should().ContainSingle().Subject;
                    grant.CreatorChannel.Should().Be(spoken ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                    grant.Scope.Should().Be(scope switch { "perpetual" => Kora.Core.Authorization.OperationGrantScope.Perpetual,
                        "session" => Kora.Core.Authorization.OperationGrantScope.Session, _ => Kora.Core.Authorization.OperationGrantScope.Once });
                }
            }
        });
    }

    private sealed class ConversationMetadataTransport : IModelToolTransport
    {
        internal int Calls { get; private set; }

        public Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var message = ModelToolProtocol.ParseAssistant(++Calls == 1
                ? """{"kind":"toolCalls","calls":[{"callId":"metadata","capabilityId":"sessions.get","input":{}}]}"""u8
                : """{"kind":"answer","answer":"The observed session is active."}"""u8, context: request.Context);
            return Task.FromResult(new ModelToolTransportReply(ModelTurnOutcome.Succeeded, request.Provenance, message,
                new(ModelToolProtocol.SerializeRequest(request).Length, ModelToolProtocol.SerializeMessage(message).Length)));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task SessionMetadata_real_unqualified_native_composition_retains_unavailable_caller_without_subject_read_or_review()
    {
        using var storage = new InteractionStorageFixture();
        await storage.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(storage);
        await using var composed = new Composition(storage);
        var caller = await storage.Store.ReadMetadataAsync(storage.Request.SessionId, storage.Token);
        var reviewed = false;
        var receipt = await composed.Conversation.SubmitSessionMetadataAsync(caller, new(Guid.NewGuid()), "Original metadata question",
            Kora.Core.Hosting.RequestOrigin.LocalUi, () => true, (_, _) =>
            {
                reviewed = true;
                throw new InvalidOperationException("Unqualified native host must not inspect the nonexistent subject.");
            }, storage.Token);
        reviewed.Should().BeFalse();
        receipt.Message.Outcome.Should().Be(Kora.Core.Dependencies.ModelTurnOutcome.Unavailable);
        receipt.Message.Request.SessionId.Should().Be(caller.Authority.SessionId);
        receipt.Message.AssistantResponse.Should().BeNull();
        storage.Count("conversation_messages").Should().Be(1);
        storage.Count("scoped_grants").Should().Be(0);
    }
}
