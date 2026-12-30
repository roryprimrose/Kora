using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Windows.Dependencies;
using Kora.Windows.IntegrationTests.Dependencies;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    private sealed class DeliveryCatalogue(WindowsOllamaRuntimeResolver local, CopilotCatalogue hosted) : IProviderCapabilityCatalogue
    {
        public async Task<ProviderCatalogueObservation> ObserveAsync(CancellationToken cancellationToken)
        {
            var device = await local.ObserveAsync(cancellationToken);
            var online = await hosted.ObserveAsync(cancellationToken);
            return new(device.Installation, [.. device.Catalogues.Select(item =>
                item.Service == ProviderService.Copilot ? online.For(item.Service) : item)]);
        }
    }

    private sealed class DeliveryProviders(OllamaModelProviderFactory local, Func<CopilotModelTurnAdapter> hosted, TimeProvider time)
        : IModelProviderRegistrationSource
    {
        public Task<ModelProviderRegistration?> ResolveAsync(ModelProviderSelection selection, ProviderProfileTuple profile,
            CancellationToken cancellationToken) => selection.Provider == ModelProviderIdentity.Ollama
            ? local.ResolveAsync(selection, profile, cancellationToken)
            : Task.FromResult<ModelProviderRegistration?>(selection == ModelProviderSelection.CopilotCandidate && profile == CopilotCatalogue.Profile
                ? new(selection, ModelQualificationGate.DotNetFinalRequest | ModelQualificationGate.UserSignedInCopilotAccount
                    | ModelQualificationGate.ExecutionAccount | ModelQualificationGate.IntegratedHost, time.GetUtcNow().AddMinutes(5), hosted())
                : null);
    }

    [Theory]
    [InlineData("hosted")]
    [InlineData("local")]
    [InlineData("retry")]
    [InlineData("revoked")]
    public Task NativeModelDeliveryRetainsOnlyTheExplicitlySentAnswer(string route) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            f.Time.UseFrozenTimers = true;
            using var source = new WindowsOllamaModelSource(new WindowsOllamaModelSourceTests.Runtime(f.Time.Now),
                f.Time, NullLogger<WindowsOllamaModelSource>.Instance);
            var resolver = new WindowsOllamaRuntimeResolver(source, new Installed(), f.Time,
                NullLogger<WindowsOllamaRuntimeResolver>.Instance, (_, _) => Task.FromResult(true));
            var transport = new OllamaModelTurnAdapterTests.ToolFreeSkillTransport();
            var local = new OllamaModelProviderFactory(resolver, f.Time, NullLoggerFactory.Instance, _ => transport);
            var sdk = new CopilotSdkTurnRuntimeTests.Fixture(profile: CopilotCatalogue.Profile, time: f.Time, permissions: f.Store);
            CopilotSdkTurnRuntimeTests.RequireCatalogue(sdk);
            if (route is "retry" or "revoked") { sdk.Client.CreateFailure = new Microsoft.Copilot.RemoteRpcException("synthetic", -32603, null, null); }
            await using var runtime = sdk.Runtime;
            var current = runtime;
            await using var composed = new Composition(f, copilot: runtime, localRequestCatalogue: new DeliveryCatalogue(resolver, new(f)),
                providerFactory: reviews => new DeliveryProviders(local,
                    () => new(current, reviews, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance), f.Time));
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                async Task ChooseLocal()
                {
                    await model.OpenChatModelsAsync();
                    await model.ApplyChatModelAsync(model.ChatModelGroups.Single(group => group.Service == ProviderService.Local)
                        .Rows.Single(row => row.Model is not null));
                    if (model.IsChatModelDetailOpen)
                    {
                        model.ChatDetailReasoning = model.ChatDetailReasonings.Single(item => item.Id.Value is "default");
                        model.ChatDetailContext = model.ChatDetailContexts.Single();
                        await model.ApplyChatDetailAsync();
                    }
                    model.CloseChatModels();
                    f.Time.Now += TimeSpan.FromHours(10);
                    f.Time.MonotonicTicks += TimeSpan.FromHours(10).Ticks;
                }
                if (route is "local") { await ChooseLocal(); }
                const string question = "What is the timezone of Canberra?";
                var permission = await f.Store.ReadSessionPermissionAsync(f.Request.SessionId, f.Token);
                permission.Level.Should().Be(SessionPermissionLevel.ReviewAll);
                model.ComposerBody = question;
                ClickHostedAction(window.Chat, "SubmitMessage");
                await window.Chat.Operation.WaitAsync(f.Token);
                var original = (await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token))
                    .Messages.Should().ContainSingle(model.ConversationStatus).Which;
                if (route is "retry" or "revoked")
                {
                    original.Reason.Should().Be(ModelTurnReason.CopilotSessionUnavailable);
                    original.Execution!.Selection.Provider.Should().Be(ModelProviderIdentity.Copilot);
                    sdk.Client.Sent.Should().BeFalse();
                    sdk.Network.Sends.Should().Be(2);
                    await model.ReadConversationAsync();
                    await ChooseLocal();
                    var policy = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
                    policy.Desired.Service.Should().Be(ProviderService.Local);
                    var next = new CopilotSdkTurnRuntimeTests.Fixture(profile: CopilotCatalogue.Profile, time: f.Time, permissions: f.Store);
                    await using var second = next.Runtime;
                    current = second;
                    CopilotSdkTurnRuntimeTests.RequireCatalogue(next);
                    if (route is "revoked") { next.AccountAvailable = false; }
                    model.ComposerBody = "separate draft";
                    await ClickMessageAction(window.Chat, "RetryFailedMessage", model.ConversationMessages.Single());
                    model.ComposerBody.Should().Be("separate draft");
                    model.HasNativeRetryReview.Should().BeFalse();
                    f.Count("conversation_messages").Should().Be(2, model.ConversationStatus);
                    (await f.Store.ReadConversationMessageAsync(f.Request.SessionId, original.Request.RequestId, f.Token)).Should().Be(original);
                    SessionProviderProfileConfigurationService.SameProfile(policy,
                        await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token)).Should().BeTrue();
                    transport.Requests.Should().BeEmpty();
                    sdk = next;
                }
                var page = await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token);
                var answer = page.Messages[^1];
                answer.Body.Should().Be(question);
                await model.ReadConversationAsync();
                model.ConversationMessages[^1].Should().Be(answer);
                (await f.Store.ReadSessionPermissionAsync(f.Request.SessionId, f.Token)).Should().Be(permission);
                f.Count("scoped_grants").Should().Be(0);
                WindowsSqliteConversationTests.AuditText(f).Should().NotContain(question);
                if (route is "revoked")
                {
                    sdk.Network.Sends.Should().Be(0);
                    answer.AssistantResponse.Should().BeNull();
                    return;
                }
                answer.Outcome.Should().Be(ModelTurnOutcome.Succeeded, $"{answer.Reason}: {model.ConversationStatus}");
                if (route is not "local")
                {
                    sdk.Network.Sends.Should().Be(3);
                    sdk.Client.Prompt.Should().Contain(question).And.NotContain("separate draft");
                    answer.AssistantResponse!.Body.Should().Be("genuine-sdk-boundary-answer");
                    transport.Requests.Should().BeEmpty();
                }
                else
                {
                    sdk.Network.Sends.Should().Be(0);
                    var sent = transport.Requests.Should().ContainSingle().Which;
                    sent.Context.UserRequest.Should().Be(question);
                    sent.Provenance.Request.Should().Be(answer.Request);
                    answer.Execution!.Selection.Provider.Should().Be(ModelProviderIdentity.Ollama);
                    answer.AssistantResponse!.Body.Should().Be(OllamaModelTurnAdapterTests.ToolFreeSkillTransport.Answer);
                }
                composed.Turns.IsQuiescent.Should().BeTrue();
            }
            finally { window.ClosePrivate(); }
        });
}
