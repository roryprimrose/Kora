using Avalonia.Controls;
using Avalonia.Interactivity;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadableModelChoiceUsesExactComposerReviewAndRetiresOnSameTextReassignment(bool voice)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var ordinary = new ProviderProfileTuple(ProviderService.Local, new("account"), new(1),
                new("model"), new("effort"), new("window"));
            var preferences = new Kora.Application.Configuration.LocalProviderProfilePreferences(f.Paths);
            preferences.Save(new(ProviderService.Local, [ordinary]));
            var app = preferences.Load()!.Serialize();
            var adapter = new LocalProfileAdapter();
            await using var composed = new Composition(f, adapter: adapter,
                localRequestCatalogue: new SessionsProviderProfileTests.Catalogue(f.Time));
            composed.Audit.ExpectedOrigin = voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
            var speech = new SkillReadSpeech();
            using var native = new NativeUxFixtureSession(Path.GetFullPath("."), syntheticVoice: true) { SpeechOverride = speech };
            await native.InitializeAsync();
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model, native.Main);
            var window = new ChatTestWindow(model, owner);
            window.Show();
            await ActivateOriginalRequestWindow(window);
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                const string body = "  Original e\u0301🙂\r\nend  ";
                model.ComposerBody = body;
                var previous = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
                const string phrase = "use Synthetic original model from on-device with Synthetic effort next effort and Synthetic window next context for this request only";
                if (voice)
                {
                    native.Main.BindVoiceOwnershipGate(() => true);
                    await native.Main.SetVoiceConsentAsync(true);
                }
                async Task ChooseModel()
                {
                    if (!voice)
                    {
                        native.Main.CommandText = phrase;
                        await native.Main.RunTypedCommand.ExecuteAsync();
                        return;
                    }
                    var reviewed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    void OnReviewChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                    {
                        if (args.PropertyName is nameof(model.CanConfirmComposerRequest) && model.CanConfirmComposerRequest)
                        { reviewed.TrySetResult(); }
                    }
                    model.PropertyChanged += OnReviewChanged;
                    try
                    {
                        await native.Main.BeginPushToTalkCommand.ExecuteAsync();
                        await native.Main.EndPushToTalkCommand.ExecuteAsync();
                        native.Voice.PublishTranscript("Kora, " + phrase);
                        try { await reviewed.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token); }
                        catch (TimeoutException exception)
                        {
                            throw new TimeoutException("Voice review did not appear. Main: " + native.Main.ResponseBody
                                + "; transcript: " + native.Main.Transcript + "; conversation: " + model.ConversationStatus, exception);
                        }
                    }
                    finally { model.PropertyChanged -= OnReviewChanged; }
                }
                await ChooseModel();
                model.CanConfirmComposerRequest.Should().BeTrue(model.ConversationStatus + native.Main.ResponseBody);
                if (voice)
                {
                    speech.Texts.Should().ContainSingle().Which.Should().Contain("confirm request model")
                        .And.Contain("Synthetic effort next").And.Contain("Synthetic window next").And.NotContain(body);
                }
                model.ComposerRequestReviewText.Should().Contain(body).And.Contain("Synthetic effort next")
                    .And.Contain("Synthetic window next").And.Contain("App and session model settings stay unchanged");
                adapter.Profiles.Should().BeEmpty();
                model.ComposerBody = body;
                native.Main.CommandText = "confirm request model";
                await native.Main.RunTypedCommand.ExecuteAsync();
                adapter.Profiles.Should().BeEmpty();
                model.ComposerBody.Should().Be(body);
                await ChooseModel();
                native.Main.CommandText = "confirm request model";
                await native.Main.RunTypedCommand.ExecuteAsync();
                adapter.Profiles.Single()!.Reasoning.Value.Should().Be("effort-next");
                adapter.Profiles.Single()!.Context.Value.Should().Be("window-next");
                model.ConversationMessages.Single().Body.Should().Be(body);
                model.ConversationMessages.Single().Request.Origin.Should().Be(
                    voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                model.ConversationMessages.Single().AssistantResponse!.Body.Should().Be("Genuine chosen local answer");
                model.ComposerBody.Should().BeEmpty();
                (await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token)).Should().Be(previous);
                preferences.Load()!.Serialize().Should().Be(app);
                native.Main.CommandText = "confirm request model";
                await native.Main.RunTypedCommand.ExecuteAsync();
                adapter.Profiles.Should().HaveCount(1);
                composed.Audit.ExpectedOrigin = RequestOrigin.LocalUi;
                model.ComposerBody = "Next ordinary message";
                await model.SubmitConversationAsync();
                adapter.Profiles.Should().HaveCount(2);
                adapter.Profiles[1].Should().Be(ordinary);
            }
            finally { window.ClosePrivate(); }
        });
    }

    [Fact]
    public async Task SpokenRequestModelReviewKeepsItsOriginAndRefusesUnreadOrCancelledChoices()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new LocalProfileAdapter();
            await using var composed = new Composition(f, adapter: adapter,
                localRequestCatalogue: new SessionsProviderProfileTests.Catalogue(f.Time));
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "Exact original composer text";
                var command = Kora.Application.Configuration.ModelChangeCommand.Parse(
                    "use model from on-device with effort-next effort and window-next context for this request only", "Kora")!;
                await model.ExecuteRequestOnlyModelAsync(command, RequestOrigin.ActivatedVoice, static () => true,
                    (_, _, _) => throw new OperationCanceledException("Synthetic interrupted readback"), f.Token);
                model.CanConfirmComposerRequest.Should().BeFalse();
                adapter.Profiles.Should().BeEmpty();
                var eligible = true;
                await model.ExecuteRequestOnlyModelAsync(command, RequestOrigin.ActivatedVoice, () => eligible,
                    (_, _, _) => { eligible = false; return Task.CompletedTask; }, f.Token);
                model.CanConfirmComposerRequest.Should().BeFalse();
                adapter.Profiles.Should().BeEmpty();
                composed.Audit.ExpectedOrigin = RequestOrigin.ActivatedVoice;
                string? spoken = null;
                await model.ExecuteRequestOnlyModelAsync(command, RequestOrigin.ActivatedVoice, static () => true,
                    (text, current, _) => { current().Should().BeTrue(); spoken = text; return Task.CompletedTask; }, f.Token);
                spoken.Should().Contain("confirm request model").And.NotContain(model.ComposerBody);
                model.CanConfirmComposerRequest.Should().BeTrue(model.ConversationStatus);
                await model.ExecuteRequestOnlyModelAsync(new(Kora.Application.Configuration.ModelChangeKind.RequestConfirm),
                    RequestOrigin.LocalUi, static () => true, null, f.Token);
                model.ConversationMessages.Single().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                adapter.Profiles.Should().HaveCount(1);
            }
            finally { window.ClosePrivate(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeHostedRequestProfileUsesSharedPickerAndSeparateEgressWithoutChangingDefaults(bool changeService)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var runtime = new CopilotConversationRuntime();
            await using var composed = new Composition(f, copilot: runtime, localRequestCatalogue: new CopilotCatalogue(f));
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                var previous = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
                var preferences = new Kora.Application.Configuration.LocalProviderProfilePreferences(f.Paths);
                var app = preferences.Load()!.Serialize();
                model.ComposerBody = "Exact native hosted request";
                await window.OpenRequestModelAsync();
                window.FindControl<ComboBox>("RequestProfileService")!.SelectedItem = ProviderService.Copilot;
                model.RequestProfileService.Should().Be(ProviderService.Copilot);
                model.LocalRequestModel = model.LocalRequestModels.Single();
                model.LocalRequestReasoning = model.LocalRequestReasonings.Single();
                model.LocalRequestContext = model.LocalRequestContexts.Single();
                await model.ReviewLocalRequestProfileAsync();
                model.CanConfirmLocalRequestProfile.Should().BeTrue(model.ConversationStatus);
                model.LocalRequestProfileText.Should().Contain("Copilot").And.Contain("Exact native hosted request")
                    .And.Contain("sends your message online").And.Contain("checked automatically");
                runtime.Sends.Should().Be(0);
                var captured = model.CaptureLocalRequestProfileDecision(true);
                if (changeService) { model.RequestProfileService = ProviderService.Claude; }
                await captured();
                runtime.Sends.Should().Be(changeService ? 0 : 1);
                if (changeService)
                {
                    f.Count("conversation_messages").Should().Be(0);
                    model.ComposerBody.Should().Be("Exact native hosted request");
                    model.LocalRequestModel.Should().BeNull();
                    model.LocalRequestModels.Should().BeEmpty();
                }
                else
                {
                    model.ConversationMessages.Single().AssistantResponse!.Body.Should().Be("genuine hosted boundary answer");
                    runtime.Profile.Should().Be(CopilotCatalogue.Profile);
                    model.ComposerBody.Should().BeEmpty();
                }
                var after = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
                after.Revision.Should().Be(previous.Revision);
                after.Desired.Serialize().Should().Be(previous.Desired.Serialize());
                preferences.Load()!.Serialize().Should().Be(app);
                f.Count("scoped_grants").Should().Be(0);
            }
            finally { window.ClosePrivate(); }
        });
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("input")]
    [InlineData("tuple")]
    [InlineData("proposal")]
    [InlineData("hidden")]
    public async Task NativeLocalRequestProfileReviewsCompleteTupleAndUnchangedInputBeforeExactSeparateDecision(string decision)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new LocalProfileAdapter();
            await using var composed = new Composition(f, adapter: adapter,
                localRequestCatalogue: new SessionsProviderProfileTests.Catalogue(f.Time));
            var model = composed.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                var previous = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
                model.ComposerBody = "  Original e\u0301🙂\r\nend  ";
                await window.OpenRequestModelAsync();
                model.CanReviewLocalRequestProfile.Should().BeFalse();
                model.LocalRequestModels.Select(item => item.Label).Should().Equal("Synthetic next model", "Synthetic original model");
                model.LocalRequestModel = model.LocalRequestModels.Single(item => item.Id.Value is "model");
                model.LocalRequestReasoning = model.LocalRequestReasonings[^1];
                model.LocalRequestContext = model.LocalRequestContexts[^1];
                model.CanReviewLocalRequestProfile.Should().BeTrue();
                window.FindControl<Button>("ReviewLocalRequestProfile")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.Chat.Operation;
                model.CanConfirmLocalRequestProfile.Should().BeTrue(model.ConversationStatus);
                model.LocalRequestProfileText.Should().Contain("This request only").And.Contain("effort-next")
                    .And.Contain("window-next").And.Contain(model.ComposerBody);
                adapter.Profiles.Should().BeEmpty();
                f.Count("conversation_messages").Should().Be(0);
                var captured = model.CaptureLocalRequestProfileDecision(true);
                if (decision is "input") { model.ComposerBody = model.ComposerBody; }
                if (decision is "tuple") { model.LocalRequestReasoning = model.LocalRequestReasonings[0]; }
                if (decision is "hidden") { model.SetProviderSurfaceOpen(false); }
                if (decision is "proposal")
                {
                    await model.ReviewLocalRequestProfileAsync();
                    await captured();
                    adapter.Profiles.Should().BeEmpty();
                    model.ConversationStatus.Should().Be("Kora could not confirm whether this message was sent. Check its original conversation before sending again.");
                }
                if (decision is "cancel") { model.CancelLocalRequestProfile(); }
                if (decision is "confirm")
                {
                    window.FindControl<Button>("ConfirmLocalRequestProfile")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await window.Chat.Operation;
                    model.ConversationMessages.Single().AssistantResponse!.Body.Should().Be("Genuine chosen local answer");
                    adapter.Profiles.Single()!.Reasoning.Value.Should().Be("effort-next");
                    adapter.Profiles.Single()!.Context.Value.Should().Be("window-next");
                    model.ComposerBody.Should().BeEmpty();
                    model.ConversationStatus.Should().BeEmpty("a genuine retained answer is routine");
                }
                else if (decision is not "proposal") { await captured(); }
                if (decision is not "confirm")
                {
                    f.Count("conversation_messages").Should().Be(0);
                    adapter.Profiles.Should().BeEmpty();
                    model.ComposerBody.Should().NotBeEmpty();
                }
                var after = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
                after.Revision.Should().Be(previous.Revision);
                after.Desired.Serialize().Should().Be(previous.Desired.Serialize());
                new Kora.Application.Configuration.LocalProviderProfilePreferences(f.Paths).Load().Should().BeNull();
                f.Count("host_questions").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
            }
            finally { window.ClosePrivate(); }
        });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task TypedAndActivatedOnceUseSameOriginalRequestReviewWithoutRelabellingOrPreferenceWrite(bool voice, bool revokeVoice)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new LocalProfileAdapter();
            await using var composed = new Composition(f, adapter: adapter,
                localRequestCatalogue: new SessionsProviderProfileTests.Catalogue(f.Time));
            composed.Audit.ExpectedOrigin = voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
            using var native = new NativeUxFixtureSession(Path.GetFullPath("."), syntheticVoice: true);
            await native.InitializeAsync();
            native.Main.BindSessionCommands(composed.Workspace,
                new(composed.Workspace, composed.Conversation, composed.Access, f.Time));
            var previous = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
            var session = f.Request.SessionId.Value;
            const string body = "Original once request: {\"text\":\"MiXeD  content\"}";
            var input = "session request once " + session.ToString("D")
                + " 1 1 account 1 model effort-next window-next -- " + body;
            if (voice)
            {
                native.Main.BindVoiceOwnershipGate(() => true);
                await native.Main.SetVoiceConsentAsync(true);
                var reviewed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void OnReviewChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                {
                    if (args.PropertyName is nameof(native.Main.ResponseBody) && native.Main.ResponseTitle is "Session command review.")
                    { reviewed.TrySetResult(); }
                }
                native.Main.PropertyChanged += OnReviewChanged;
                try
                {
                    await native.Main.BeginPushToTalkCommand.ExecuteAsync();
                    await native.Main.EndPushToTalkCommand.ExecuteAsync();
                    native.Voice.PublishTranscript("Kora, " + input);
                    await reviewed.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token);
                }
                finally { native.Main.PropertyChanged -= OnReviewChanged; }
            }
            else
            {
                native.Main.CommandText = input;
                await native.Main.RunTypedCommand.ExecuteAsync();
            }
            native.Main.ResponseTitle.Should().Be("Session command review.");
            var review = native.Main.ResponseBody;
            review.Should().Contain($"Conversation: Test conversation | ID: {session:D}")
                .And.Contain($"Provider: Local | original channel: {composed.Audit.ExpectedOrigin}")
                .And.Contain("This request only: account account, catalogue revision 1, model model, reasoning effort-next, context window-next.")
                .And.Contain("No preferences change").And.Contain("Nothing submitted yet.")
                .And.Contain(LocalTimeDisplay.Format(f.Time.GetUtcNow().AddSeconds(60)))
                .And.EndWith("Complete original message:\n" + body);
            var confirm = review.Split('\n').Single(line => line.StartsWith("Confirm: ", StringComparison.Ordinal));
            var command = SessionCommand.Parse(confirm["Confirm: ".Length..], "Kora")!;
            command.Operation.Should().Be(SessionCommandOperation.RequestConfirm);
            command.SessionId.Should().Be(session);
            command.RequestReviewId.Should().NotBeNull().And.NotBe(Guid.Empty);
            review.Should().Contain($"Discard: session request cancel {session:D} {command.RequestReviewId:D}");
            adapter.Profiles.Should().BeEmpty();
            f.Count("conversation_messages").Should().Be(0);
            if (revokeVoice) { await native.Main.SetVoiceConsentAsync(false); }
            native.Main.CommandText = "session request confirm";
            await native.Main.RunTypedCommand.ExecuteAsync();
            (await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token)).Should().Be(previous);
            new Kora.Application.Configuration.LocalProviderProfilePreferences(f.Paths).Load().Should().BeNull();
            if (revokeVoice)
            {
                adapter.Profiles.Should().BeEmpty();
                f.Count("conversation_messages").Should().Be(0);
                return;
            }
            adapter.Profiles.Single().Should().Be(new ProviderProfileTuple(ProviderService.Local, new("account"), new(1),
                new("model"), new("effort-next"), new("window-next")));
            var message = (await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token)).Messages.Single();
            message.Body.Should().Be(body);
            message.Request.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            message.AssistantResponse!.Body.Should().Be("Genuine chosen local answer");
        });
    }

    private sealed class LocalProfileAdapter : IModelTurnAdapter
    {
        internal List<ProviderProfileTuple?> Profiles { get; } = [];
        public Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<Kora.Core.Tools.CapabilityReply>> invokeTool,
            CancellationToken token)
        {
            Profiles.Add(profile);
            return Task.FromResult(new ModelProviderReply(ModelTurnOutcome.Succeeded, provenance.Selection,
                new("Genuine chosen local answer", null)));
        }
    }
}
