using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Application.Skills;
using Kora.Core.Artifacts;
using Kora.Core.Dependencies;
using Kora.Core.Voice;
using Kora.Core.Hosting;
using Kora.Core.Skills;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Skills;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(false, false, false, false, false)]
    [InlineData(false, true, false, false, false)]
    [InlineData(true, false, false, false, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(false, false, true, false, false)]
    [InlineData(true, true, true, false, false)]
    [InlineData(false, false, false, true, false)]
    [InlineData(true, false, false, true, false)]
    [InlineData(false, false, true, true, false)]
    [InlineData(false, false, false, true, true)]
    [InlineData(true, false, false, true, true)]
    public async Task NamedSkillOriginalTypedOrVoiceChoiceAndNativeKeyboardUseRetainCanonicalAnswer(
        bool voice, bool sharedChoice, bool stop, bool parameterized, bool questionDriven)
        => await RunNamedSkillWindow(voice, sharedChoice, stop, parameterized, questionDriven, false);

    internal async Task RunNamedSkillWindow(
        bool voice, bool sharedChoice, bool stop, bool parameterized, bool questionDriven, bool commands)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var pending = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var adapter = new HistoryAdapter { Pending = stop ? pending.Task : null, Entered = entered };
            await using var composed = new Composition(f, adapter: adapter);
            composed.Audit.ExpectedOrigin = voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var native = new NativeUxFixtureSession(parent, syntheticVoice: voice);
            var speech = new SkillReadSpeech();
            if (voice && (commands || sharedChoice && !stop && !parameterized)) { native.SpeechOverride = speech; }
            await native.InitializeAsync();
            var store = new WindowsOwnedDeclarativeSkillStore(native);
            var document = OwnedDeclarativeSkillDocument.Create("example", "1.0.0", "concise-review", "Description",
                parameterized ? "Review ${input:topic}" : "Literal guidance\nowned skill invoke",
                guidanceFormat: parameterized ? OwnedSkillGuidanceFormat.RequiredLiteralInputs : OwnedSkillGuidanceFormat.Literal);
            await store.Publish(document, static () => true, commit => Task.FromResult(commit()), native.Token);
            await using var admission = new OwnedSkillControlAdmission(native.Interactions, native.Interactions, new(native.Tasks));
            var owned = new OwnedSkillInvocationWorkflow(store, admission, composed.Access, f.Store, composed.Workspace,
                composed.Conversation, native.Audit, f.Time, new NamedNativeUsePolicy());
            var reader = new InvocationReader();
            var discovery = new SharedSkillDiscoveryService(new LocalSharedSkillPreferences(native), reader, native.SharedAdmission,
                native.Audit, NullLogger<SharedSkillDiscoveryService>.Instance);
            await discovery.LoadSourcesAsync(static () => true, native.Token);
            await discovery.RegisterAsync("explicit native root selection", static () => true, native.Token);
            await using var sharedUse = new SharedSkillUseAdmission(native.Interactions, native.Interactions, new(native.Tasks));
            var shared = new SharedSkillInvocationWorkflow(discovery, sharedUse, composed.Access, f.Store, composed.Workspace,
                composed.Conversation, native.Audit, f.Time);
            var catalogue = new NamedSkillCatalogue(store, new(store, admission, native.Audit), discovery,
                composed.Access, new NamedNativeUsePolicy(), f.Time);
            HostQuestionVoiceReplyService? replies = null;
            using var host = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance,
                service => replies = native.Main.BindQuestionVoiceReplies(service, f.Time,
                    NullLogger<HostQuestionVoiceReplyService>.Instance));
            await using var replyLifetime = replies;
            host.BindPrivateRevision(static () => 1);
            using var questions = new QuestionWindowController(native.Main, host, native.VersionQuery, new HostBoundary(),
                new(NullLogger<NativeDetailRenderer>.Instance), static () => true,
                NullLogger<QuestionWindowController>.Instance, static () => 1);
            questions.BindSkillReadTasks(new(f.Tasks));
            await using var controller = new NamedSkillInvocationController(native.Main, catalogue, owned, shared,
                static () => true, static () => 1, NullLogger<NamedSkillInvocationController>.Instance, questions);
            controller.Bind();
            NamedSkillInvocationWindow? invocation = null;
            var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var observation = Window.WindowOpenedEvent.AddClassHandler<NamedSkillInvocationWindow>((window, _) =>
            { invocation = window; opened.TrySetResult(); });
            var questionShown = new TaskCompletionSource<QuestionWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var questionObservation = Window.WindowOpenedEvent.AddClassHandler<QuestionWindow>((window, _) => questionShown.TrySetResult(window));
            try
            {
                if (voice)
                {
                    native.Main.BindVoiceOwnershipGate(static () => true);
                    await native.Main.SetVoiceConsentAsync(true);
                    await native.Main.BeginPushToTalkCommand.ExecuteAsync();
                    await native.Voice.Started.Task.WaitAsync(TimeSpan.FromSeconds(20), native.Token);
                    await native.Main.EndPushToTalkCommand.ExecuteAsync();
                    native.Voice.PublishTranscript(native.Main.AssistantName + ", use skill concise-review");
                    await opened.Task.WaitAsync(TimeSpan.FromSeconds(20), native.Token);
                }
                else
                {
                    native.Main.CommandText = "use skill concise-review";
                    await native.Main.RunTypedCommand.ExecuteAsync();
                }
                var window = invocation ?? throw new InvalidOperationException("No named skill review window.");
                window.Instructions.Text.Should().BeNullOrEmpty();
                window.Choices.Items.Should().BeEmpty();
                adapter.Calls.Should().Be(0);
                async Task Press(string label)
                {
                    var buttons = ((StackPanel)((ScrollViewer)window.View.Content!).Content!).Children.OfType<Button>();
                    var button = buttons.Single(button => Equals(button.Content, label));
                    button.Focus().Should().BeTrue();
                    window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                    window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                    await controller.ActiveOperation;
                }
                async Task Command(string text)
                {
                    if (voice)
                    {
                        await native.Main.BeginPushToTalkCommand.ExecuteAsync();
                        await native.Main.EndPushToTalkCommand.ExecuteAsync();
                        native.Voice.PublishTranscript(native.Main.AssistantName + ", " + text);
                        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(static () => { },
                            Avalonia.Threading.DispatcherPriority.Background);
                        await controller.ActiveOperation;
                    }
                    else
                    {
                        native.Main.CommandText = text;
                        await native.Main.RunTypedCommand.ExecuteAsync();
                    }
                }
                if (voice && sharedChoice && !stop && !parameterized && !commands)
                {
                    var inspecting = Press("Hear exact inspection scope and answer read consent by voice");
                    if (await Task.WhenAny(questionShown.Task, inspecting) == inspecting)
                    { throw new InvalidOperationException(window.Status.Text); }
                    var consent = await questionShown.Task.WaitAsync(TimeSpan.FromSeconds(20), native.Token);
                    var model = ((QuestionView)consent.Content!).State;
                    model.Question.Spec.Text.Should().Contain("all bounded saved owned packages")
                        .And.Contain("every already registered shared root").And.NotContain("file count");
                    window.Choices.Items.Should().BeEmpty();
                    adapter.Calls.Should().Be(0);
                    await native.Voice.ReplyStarted.Task.WaitAsync(TimeSpan.FromSeconds(20), native.Token);
                    native.Voice.PublishTranscript("Read skill source concise-review");
                    await inspecting.WaitAsync(TimeSpan.FromSeconds(20), native.Token);
                    speech.Texts.Should().Contain(model.Question.Spec.Text);
                }

                else { await Press("Inspect saved and registered skill files locally (read consent)"); }
                window.Choices.Items.Should().HaveCount(2, window.Status.Text);
                window.Choices.SelectedIndex.Should().Be(-1);
                window.Instructions.Text.Should().BeNullOrEmpty();
                if (commands) { await Command(sharedChoice ? "skill choice 2" : "skill choice 1"); }
                else
                {
                    native.Main.CommandText = sharedChoice ? "skill choice 2" : "skill choice 1";
                    await native.Main.RunTypedCommand.ExecuteAsync();
                }
                window.Instructions.Text.Should().Contain(sharedChoice ? reader.Text : document.Guidance,
                    window.Status.Text + "; " + native.Main.Transcript);
                window.Confirm.IsEnabled.Should().BeFalse();
                if (commands) { await Command("skill enable"); await Command("skill targets"); }
                else { await Press("Enable exact reviewed revision once"); await Press("Refresh existing Active conversations"); }
                window.Targets.SelectedIndex.Should().Be(-1);
                // Spoken read consent records its own host question session; metadata pages order by session ID.
                var targetIndex = window.Targets.Items.Cast<SharedSkillConversationTarget>().ToList()
                    .FindIndex(target => target.Entry.Authority.SessionId == f.Request.SessionId);
                targetIndex.Should().BeGreaterThanOrEqualTo(0, "the original Active conversation must be offered");
                if (commands) { await Command("skill target " + (targetIndex + 1)); }
                else
                {
                    window.Targets.Focus().Should().BeTrue();
                    for (var step = 0; step <= targetIndex; step++)
                    {
                        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                        window.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                    }
                }
                window.Targets.SelectedIndex.Should().Be(targetIndex);
                ((SharedSkillConversationTarget)window.Targets.SelectedItem!).Entry.Authority.SessionId
                    .Should().Be(f.Request.SessionId);
                const string body = "  literal original e\u0301; owned skill invoke; Lock  ";
                if (commands) { await Command("skill request " + body); }
                else { window.Request.Focus().Should().BeTrue(); window.KeyTextInput(body); }
                window.Request.Text.Should().Be(body);
                if (parameterized && !questionDriven)
                {
                    var input = window.LiteralInputs.Inputs["topic"];
                    input.Focus().Should().BeTrue();
                    window.KeyTextInput("literal ${input:topic} e\u0301");
                }
                if (questionDriven)
                {
                    var preparing = Press("Review exact invocation");
                    var question = await questionShown.Task.WaitAsync(TimeSpan.FromSeconds(20), native.Token);
                    adapter.Calls.Should().Be(0);
                    if (voice)
                    {
                        var answerByVoice = question.FindControl<Button>("AnswerByVoice")!;
                        await WaitForSkillButton(answerByVoice, native.Token);
                        answerByVoice.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                        await native.Voice.ReplyStarted.Task.WaitAsync(TimeSpan.FromSeconds(20), native.Token);
                        native.Voice.PublishTranscript("literal ${input:topic} e\u0301");
                    }
                    else { await AnswerSkillQuestion(question, "literal ${input:topic} e\u0301", native.Token); }
                    await preparing.WaitAsync(TimeSpan.FromSeconds(20), native.Token);
                }
                else if (commands) { await Command("skill review invocation"); }
                else { await Press("Review exact invocation"); }
                window.Confirm.IsEnabled.Should().BeTrue();
                if (sharedChoice) { window.Confirmation.Text.Should().Contain(body); }
                else
                {
                    using var preview = JsonDocument.Parse(window.Confirmation.Text!);
                    preview.RootElement.GetProperty("UserRequest").GetString().Should().Be(body);
                    preview.RootElement.GetProperty("Evidence").GetArrayLength().Should().Be(parameterized ? 3 : 2);
                }
                adapter.Calls.Should().Be(0);
                if (commands && voice)
                {
                    var readback = speech.Texts.Single(text => text.StartsWith("Use skill concise-review", StringComparison.Ordinal));
                    readback.Should().Contain("revision").And.Contain(
                        ((SharedSkillConversationTarget)window.Targets.SelectedItem!).Entry.Metadata!.Name.Value);
                    readback.Should().NotContain(body).And.NotContain(document.Guidance).And.NotContain(reader.Text);
                }
                if (stop)
                {
                    window.Confirm.Focus().Should().BeTrue();
                    window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                    window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                    await entered.Task.WaitAsync(TimeSpan.FromSeconds(20), native.Token);
                    var joining = controller.CloseAndWait();
                    joining.IsCompleted.Should().BeFalse("the actual model deliberately ignores cancellation");
                    controller.ActiveOperation.IsCompleted.Should().BeFalse();
                    pending.SetResult(new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate,
                        new("late answer must not be disclosed", null)));
                    await joining;
                    var cancelled = (await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token)).Messages.Single();
                    cancelled.Body.Should().Be(body);
                    cancelled.AssistantResponse.Should().BeNull();
                    cancelled.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
                    adapter.Calls.Should().Be(1);
                    window.Instructions.Text.Should().BeEmpty();
                    window.Request.Text.Should().BeEmpty();
                    return;
                }
                if (commands) { await Command("skill confirm invocation"); }
                else { await Press("Confirm exact invocation once"); }
                adapter.Calls.Should().Be(1);
                window.Status.Text.Should().Contain("Succeeded").And.Contain("earlier ASSISTANT");
                var retained = (await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token)).Messages.Single();
                retained.Body.Should().Be(body);
                retained.Request.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                retained.AssistantResponse!.Body.Should().Be("earlier ASSISTANT");
                using var wire = JsonDocument.Parse(adapter.Wire!);
                wire.RootElement.GetProperty("UserRequest").GetString().Should().Be(body);
                wire.RootElement.GetProperty("Tools").GetArrayLength().Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
                await controller.CloseAndWait();
                controller.ActiveOperation.IsCompleted.Should().BeTrue();
                window.Instructions.Text.Should().BeEmpty();
                window.Request.Text.Should().BeEmpty();
                window.Confirmation.Text.Should().BeEmpty();
            }

            finally { await controller.CloseAndWait(); }
        });
    }

    private sealed class NamedNativeUsePolicy : IArtifactUsePolicy
    {
        public event EventHandler? Changed { add { } remove { } }
        public long Revision => 0;
        public bool IsDisabled(string identity) => false;
        public bool IsRevisionAllowed(string identity, string digest) => true;
    }

    internal sealed class SkillReadSpeech : ITextToSpeechService
    {
        private static readonly SpeechVoice Voice = new("fixture.skill-read", "Synthetic voice", "en-US", SpeechVoiceGender.Female);
        private static readonly AudioOutputDevice Output = new("fixture.skill-read", "Synthetic output");
        internal List<string> Texts { get; } = [];
        public bool IsSpeaking => false;
        public SpeechPlaybackFrame PlaybackFrame => SpeechPlaybackFrame.Inactive;
        public void InvalidateOutput() { }
        public IReadOnlyList<SpeechProvider> GetProviders() =>
            [new(SpeechProviderIds.Windows, "Synthetic provider", "No engine or endpoint.", true, true, null, Voice.Id)];
        public IReadOnlyList<SpeechVoice> GetVoices() => [Voice];
        public SpeechVoice GetDefaultVoice() => Voice;
        public IReadOnlyList<AudioOutputDevice> GetOutputDevices() => [Output];
        public AudioOutputDevice GetDefaultOutputDevice() => Output;
        public Task SpeakAsync(string text, SpeechVoice voice, AudioOutputDevice outputDevice,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Texts.Add(text);
            return Task.CompletedTask;
        }
        public Task InstallProviderAsync(string providerId, IProgress<SpeechProviderInstallProgress> progress,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task RemoveProviderAsync(string providerId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Collection(nameof(HeadlessUiTestGroup))]
    public sealed class NamedSkillVoiceWindowTests
    {
        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public Task ExactNamedWindowCommandsCompleteTheReviewedInvocationWithoutSpeakingTaskOrGuidance(bool voice, bool shared) =>
            new SessionsConversationTests().RunNamedSkillWindow(voice, shared, false, false, false, true);
    }
}
