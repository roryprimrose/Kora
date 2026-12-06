using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Skills;
using Kora.Application.Tools;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Skills;
using Kora.Core.Storage;
using Kora.Core.Voice;
using Kora.NativeUxFixture;
using Kora.Windows.Skills;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class ObservationWorkflowWindowTests
{
    [Theory]
    [InlineData("save", "current", false)]
    [InlineData("save", "current", true)]
    [InlineData("close", "current", false)]
    [InlineData("close", "current", true)]
    [InlineData("save", "mismatch", false)]
    [InlineData("close", "mismatch", false)]
    [InlineData("save", "speech-forbidden", false)]
    [InlineData("save", "speech-stale", false)]
    [InlineData("save", "draft-change", false)]
    [InlineData("close", "privacy-change", false)]
    [InlineData("save", "owner-change", false)]
    [InlineData("save", "call-change", false)]
    [InlineData("save", "capture-loss", false)]
    [InlineData("save", "native-cancel", false)]
    [InlineData("save", "reentrant", false)]
    public async Task SpokenWorkflowStagesCompleteOnlyTheDisplayedSaveOrDiscardWithoutSpeakingSource(
        string operation, string boundary, bool hosted)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var f = new NativeUxFixtureSession(parent, syntheticVoice: true);
            var speech = new WorkflowConfirmationSpeech();
            f.SpeechOverride = speech;
            await f.InitializeAsync();
            f.Main.BindVoiceOwnershipGate(static () => true);
            await f.Main.SetVoiceConsentAsync(true);
            await using var admission = new OwnedSkillControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var store = new WindowsOwnedDeclarativeSkillStore(f);
            var audit = new WorkflowAudit(f.Audit);
            var sessions = f.Interactions;
            var model = new NoWorkflowModelAdmission();
            await using var conversation = new SessionConversationService(sessions,
                sessions, f.Sessions, f.Access, model, f.Time,
                NullLogger<SessionConversationService>.Instance);
            var sources = new OwnedSkillInvocationWorkflow(store, admission, f.Access, sessions, f.Sessions,
                conversation, audit, f.Time);
            using var dependencies = new DependencyBootstrapper([], NullLogger<DependencyBootstrapper>.Instance);
            var runtime = new Kora.Tools.Runtime.RecordedRuntimeObservation(dependencies);
            var registry = new ReadOnlyCapabilityRegistry(f.Access, new(), new(), new(new NoWorkflowExecution()),
                new(dependencies), new(runtime), new(runtime), NullLogger<ReadOnlyCapabilityRegistry>.Instance);
            var ownerRevision = 1L;
            await using var controller = new ObservationWorkflowController(f.Main, new(store, admission, audit), sources,
                new(sources, admission, registry, sessions, dependencies, audit, f.Time, store,
                    new WorkflowUsePolicy(), sessions),
                static () => true, () => ownerRevision, NullLogger<ObservationWorkflowController>.Instance);
            controller.Bind();
            await using var editor = new OwnedSkillEditorController(f.Main, new(store, admission, audit), admission,
                static () => true, () => ownerRevision, NullLogger<OwnedSkillEditorController>.Instance, observations: controller);
            editor.Bind();
            using var responses = hosted ? new ResponseWindowController(f.Main, NullLogger<ResponseWindowController>.Instance) : null;
            if (responses is not null)
            {
                controller.BindWorkbench(responses.PrepareWorkbenchOwner,
                    view => responses.ShowHostedView(WorkbenchActivity.ObservationEditor, view));
            }
            var next = new TaskCompletionSource<Control>(TaskCreationOptions.RunContinuationsAsynchronously);
            var observed = new HashSet<Control>();
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (window is ObservationWorkflowWindow) { return; }
                if (window is ResponseWindow shell)
                {
                    shell.LayoutUpdated += (_, _) =>
                    {
                        var tabs = shell.GetVisualDescendants().OfType<NativeReviewTabsView>().SingleOrDefault();
                        var selected = tabs?.GetVisualDescendants().OfType<TabControl>().Single().SelectedItem as TabItem;
                        if (selected?.Content is Control body && observed.Add(body)) { next.TrySetResult(body); }
                    };
                }
                else if (window.Content is Control body) { next.TrySetResult(body); }
            });
            async Task Run(string command)
            { f.Main.CommandText = "owned skill workflow " + command; await f.Main.RunTypedCommand.ExecuteAsync(); }
            async Task Speak(string command)
            {
                var before = f.Voice.StartCalls;
                await f.Main.BeginPushToTalkCommand.ExecuteAsync();
                f.Voice.StartCalls.Should().Be(before + 1);
                await f.Main.EndPushToTalkCommand.ExecuteAsync();
                f.Voice.PublishTranscript(f.Main.AssistantName + ", owned skill workflow " + command);
            }
            const string definition = "{\"steps\":[{\"tool\":\"runtime.get_status\",\"input\":{\"id\":\"local.inference\"}}]}";
            await Run("create inspection 1.0.0");
            await Run("name: Inspect readiness");
            await Run("description: PRIVATE DESCRIPTION NEVER SPOKEN");
            await Run("definition: " + definition);
            await Run("validate");
            await Speak(operation);
            var first = await next.Task.WaitAsync(TimeSpan.FromSeconds(60), f.Token);
            next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var work = controller.ActiveOperation;
            speech.Readbacks.Should().BeEmpty();
            if (operation is "save")
            { first.GetLogicalDescendants().OfType<TextBox>().Single().Text.Should().Contain(definition); }
            if (boundary is "mismatch")
            {
                await Run(operation is "save" ? "confirm-save" : "continue-save");
                Func<Task> genericYes = () => Run("yes");
                await genericYes.Should().ThrowAsync<InvalidOperationException>();
                await Run(operation is "save" ? "discard-draft" : "confirm-save");
                speech.Readbacks.Should().BeEmpty();
                work.IsCompleted.Should().BeFalse();
            }
            if (boundary is "speech-forbidden") { f.Main.SelectedVoice = null; }
            if (boundary is "speech-stale") { speech.BeforeSpeak = () => ownerRevision++; }
            if (boundary is "draft-change") { controller.View!.NameInput.Text = "Changed"; }
            if (boundary is "privacy-change") { f.Main.CloseForObservedPrivacyEvent("workflow", true); }
            if (boundary is "owner-change") { ownerRevision++; }
            if (boundary is "call-change") { await f.Main.EnableManualCallCommand.ExecuteAsync(); }
            if (boundary is "capture-loss")
            {
                await f.Main.BeginPushToTalkCommand.ExecuteAsync();
                await f.Main.EndPushToTalkCommand.ExecuteAsync();
            }
            Task? reentrant = null;
            if (boundary is "reentrant") { speech.BeforeSpeak = () => reentrant = Run("continue-save"); }
            if (boundary is "native-cancel")
            {
                speech.BeforeSpeak = () => first.GetLogicalDescendants().OfType<Button>()
                    .Single(button => Equals(button.Content, "Cancel")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            if (boundary is "current" or "mismatch" or "speech-forbidden" or "speech-stale" or "native-cancel" or "reentrant")
            { await Speak(operation is "save" ? "continue-save" : "discard-draft"); }
            if (boundary is "current" or "mismatch" or "reentrant")
            {
                if (operation is "save")
                {
                    var second = await next.Task.WaitAsync(TimeSpan.FromSeconds(60), f.Token);
                    second.Should().NotBeSameAs(first);
                    (await store.Read("inspection", "1.0.0", f.Token)).Should().BeNull();
                    await Run("continue-save");
                    speech.Readbacks.Should().ContainSingle();
                    await Speak("confirm-save");
                }
                await work.WaitAsync(TimeSpan.FromSeconds(60), f.Token);
                if (reentrant is not null) { await reentrant; }
                if (operation is "save")
                {
                    var saved = await store.Read("inspection", "1.0.0", f.Token);
                    saved.Should().NotBeNull();
                    saved!.Document.Guidance.Should().Be(definition);
                    saved.Document.IsAvailableForInvocation.Should().BeFalse();
                    speech.Readbacks.Should().HaveCount(2).And.OnlyContain(text => text.Contains("Inspect readiness", StringComparison.Ordinal)
                        && text.Contains("inspection", StringComparison.Ordinal) && text.Contains("1.0.0", StringComparison.Ordinal)
                        && text.Contains("1 steps", StringComparison.Ordinal) && text.Contains("Destination folder: 1.0.0", StringComparison.Ordinal)
                        && text.Contains("disabled", StringComparison.Ordinal) && text.Contains("No overwrite", StringComparison.Ordinal));
                    audit.Events.Where(entry => string.Equals(entry.ActionId, "definition.owned-skill.create", StringComparison.Ordinal)).Should().HaveCount(2)
                        .And.OnlyContain(entry => entry.Initiator == SecurityAuditInitiator.VoiceCommand);
                }
                else
                {
                    controller.View.Should().BeNull();
                    speech.Readbacks.Should().ContainSingle().Which.Should().Contain("draft will be lost");
                    (await store.Read("inspection", "1.0.0", f.Token)).Should().BeNull();
                }
            }
            else
            {
                controller.View?.ClearReview();
                await work.WaitAsync(TimeSpan.FromSeconds(60), f.Token);
                (await store.Read("inspection", "1.0.0", f.Token)).Should().BeNull();
                audit.Events.Should().NotContain(entry => string.Equals(entry.ActionId, "definition.owned-skill.create", StringComparison.Ordinal));
                controller.View.Should().NotBeNull("a refused discard must keep the draft");
            }
            speech.Readbacks.Should().OnlyContain(text => !text.Contains(definition, StringComparison.Ordinal)
                && !text.Contains("manifest.yaml", StringComparison.Ordinal) && !text.Contains("PRIVATE DESCRIPTION", StringComparison.Ordinal)
                && !text.Contains("runtime.get_status", StringComparison.Ordinal) && !text.Contains("local.inference", StringComparison.Ordinal));
            model.Calls.Should().Be(0);
            dependencies.Observations.Should().BeEmpty();
        });
    }

    private sealed class NoWorkflowModelAdmission : IModelTurnAdmission
    {
        internal int Calls { get; private set; }
        public bool IsQuiescent => true;
        public Task<ModelTurnAdmission> AdmitAsync(ModelTurnChoice choice, ModelContextEnvelope context,
            ModelHandoffReview? review, CancellationToken token)
        { Calls++; throw new InvalidOperationException("Workflow publication must not execute a model."); }
    }

    private sealed class NoWorkflowExecution : IApplicationInfo
    {
        public string Version => throw new InvalidOperationException("Workflow publication must not run observations.");
    }

    private sealed class WorkflowUsePolicy : Kora.Core.Artifacts.IArtifactUsePolicy
    {
        public event EventHandler? Changed { add { } remove { } }
        public long Revision => 0;
        public bool IsDisabled(string identity) => false;
    }

    private sealed class WorkflowAudit(ISecurityAuditLog inner) : ISecurityAuditLog
    {
        internal List<SecurityAuditEvent> Events { get; } = [];
        public void Write(SecurityAuditEvent entry) { Events.Add(entry); inner.Write(entry); }
    }

    private sealed class WorkflowConfirmationSpeech : ITextToSpeechService
    {
        private static readonly SpeechVoice Voice = new("fixture.workflow", "Synthetic voice", "en-US", SpeechVoiceGender.Female);
        private static readonly AudioOutputDevice Output = new("fixture.workflow", "Synthetic output");
        internal List<string> Readbacks { get; } = [];
        internal Action? BeforeSpeak { get; set; }
        public bool IsSpeaking => false;
        public SpeechPlaybackFrame PlaybackFrame => SpeechPlaybackFrame.Inactive;
        public void InvalidateOutput() { }
        public IReadOnlyList<SpeechProvider> GetProviders() => [new(SpeechProviderIds.Windows, "Synthetic", "No audio", true, true, null, Voice.Id)];
        public IReadOnlyList<SpeechVoice> GetVoices() => [Voice];
        public SpeechVoice GetDefaultVoice() => Voice;
        public IReadOnlyList<AudioOutputDevice> GetOutputDevices() => [Output];
        public AudioOutputDevice GetDefaultOutputDevice() => Output;
        public Task SpeakAsync(string text, SpeechVoice voice, AudioOutputDevice outputDevice, CancellationToken cancellationToken = default)
        { cancellationToken.ThrowIfCancellationRequested(); Readbacks.Add(text); BeforeSpeak?.Invoke(); return Task.CompletedTask; }
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task InstallProviderAsync(string providerId, IProgress<SpeechProviderInstallProgress> progress, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Synthetic speech cannot install providers.");
        public Task RemoveProviderAsync(string providerId, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Synthetic speech cannot remove providers.");
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData("approve")]
    [InlineData("cancel")]
    [InlineData("close")]
    [InlineData("escape")]
    [InlineData("token")]
    [InlineData("clear")]
    [InlineData("owner-close")]
    [InlineData("owner-hide")]
    public async Task ExactReviewOwnsModalInputKeyboardAndTermination(string decision)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            var owner = new ObservationWorkflowWindow(_ => Task.CompletedTask, static () => true);
            Window? review = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (!ReferenceEquals(window, owner)) { review = window; }
            });
            owner.Show();
            owner.Request.Focus().Should().BeTrue();
            var choosing = owner.Confirm("Exact review", "Complete original source", "Approve once",
                static () => true, cancellation.Token);
            try
            {
                var dialog = review!;
                Dispatcher.UIThread.RunJobs();
                AssertModalInput(owner, dialog);
                var source = dialog.GetLogicalDescendants().OfType<TextBox>().Single();
                source.IsReadOnly.Should().BeTrue();
                source.Text.Should().Be("Complete original source");
                dialog.FocusManager!.GetFocusedElement().Should().BeSameAs(source);
                dialog.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                dialog.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                dialog.FocusManager.GetFocusedElement().Should().BeOfType<Button>().Which.Content.Should().Be("Approve once");
                choosing.IsCompleted.Should().BeFalse();
                switch (decision)
                {
                    case "approve": owner.CompleteApproval(true); break;
                    case "cancel":
                        dialog.GetLogicalDescendants().OfType<Button>().Last().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        break;
                    case "close": dialog.Close(); break;
                    case "escape":
                        dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                        break;
                    case "token": cancellation.Cancel(); break;
                    case "clear": owner.ClearReview(); break;
                    case "owner-close": owner.Close(); break;
                    case "owner-hide": owner.Hide(); break;
                }
                if (decision is "token")
                {
                    Func<Task> cancelled = async () => await choosing;
                    await cancelled.Should().ThrowAsync<OperationCanceledException>();
                }
                else { (await choosing).Should().Be(decision is "approve"); }
                dialog.IsVisible.Should().BeFalse();
                source.Text.Should().BeEmpty("retired exact review content must be erased");
                if (decision is not ("owner-close" or "owner-hide" or "token"))
                {
                    owner.IsVisible.Should().BeTrue();
                    owner.FocusManager!.GetFocusedElement().Should().BeSameAs(owner.Request);
                }
            }
            finally { review?.Close(); owner.Close(); }
        });
    }

    [Theory]
    [InlineData("approve")]
    [InlineData("retire")]
    [InlineData("token")]
    [InlineData("clear")]
    [InlineData("cancel")]
    public async Task ClickedApprovalCannotFinishBeforeNativeClosureOrSurviveRetirement(string scenario)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var current = true;
            var holdClose = true;
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            var owner = new ObservationWorkflowWindow(_ => Task.CompletedTask, () => current);
            Window? review = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (ReferenceEquals(window, owner)) { return; }
                review = window;
                window.Closing += (_, args) => args.Cancel = holdClose;
            });
            owner.Show();
            var choosing = owner.Confirm("Exact review", "Complete original source", "Approve once", () => current, cancellation.Token);
            try
            {
                owner.CompleteApproval(true);
                Dispatcher.UIThread.RunJobs();
                review!.IsVisible.Should().BeTrue();
                choosing.IsCompleted.Should().BeFalse("a choice is not native closure");
                if (scenario is "retire") { current = false; }
                if (scenario is "token") { cancellation.Cancel(); }
                if (scenario is "clear") { owner.ClearReview(); }
                if (scenario is "cancel") { owner.CompleteApproval(false); }
                Dispatcher.UIThread.RunJobs();
                choosing.IsCompleted.Should().BeFalse();
                holdClose = false;
                review.Close();
                (await choosing).Should().Be(scenario is "approve");
                review.IsVisible.Should().BeFalse();
            }
            finally { holdClose = false; review?.Close(); owner.Close(); }
        });
    }

    [Theory]
    [InlineData("clear")]
    [InlineData("token")]
    [InlineData("owner-close")]
    public async Task RetirementDuringNativeOpeningCannotLeaveAnOrphanReview(string scenario)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            var owner = new ObservationWorkflowWindow(_ => Task.CompletedTask, static () => true);
            Window? review = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (ReferenceEquals(window, owner)) { return; }
                review = window;
                if (scenario is "clear") { owner.ClearReview(); }
                if (scenario is "token") { cancellation.Cancel(); }
                if (scenario is "owner-close") { owner.Close(); }
            });
            owner.Show();
            try
            {
                var choosing = owner.Confirm("Exact review", "Private source", "Approve once", static () => true, cancellation.Token);
                if (scenario is "token")
                {
                    Func<Task> cancelled = async () => await choosing;
                    await cancelled.Should().ThrowAsync<OperationCanceledException>();
                }
                else { (await choosing).Should().BeFalse(); }
                review!.IsVisible.Should().BeFalse();
                review.Content.Should().BeNull();
            }
            finally { review?.Close(); owner.Close(); }
        });
    }

    private static void AssertModalInput(Window owner, Window review)
    {
        var ownerActivations = 0;
        var reviewActivations = 0;
        void OwnerActivated(object? sender, EventArgs args) => ownerActivations++;
        void ReviewActivated(object? sender, EventArgs args) => reviewActivations++;
        owner.Activated += OwnerActivated;
        review.Activated += ReviewActivated;
        try
        {
            // Headless exposes no public gesture for Avalonia's native disabled-owner input callback.
            var disabledInput = owner.PlatformImpl!.GetType().GetProperty("GotInputWhenDisabled",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            disabledInput.Should().NotBeNull();
            disabledInput!.GetValue(owner.PlatformImpl).Should().BeOfType<Action>().Which.Invoke();
            Dispatcher.UIThread.RunJobs();
            reviewActivations.Should().Be(1);
            ownerActivations.Should().Be(0);
        }
        finally
        {
            owner.Activated -= OwnerActivated;
            review.Activated -= ReviewActivated;
        }
    }
}
