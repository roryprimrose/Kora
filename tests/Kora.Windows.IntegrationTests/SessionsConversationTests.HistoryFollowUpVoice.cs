using Avalonia.Controls;
using AwesomeAssertions;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("native-review")]
    [InlineData("expiry")]
    [InlineData("selection")]
    [InlineData("question")]
    [InlineData("history")]
    public async Task HistoryFollowUpVoiceControllerKeepsQuestionPrivateComposerUntouchedAndSubmissionVoiceAttributed(string completion)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            var adapter = new HistoryAdapter();
            await using var composed = new Composition(storage, adapter: adapter);
            await composed.Model.RefreshAsync();
            await composed.Model.SelectAsync(composed.Model.Sessions.Single());
            composed.Model.ComposerBody = "PRIVATE_EARLIER_MESSAGE";
            await composed.Model.SubmitConversationAsync();
            using var native = new Kora.NativeUxFixture.NativeUxFixtureSession(Path.GetFullPath("."), syntheticVoice: true);
            var speech = new SkillReadSpeech();
            native.SpeechOverride = speech;
            await native.InitializeAsync();
            var main = native.Main;
            main.BindVoiceOwnershipGate(static () => true);
            main.BindClipboardOwnershipGate(static () => true);
            await main.SetVoiceConsentAsync(true);
            await main.BeginPushToTalkAsync();
            await main.EndPushToTalkAsync();
            var preferences = new Kora.Application.Configuration.LocalConversationalReplyPreferences(native);
            preferences.BeginWrite();
            preferences.Save(false);
            preferences.ConfirmWrite();
            await using var admission = new Kora.Application.Voice.AudioControlAdmission(native.Interactions,
                native.Interactions, new(native.Tasks));
            var configuration = new Kora.Application.Configuration.ConversationalReplyConfigurationService(preferences, admission, native.Audit);
            configuration.Observe();
            typeof(Kora.Application.ViewModels.MainViewModel).GetField("conversationalReplies",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(main, configuration);
            using var responses = new ResponseWindowController(main, NullLogger<ResponseWindowController>.Instance);
            using var controller = new SessionsWindowController(main, composed.Workspace, native.Evidence,
                composed.Access, NullLogger<SessionsViewModel>.Instance, conversation: composed.Conversation);
            ResponseWindow? surface = null;
            controller.CreateInteraction = (state, owner) => surface = responses.PrepareSessions(state, owner, controller.Open);
            controller.Bind();
            await controller.ShowInteractionAsync(true, static () => true);
            var model = (SessionsViewModel)surface!.SessionView.DataContext!;
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "UNRELATED_UNSENT_MESSAGE";
            Window? window = null;
            using var observation = Window.WindowOpenedEvent.AddClassHandler<Window>((opened, _) =>
            {
                if (opened.Title is "Review earlier messages for a follow-up") { window = opened; }
            });
            async Task Say(string command, string expected)
            {
                var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                {
                    if (string.Equals(args.PropertyName, nameof(main.Transcript), StringComparison.Ordinal)
                        && main.Transcript.StartsWith(expected, StringComparison.Ordinal))
                    { completed.TrySetResult(); }
                }
                main.PropertyChanged += Changed;
                try
                {
                    await main.BeginPushToTalkAsync();
                    await main.EndPushToTalkAsync();
                    native.Voice.PublishTranscript(main.AssistantName + ", " + command);
                    try { await completed.Task.WaitAsync(TimeSpan.FromSeconds(20), storage.Token); }
                    catch (TimeoutException exception)
                    { throw new InvalidOperationException("History follow-up step failed: " + command.Split(' ')[0] + " / " + main.Transcript + " / " + model.ConversationStatus, exception); }
                }
                finally { main.PropertyChanged -= Changed; }
            }
            await Say("context follow-up open", "History follow-up selection opened.");
            window.Should().NotBeNull();
            window!.ShowActivated.Should().BeFalse();
            var sources = ((ConversationHistoryView)window.Content!).FindControl<ListBox>("Sources")!;
            sources.SelectedItems!.Count.Should().Be(0);
            model.HistoryContextCandidates.Select(candidate => candidate.Number).Should().Equal(1, 2);
            await Say("context history 2", "Earlier whole messages selected");
            sources.SelectedItems!.Cast<SessionsViewModel.HistoryContextCandidate>().Should().ContainSingle()
                .Which.Should().BeSameAs(model.HistoryContextCandidates[1]);
            await Say("context question PRIVATE_NEW_QUESTION", "History follow-up question set");
            model.ComposerBody.Should().Be("UNRELATED_UNSENT_MESSAGE");
            composed.Audit.ExpectedOrigin = RequestOrigin.ActivatedVoice;
            await Say("review context answer", "Readback complete.");
            model.HistoryContextReviewText.Should().Contain("PRIVATE_NEW_QUESTION").And.NotContain("UNRELATED_UNSENT_MESSAGE");
            speech.Texts.Should().ContainSingle().Which.Should()
                .Contain(model.SelectedSessionRecord!.Metadata?.Name.Value ?? "Unnamed conversation")
                .And.Contain("1 earlier messages").And.Contain("LOCAL ONLY, NO TOOLS")
                .And.Contain("60 seconds").And.Contain("not guaranteed")
                .And.NotContain("PRIVATE_NEW_QUESTION").And.NotContain("PRIVATE_EARLIER_MESSAGE")
                .And.NotContain("UNRELATED_UNSENT_MESSAGE").And.NotContain(model.HistoryContextCandidates[1].Body);
            adapter.Calls.Should().Be(1);
            if (completion is "native-review") { await model.ReviewHistoryContextAsync(); }
            if (completion is "expiry") { storage.Time.Now = storage.Time.Now.AddSeconds(60); }
            if (completion is "selection") { await model.SelectAsync(null); }
            if (completion is "question") { model.HistoryContextQuestion = "changed question"; }
            if (completion is "history") { model.SelectHistoryContext([model.HistoryContextCandidates[0]]); }
            await Say(completion is "cancel" ? "cancel context answer" : "confirm context answer",
                completion is "confirm" ? main.AssistantName + " answered."
                    : completion is "cancel" ? "Context answer cancelled." : "Context answer was not confirmed.");
            window.IsVisible.Should().BeFalse();
            adapter.Calls.Should().Be(completion is "confirm" ? 2 : 1);
            if (completion is "confirm")
            {
                model.ConversationUpdates.Should().ContainSingle().Which.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                model.ConversationUpdates.Single().Body.Should().Be("PRIVATE_NEW_QUESTION");
                using var wire = System.Text.Json.JsonDocument.Parse(adapter.Wire!);
                wire.RootElement.GetProperty("ToolMode").GetInt32().Should().Be((int)ModelToolMode.None);
                wire.RootElement.GetProperty("Tools").GetArrayLength().Should().Be(0);
                wire.RootElement.GetProperty("Evidence").GetArrayLength().Should().Be(1);
            }
            if (completion is not "selection") { model.ComposerBody.Should().Be("UNRELATED_UNSENT_MESSAGE"); }
            storage.Count("conversation_messages").Should().Be(completion is "confirm" ? 2 : 1);
        });
    }

    [Theory]
    [InlineData("context memories 1")]
    [InlineData("context instruction 1")]
    [InlineData("omit context item 1")]
    [InlineData("context history 3")]
    public async Task HistoryFollowUpVoiceRefusesOtherSourceKindsAndOutOfRangeNumbers(string phrase)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            var adapter = new HistoryAdapter();
            await using var composed = new Composition(storage, adapter: adapter);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "earlier";
            await model.SubmitConversationAsync();
            await model.ReadConversationAsync();
            model.ComposerBody = "unsent";
            using var voice = Kora.Core.Diagnostics.HostActivity.BeginRoot(new(new(Guid.NewGuid()), storage.Request.SessionId,
                new(Guid.NewGuid()), RequestOrigin.ActivatedVoice), Kora.Core.Diagnostics.HostActivityLayer.Desktop,
                Kora.Core.Diagnostics.HostOperation.Request);
            await model.OpenHistoryFollowUpVoiceAsync(static () => true);
            await model.Invoking(value => value.ExecuteHistoryFollowUpVoiceAsync(
                MixedContextVoiceCommand.Parse("Kora, " + phrase, "Kora")!, static () => true))
                .Should().ThrowAsync<InvalidOperationException>();
            model.CanConfirmHistoryContext.Should().BeFalse();
            model.ComposerBody.Should().Be("unsent");
            adapter.Calls.Should().Be(1);
            model.ClearHistoryContext();
        });
    }

    [Fact]
    public async Task NativeHistoryFollowUpKeepsLocalUiOriginAndComposerSemantics()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            await using var composed = new Composition(storage, adapter: new HistoryAdapter());
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "earlier";
            await model.SubmitConversationAsync();
            await model.ReadConversationAsync();
            model.OpenHistoryContext();
            model.SelectHistoryContext([model.HistoryContextCandidates[0]]);
            model.HistoryContextQuestion = "native question";
            model.ComposerBody.Should().Be("native question");
            await model.ReviewHistoryContextAsync();
            await model.ConfirmHistoryContextAsync();
            model.ConversationUpdates.Should().ContainSingle().Which.Request.Origin.Should().Be(RequestOrigin.LocalUi);
            model.ConversationUpdates.Single().Body.Should().Be("native question");
            model.ComposerBody.Should().BeEmpty();
        });
    }
}
