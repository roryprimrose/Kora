using System.Text.Json;

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData("close")]
    [InlineData("rename")]
    [InlineData("confirm")]
    public async Task VoiceReplyControllerShowsCompletePrivateReviewWithoutActivationAndCompletesExactDecision(string decision)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            var adapter = new MemoryAnswerAdapter();
            await using var composed = new Composition(storage, adapter: adapter);
            await composed.Model.RefreshAsync();
            await composed.Model.SelectAsync(composed.Model.Sessions.Single());
            composed.Model.ComposerBody = "original";
            await composed.Model.SubmitConversationAsync();
            composed.Audit.ExpectedOrigin = Kora.Core.Hosting.RequestOrigin.ActivatedVoice;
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
            var configuration = new Kora.Application.Configuration.ConversationalReplyConfigurationService(
                preferences, admission, native.Audit);
            configuration.Observe();
            typeof(Kora.Application.ViewModels.MainViewModel).GetField("conversationalReplies",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(main, configuration);
            using var responses = new ResponseWindowController(main,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<ResponseWindowController>.Instance);
            using var controller = new SessionsWindowController(main, composed.Workspace, native.Evidence,
                composed.Access, Microsoft.Extensions.Logging.Abstractions.NullLogger<SessionsViewModel>.Instance,
                conversation: composed.Conversation);
            ResponseWindow? surface = null;
            controller.CreateInteraction = (state, owner) => surface = responses.PrepareSessions(state, owner, controller.Open);
            controller.Bind();
            await controller.ShowInteractionAsync(true, static () => true);
            var model = (SessionsViewModel)surface!.SessionView.DataContext!;
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "native private composer";
            main.IsSpeechResponseEnabled.Should().BeTrue();
            main.HasVoiceConsent.Should().BeTrue();
            main.IsVoiceEnabled.Should().BeTrue();
            model.CanCompose.Should().BeTrue();
            var opened = new TaskCompletionSource<Window>(TaskCreationOptions.RunContinuationsAsynchronously);
            var readback = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var observation = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (string.Equals(window.Title, $"Review reply to {main.AssistantName}'s latest answer", StringComparison.Ordinal))
                { opened.TrySetResult(window); }
            });
            main.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(main.Transcript), StringComparison.Ordinal)
                    && main.Transcript.StartsWith("Readback complete.", StringComparison.Ordinal))
                { readback.TrySetResult(); }
            };
            native.Voice.PublishTranscript(main.AssistantName + ", reply to latest answer PRIVATE_VOICE_BODY");
            Window review;
            try { review = await opened.Task.WaitAsync(TimeSpan.FromSeconds(20), storage.Token); }
            catch (TimeoutException exception)
            {
                throw new InvalidOperationException("Voice review did not open: " + main.Transcript + " / "
                    + main.ResponseBody + " / " + model.ConversationStatus, exception);
            }
            await readback.Task.WaitAsync(TimeSpan.FromSeconds(20), storage.Token);
            review.ShowActivated.Should().BeFalse();
            var reader = review.GetVisualDescendants().OfType<TextBox>().Single();
            reader.Text.Should().Contain("PRIVATE_VOICE_BODY").And.Contain(model.ConversationMessages.Single().AssistantResponse!.Body);
            speech.Texts.Should().ContainSingle().Which.Should().Contain("latest answer")
                .And.NotContain("PRIVATE_VOICE_BODY").And.NotContain(model.ConversationMessages.Single().AssistantResponse!.Body);
            model.ComposerBody.Should().Be("native private composer");
            model.HasAssistantReply.Should().BeFalse();
            if (decision is "rename")
            {
                await main.SetAssistantNameAsync("Nova");
                main.AssistantName.Should().Be("Nova");
                main.IsVoiceEnabled.Should().BeTrue();
            }
            else if (decision is "confirm")
            {
                review.IsVisible.Should().BeTrue("the pending reader remains open before separate activation");
                await main.BeginPushToTalkAsync();
                review.IsVisible.Should().BeTrue("ordinary push-to-talk preparation does not replace the reviewed reply");
                await main.EndPushToTalkAsync();
                review.IsVisible.Should().BeTrue("ending capture does not replace the reviewed reply");
                var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                main.PropertyChanged += (_, args) =>
                {
                    if (string.Equals(args.PropertyName, nameof(main.Transcript), StringComparison.Ordinal)
                        && main.Transcript.StartsWith($"{main.AssistantName} answered your reply.", StringComparison.Ordinal))
                    { answered.TrySetResult(); }
                };
                native.Voice.PublishTranscript(main.AssistantName + ", confirm answer reply");
                try { await answered.Task.WaitAsync(TimeSpan.FromSeconds(20), storage.Token); }
                catch (TimeoutException exception)
                { throw new InvalidOperationException("Native confirmation did not complete: " + main.Transcript, exception); }
                await model.ReadConversationAsync();
                model.ConversationMessages.MaxBy(message => message.Sequence)!.Body.Should().Be("PRIVATE_VOICE_BODY");
                model.ComposerBody.Should().Be("native private composer");
            }
            else { review.Close(); }
            review.IsVisible.Should().BeFalse();
            reader.Text.Should().BeEmpty();
            if (decision is "rename")
            {
                await main.BeginPushToTalkAsync();
                await main.EndPushToTalkAsync();
                var refused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                main.PropertyChanged += (_, args) =>
                {
                    if (string.Equals(args.PropertyName, nameof(main.Transcript), StringComparison.Ordinal)
                        && main.Transcript.StartsWith("Answer reply was not confirmed.", StringComparison.Ordinal))
                    { refused.TrySetResult(); }
                };
                native.Voice.PublishTranscript("Nova, confirm answer reply");
                await refused.Task.WaitAsync(TimeSpan.FromSeconds(20), storage.Token);
                main.Transcript.Should().NotContain("PRIVATE_VOICE_BODY");
                model.ComposerBody.Should().Be("native private composer");
            }
            adapter.Calls.Should().Be(decision is "confirm" ? 2 : 1,
                "only a current separate confirmation invokes a model");
            await main.ExitAsync();
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoiceReplyUsesOnlyLatestDisplayedAnswerAndPreservesNativeComposer(bool nativeLatest)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var adapter = new MemoryAnswerAdapter();
        await using var composition = new Composition(f, adapter: adapter);
        var model = composition.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        model.ComposerBody = "earlier original";
        await model.SubmitConversationAsync();
        model.ComposerBody = "latest original must not be included";
        await model.SubmitConversationAsync();
        await model.ReadConversationAsync();
        var latest = model.ConversationMessages.MaxBy(message => message.Sequence)!;
        model.ComposerBody = "private native composer untouched";
        if (nativeLatest) { await model.ReplyToAnswerAsync(latest); }
        composition.Audit.ExpectedOrigin = Kora.Core.Hosting.RequestOrigin.ActivatedVoice;
        using var activity = Kora.Core.Diagnostics.HostActivity.BeginRoot(new(new(Guid.NewGuid()),
            model.SelectedSessionRecord!.Authority.SessionId, new(Guid.NewGuid()), Kora.Core.Hosting.RequestOrigin.ActivatedVoice),
            Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request);
        const string body = "  private spoken follow-up  ";
        using var review = await model.ReviewAssistantReplyVoiceAsync(body, static () => true);
        review.IsCurrent.Should().BeTrue();
        review.Text.Should().Contain(body).And.Contain(latest.AssistantResponse!.Body).And.NotContain(latest.Body);
        adapter.Calls.Should().Be(2);
        var receipt = await review.ConfirmAsync();
        receipt.Should().NotBeNull(model.ConversationStatus);
        receipt!.Message.Body.Should().Be(body);
        receipt.Message.Request.Origin.Should().Be(Kora.Core.Hosting.RequestOrigin.ActivatedVoice);
        receipt.Message.AssistantResponse.Should().NotBeNull();
        model.ComposerBody.Should().Be("private native composer untouched");
        model.HasAssistantReply.Should().Be(nativeLatest);
        adapter.Calls.Should().Be(3);
        using var wire = JsonDocument.Parse(adapter.Wire!);
        wire.RootElement.GetProperty("UserRequest").GetString().Should().Be(body);
        wire.RootElement.GetProperty("Tools").GetArrayLength().Should().Be(0);
        using var evidence = JsonDocument.Parse(wire.RootElement.GetProperty("Evidence").EnumerateArray()
            .Single().GetProperty("Content").GetString()!);
        evidence.RootElement.GetProperty("Sequence").GetInt64().Should().Be(latest.Sequence);
        evidence.RootElement.GetProperty("Role").GetString().Should().Be("ASSISTANT");
        await review.ConfirmAsync();
        adapter.Calls.Should().Be(3);
        (await f.Store.ReadConversationDraftAsync(receipt.Message.Request.SessionId, f.Token)).Draft.Body.Should().BeNull();
        model.Close();
    }

    [Fact]
    public async Task VoiceReplyRefusesOlderNativeSourceWithoutAlteringReplyOrComposer()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var adapter = new MemoryAnswerAdapter();
        await using var composition = new Composition(f, adapter: adapter);
        var model = composition.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        model.ComposerBody = "earlier";
        await model.SubmitConversationAsync();
        model.ComposerBody = "later";
        await model.SubmitConversationAsync();
        await model.ReadConversationAsync();
        await model.ReplyToAnswerAsync(model.ConversationMessages[0]);
        model.ComposerBody = "native body";
        await model.ReviewAssistantReplyAsync();
        var source = model.ReplySourceText;
        var nativeReview = model.ReplyReviewText;
        using var activity = Kora.Core.Diagnostics.HostActivity.BeginRoot(
            Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.ActivatedVoice),
            Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request);
        await model.Invoking(value => value.ReviewAssistantReplyVoiceAsync("voice body", static () => true))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage(SessionsViewModel.OlderNativeReplyRefusal);
        model.HasAssistantReply.Should().BeTrue();
        model.ReplySourceText.Should().Be(source);
        model.ReplyReviewText.Should().Be(nativeReview);
        model.CanConfirmAssistantReply.Should().BeTrue();
        model.ComposerBody.Should().Be("native body");
        adapter.Calls.Should().Be(2);
        f.Count("conversation_messages").Should().Be(2);
        model.Close();
    }

    [Theory]
    [InlineData("new-answer")]
    [InlineData("page")]
    [InlineData("expiry")]
    [InlineData("privacy")]
    [InlineData("native-reply")]
    [InlineData("cancel")]
    public async Task VoiceReplyRefusesChangedLatestSourceOrExpiredReviewWithoutFallback(string change)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var adapter = new MemoryAnswerAdapter();
        await using var composition = new Composition(f, adapter: adapter);
        var model = composition.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        model.ComposerBody = "original";
        await model.SubmitConversationAsync();
        await model.ReadConversationAsync();
        model.ComposerBody = "native composer untouched";
        SessionsViewModel.AssistantReplyVoiceReview review;
        using (Kora.Core.Diagnostics.HostActivity.BeginRoot(
            Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.ActivatedVoice),
            Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request))
        { review = await model.ReviewAssistantReplyVoiceAsync("private voice follow-up", static () => true); }
        using (review)
        {
            if (change is "new-answer") { await model.SubmitConversationAsync(); model.ComposerBody = "native composer untouched"; }
            if (change is "page") { await model.ReadConversationAsync(); }
            if (change is "expiry") { f.Time.Now = f.Time.Now.AddSeconds(60); }
            if (change is "privacy") { composition.Access.ControlRevision++; }
            if (change is "native-reply") { await model.ReplyToAnswerAsync(model.ConversationMessages.Single()); }
            if (change is "cancel") { review.Dispose(); }
            review.IsCurrent.Should().BeFalse();
            review.Text.Should().BeEmpty();
            var calls = adapter.Calls;
            using var activity = Kora.Core.Diagnostics.HostActivity.BeginRoot(
                Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.ActivatedVoice),
                Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request);
            (await review.ConfirmAsync()).Should().BeNull();
            adapter.Calls.Should().Be(calls);
            f.Count("conversation_messages").Should().Be(change is "new-answer" ? 2 : 1);
            model.ComposerBody.Should().Be(change is "privacy" ? string.Empty : "native composer untouched");
        }
        model.Close();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task NativeExactAnswerReplyReviewsUnchangedComposerThenRetainsGenuineLocalAnswer(int surface)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new MemoryAnswerAdapter();
            await using var composition = new Composition(f, adapter: adapter);
            var model = composition.Model;
            var owner = new SessionsPresentationOwner(model);
            var primary = surface == 2;
            var interaction = new SessionInteractionView { DataContext = model };
            Window window = primary ? new Window { Content = interaction, DataContext = model, Width = 1200, Height = 1000 }
                : surface == 1 ? new CompactSessionWindow(model, owner) : new ChatTestWindow(model, owner);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                var target = model.SelectedSessionRecord!;
                model.ComposerBody = "Earlier original USER must not enter the reply envelope.";
                await model.SubmitConversationAsync();
                adapter.Next = () => Task.FromResult(new Kora.Application.Dependencies.ModelProviderReply(
                    ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("A different latest answer, never substitute this.", null)));
                model.ComposerBody = "Another independent question in this conversation.";
                await model.SubmitConversationAsync();
                adapter.Next = null;
                await model.ReadConversationAsync();
                var source = model.ConversationMessages[0];
                const string followup = "  expand the second point\r\n e\u0301  ";
                var chat = primary ? interaction : (window as ChatTestWindow)?.Chat;
                var composer = chat is null ? window.FindControl<TextBox>("ConversationComposer")!
                    : chat.FindControl<TextBox>("SessionComposer")!;
                composer.Text = followup;
                if (window is CompactSessionWindow) { window.FindControl<ListBox>("AnswerSourceRecords")!.ScrollIntoView(source); }
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                var reply = window.GetVisualDescendants().OfType<Button>()
                    .Single(button => string.Equals(button.Name, "ReplyToAssistantAnswer", StringComparison.Ordinal)
                        && ReferenceEquals(button.DataContext, source));
                reply.DataContext.Should().BeSameAs(source);
                reply.IsEnabled.Should().BeTrue();
                AutomationProperties.GetName(reply).Should().Contain("exact");
                reply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await (chat?.Operation ?? owner.ReplyOperation);
                model.HasAssistantReply.Should().BeTrue(model.ConversationStatus);
                model.ComposerBody.Should().Be(followup);
                model.ReplySourceText.Should().Contain(source.AssistantResponse!.Body).And.NotContain(source.Body);
                adapter.Calls.Should().Be(2, "choosing Reply is not model execution");
                var panel = window.GetVisualDescendants().OfType<AssistantReplyPanel>().Single();
                await model.SubmitConversationAsync();
                model.CanConfirmAssistantReply.Should().BeTrue(model.ConversationStatus);
                model.ReplyReviewText.Should().Contain(source.AssistantResponse.Body).And.Contain(followup)
                    .And.NotContain(source.Body).And.Contain("1 / 16 evidence items");
                f.Count("conversation_messages").Should().Be(2);
                adapter.Calls.Should().Be(2);
                var confirm = panel.GetVisualDescendants().OfType<Button>()
                    .Single(button => string.Equals(button.Name, "ConfirmAssistantReply", StringComparison.Ordinal));
                confirm.IsEnabled.Should().BeTrue();
                if (primary)
                {
                    confirm.Focus().Should().BeTrue();
                    window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                }
                else { confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
                await panel.Operation;
                adapter.Calls.Should().Be(3);
                var retained = (await f.Store.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Token)).Messages;
                retained.Should().HaveCount(3);
                retained[0].Should().Be(source);
                retained[2].Body.Should().Be(followup);
                retained[2].Request.SessionId.Should().Be(target.Authority.SessionId);
                retained[2].Generation.Should().Be(target.Authority.Generation);
                retained[2].AssistantResponse!.Body.Should().Be("Answer from reviewed session fact.");
                retained[2].Outcome.Should().Be(ModelTurnOutcome.Succeeded);
                using var wire = JsonDocument.Parse(adapter.Wire!);
                wire.RootElement.GetProperty("UserRequest").GetString().Should().Be(followup);
                wire.RootElement.GetProperty("ToolMode").GetInt32().Should().Be((int)ModelToolMode.None);
                wire.RootElement.GetProperty("Tools").GetArrayLength().Should().Be(0);
                var evidence = wire.RootElement.GetProperty("Evidence").EnumerateArray().Single();
                evidence.GetProperty("Disclosure").GetInt32().Should().Be((int)ModelEvidenceDisclosure.LocalOnly);
                using var content = JsonDocument.Parse(evidence.GetProperty("Content").GetString()!);
                content.RootElement.GetProperty("Role").GetString().Should().Be("ASSISTANT");
                content.RootElement.GetProperty("Sequence").GetInt64().Should().Be(source.Sequence);
                content.RootElement.GetProperty("Body").GetString().Should().Be(source.AssistantResponse.Body);
                model.HasAssistantReply.Should().BeFalse();
                model.ComposerBody.Should().BeEmpty();
                await model.ConfirmAssistantReplyAsync();
                adapter.Calls.Should().Be(3, "confirmation cannot be replayed");
                f.Count("scoped_grants").Should().Be(0);
                f.Count("host_questions").Should().Be(0);
                f.Count("reviewed_memory").Should().Be(0);
                (await f.Store.ReadConversationDraftAsync(target.Authority.SessionId, f.Token)).Draft.Body.Should().BeNull();
            }
            finally { owner.Revoke(); window.Close(); }
        });
    }

    [Theory]
    [InlineData("body")]
    [InlineData("page")]
    [InlineData("cancel")]
    [InlineData("selection")]
    [InlineData("privacy")]
    [InlineData("stale-local")]
    [InlineData("wrong-row")]
    [InlineData("presenter")]
    [InlineData("expiry")]
    [InlineData("discard")]
    [InlineData("origin")]
    public async Task ExactReplyChangesRefuseStaleSendWithoutPlainBodyFallbackAndPreserveUnsentPolicy(string change)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var original = f.Request.SessionId;
        f.Request = InteractionStorageFixture.NewRequest();
        await f.AdmitAsync(newSession: true);
        await WindowsSqliteConversationTests.FinishInitial(f);
        var adapter = new MemoryAnswerAdapter();
        await using var composition = new Composition(f, adapter: adapter);
        var model = composition.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
        model.ComposerBody = "original";
        await model.SubmitConversationAsync();
        await model.ReadConversationAsync();
        var source = model.ConversationMessages.Single();
        model.ComposerBody = "expand the second point";
        var presenter = true;
        await model.ReplyToAnswerAsync(source, () => presenter);
        await model.ReviewAssistantReplyAsync();
        model.CanConfirmAssistantReply.Should().BeTrue(model.ConversationStatus);
        if (change is "body") { model.ComposerBody += " unchanged source, edited request"; }
        if (change is "page") { await model.ReadConversationAsync(); }
        if (change is "cancel") { model.CancelAssistantReply(); }
        if (change is "presenter") { presenter = false; }
        if (change is "expiry") { f.Time.Now = f.Time.Now.AddMinutes(1); }
        if (change is "discard")
        {
            model.DecideComposerDraft = () => Task.FromResult(ComposerDraftDecision.Discard);
            await model.DiscardComposerBufferAsync();
        }
        if (change is "privacy") { composition.Access.CanInspect = false; composition.Access.ControlRevision++; }
        if (change is "stale-local")
        {
            presenter = false;
            await model.SubmitLocalAnswerAsync();
            model.ConversationStatus.Should().Contain("Reply mode requires");
            model.HasAssistantReply.Should().BeTrue();
        }
        if (change is "origin")
        {
            using var root = Kora.Core.Diagnostics.HostActivity.BeginRoot(
                Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.HostSystem),
                Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request);
            await model.ConfirmAssistantReplyAsync();
            model.ConversationStatus.Should().Contain("only be done by you in the Kora window");
        }
        if (change is "wrong-row")
        {
            await model.ReplyToAnswerAsync(source with { });
            model.ConversationStatus.Should().Contain("currently displayed");
            model.CancelAssistantReply();
        }
        if (change is "selection")
        {
            await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId != original));
            model.ComposerBody = "other session untouched";
            await model.SelectAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
            model.HasAssistantReply.Should().BeTrue("returning must not silently make a stale reply ordinary input");
            await model.SubmitConversationAsync();
        }
        if (change is not "origin") { await model.ConfirmAssistantReplyAsync(); }
        adapter.Calls.Should().Be(1);
        f.Count("conversation_messages").Should().Be(1);
        model.ComposerBody.Should().Be(change is "privacy" or "discard" ? string.Empty
            : change is "body" ? "expand the second point unchanged source, edited request" : "expand the second point");
        if (change is "page")
        {
            model.ReplyReviewText.Should().BeEmpty();
            await model.SubmitConversationAsync();
            adapter.Calls.Should().Be(1);
            model.HasAssistantReply.Should().BeTrue();
            model.CancelAssistantReply();
            await model.SubmitConversationAsync();
            adapter.Calls.Should().Be(2, "explicit Cancel restores ordinary submission, not before");
        }
        model.Close();
    }

    [Fact]
    public async Task CancelExactReplySuppressesLateAnswerAndJoinsNonCooperativeProvider()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var adapter = new MemoryAnswerAdapter();
        await using var composition = new Composition(f, adapter: adapter);
        var model = composition.Model;
        await model.RefreshAsync();
        await model.SelectAsync(model.Sessions.Single());
        model.ComposerBody = "original";
        await model.SubmitConversationAsync();
        await model.ReadConversationAsync();
        await model.ReplyToAnswerAsync(model.ConversationMessages.Single());
        model.ComposerBody = "expand the second point";
        await model.ReviewAssistantReplyAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<Kora.Application.Dependencies.ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        adapter.Next = () => { entered.SetResult(); return release.Task; };
        var sending = model.ConfirmAssistantReplyAsync();
        await entered.Task.WaitAsync(f.Token);
        model.CancelAssistantReply();
        await sending;
        composition.Turns.IsQuiescent.Should().BeFalse("cancel is not resource quiescence");
        model.ComposerBody.Should().Be("expand the second point");
        release.SetResult(new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("late forbidden answer", null)));
        await composition.Turns.DisposeAsync();
        model.ConversationMessages.Should().NotContain(row => row.AssistantResponse != null && row.AssistantResponse.Body == "late forbidden answer");
        var retained = (await f.Store.ReadConversationPageAsync(model.SelectedSessionRecord!.Authority.SessionId, null, 25, f.Token)).Messages;
        retained.Should().NotContain(row => row.AssistantResponse != null && row.AssistantResponse.Body == "late forbidden answer");
        model.ComposerBody.Should().Be("expand the second point");
        model.Close();
    }
}
