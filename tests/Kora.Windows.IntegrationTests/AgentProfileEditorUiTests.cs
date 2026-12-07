using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Agents;
using Kora.Application.Definitions;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Application.Voice;
using Kora.Core.Agents;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Voice;
using Kora.NativeUxFixture;
using Kora.Windows.Artifacts;
using Kora.Windows.IntegrationTests.ArtifactDiscovery;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class AgentProfileEditorUiTests
{
    [Theory]
    [InlineData("save")]
    [InlineData("save-draft")]
    [InlineData("update")]
    [InlineData("hosted")]
    [InlineData("native")]
    [InlineData("cancel")]
    [InlineData("number")]
    [InlineData("other-target")]
    [InlineData("draft")]
    [InlineData("hidden")]
    [InlineData("owner")]
    [InlineData("privacy")]
    [InlineData("call")]
    [InlineData("speech-off")]
    [InlineData("risk")]
    [InlineData("expiry")]
    public async Task CompleteDisplayedAgentReviewUsesExactSpokenQuestionAndSameInertWriter(string scenario)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            var speech = new AgentSaveSpeech();
            using var f = new NativeUxFixtureSession(parent, syntheticVoice: true) { SpeechOverride = speech };
            var call = new AgentSaveCallState();
            await f.InitializeAsync(null, callState: call);
            f.Main.BindVoiceOwnershipGate(static () => true);
            await f.Main.SetVoiceConsentAsync(true);
            await using var admission = new InstructionControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var store = new WindowsOwnedAgentProfileStore(f);
            var source = WindowsOwnedAgentProfileStoreTests.Source;
            var destination = await store.PrepareNew("example", f.Token);
            if (scenario is "update")
            {
                _ = await store.Create(destination, OwnedAgentProfileDocument.Parse("example", source), () => true,
                    operation => Task.FromResult(operation()), f.Token);
            }
            var owner = 1L;
            var clock = new AgentSaveTime();
            HostQuestionVoiceReplyService? replies = null;
            using var host = new NativeQuestionHost(f.Interactions, clock, NullLogger<NativeQuestionViewModel>.Instance,
                questions => replies = f.Main.BindQuestionVoiceReplies(questions, clock, NullLogger<HostQuestionVoiceReplyService>.Instance));
            host.BindPrivateRevision(() => f.Access.ControlRevision);
            using var questions = new QuestionWindowController(f.Main, host, f.VersionQuery, new Kora.Application.AssemblyApplicationInfo(),
                new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance), () => true,
                NullLogger<QuestionWindowController>.Instance, () => owner);
            var audit = new ObservedAudit(f.Audit);
            var controller = new AgentProfileEditorController(f.Main, new(store, admission, audit), () => true, () => owner,
                NullLogger<AgentProfileEditorController>.Instance, time: clock, saveQuestions: questions);
            using var responses = new ResponseWindowController(f.Main, NullLogger<ResponseWindowController>.Instance);
            if (scenario is "hosted")
            {
                controller.BindWorkbench(responses.PrepareWorkbenchOwner,
                    view => responses.ShowHostedView(WorkbenchActivity.AgentEditor, view));
            }
            QuestionWindow? questionWindow = null;
            var unsaved = new TaskCompletionSource<Window>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (window is QuestionWindow question) { questionWindow = question; }
                if (window.Title is "Unsaved agent draft") { unsaved.TrySetResult(window); }
            });
            controller.Bind();
            async Task Run(string command)
            { f.Main.CommandText = command; await f.Main.RunTypedCommand.ExecuteAsync(); }
            await Run(scenario is "update" ? "agent author inspect example" : "agent author create example");
            var view = controller.View!;
            if (scenario is "update")
            {
                view.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Edit existing original"))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
            }
            var draft = source + "\nComplete proposed guidance.";
            if (scenario is "risk") { draft += "\npassword=not-for-speech"; }
            view.Source.Text = draft;
            if (scenario is "update")
            {
                view.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Review Save (new or existing original)"))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                view.Review.Text.Should().Contain(source).And.Contain("BEFORE: COMPLETE ORIGINAL SOURCE");
            }
            else if (scenario is "save-draft")
            {
                await f.Main.BeginPushToTalkCommand.ExecuteAsync();
                await f.Main.EndPushToTalkCommand.ExecuteAsync();
                f.Voice.PublishTranscript(f.Main.AssistantName + ", agent author create replacement");
                await unsaved.Task.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                await f.Main.BeginPushToTalkCommand.ExecuteAsync();
                await f.Main.EndPushToTalkCommand.ExecuteAsync();
                f.Voice.PublishTranscript(f.Main.AssistantName + ", agent author save draft");
            }
            else { await Run("agent author save as new"); }
            if (scenario is "save-draft")
            { await f.Voice.ReplyStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), f.Token); }
            view.Review.Text.Should().Contain(draft).And.Contain(destination.DisplayPath);
            view.SpokenConfirm.IsEnabled.Should().Be(scenario is not "save-draft");
            f.Voice.ReplyCalls.Should().Be(scenario is "save-draft" ? 1 : 0);
            if (scenario is "speech-off")
            {
                using var configuration = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                    HostActivityLayer.Desktop, HostOperation.Request);
                f.Main.ConfiguredResponseMode = ResponseOutputMode.VisualOnly;
            }
            if (scenario is not "save-draft") { view.SpokenConfirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            var next = await Task.WhenAny(f.Voice.ReplyStarted.Task, controller.ActiveOperation).WaitAsync(TimeSpan.FromSeconds(30), f.Token);
            if (scenario is "risk" or "speech-off")
            {
                await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
                f.Voice.ReplyCalls.Should().Be(0);
                File.Exists(destination.DisplayPath).Should().BeFalse();
                audit.Events.Should().BeEmpty();
                f.Main.CloseForObservedPrivacyEvent("Synthetic refused agent Save cleanup", hidePresentation: true);
                await f.Main.PrivacyClosureTask;
                return;
            }
            next.Should().BeSameAs(f.Voice.ReplyStarted.Task, "the exact spoken question must open: {0}", view.Status.Text);
            var records = new List<HostQuestionRecord>();
            foreach (var session in (await f.Tasks.ReadIncompleteAsync(100, f.Token)).Select(task => task.Request.SessionId).Distinct())
            { records.AddRange(await f.Interactions.ReadQuestionsAsync(session, f.Token)); }
            var record = records.Single(item => item.Spec.Purpose is "owned-agent-save");
            var readback = speech.Spoken.Last();
            readback.Should().Be(record.Spec.Text);
            readback.Should().Contain(destination.DisplayPath).And.Contain("UTF-8 bytes").And.Contain("Changed fields:")
                .And.Contain("ALL displayed metadata, body and attribution").And.Contain("Save agent example")
                .And.NotContain(draft, "the exact action/version description is not a reading of profile source");
            record.Proposal.Should().BeNull();
            switch (scenario)
            {
                case "draft": view.Source.Text += "\nInvalidates review."; break;
                case "hidden": view.Owner.Hide(); break;
                case "owner": owner++; break;
                case "privacy": f.Main.CloseForObservedPrivacyEvent("Synthetic agent Save revocation", hidePresentation: true); break;
                case "call": call.Set(CallState.Active); break;
                case "expiry": clock.Now = clock.Now.AddMinutes(3); break;
            }
            if (scenario is "native")
            {
                questionWindow!.GetVisualDescendants().OfType<RadioButton>()
                    .Single(button => Equals(button.Content, "Save agent example")).IsChecked = true;
                questionWindow!.FindControl<Button>("SubmitAnswer")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            else
            {
                f.Voice.PublishTranscript(scenario switch
                {
                    "cancel" => "Cancel saving agent example",
                    "number" => "1",
                    "other-target" => "Save agent other",
                    _ => "Save agent example",
                });
            }
            await replies!.Quiescence.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
            if (scenario is not ("save" or "update" or "hosted" or "native" or "cancel"))
            { questionWindow?.Close(); }
            await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(30), f.Token);
            var saved = scenario is "save" or "save-draft" or "update" or "hosted" or "native";
            if (saved)
            {
                File.ReadAllText(destination.DisplayPath).Should().Be(draft);
                if (scenario is not "save-draft") { view.Source.IsReadOnly.Should().BeTrue(); }
                var answer = (await f.Interactions.ReadQuestionsAsync(record.Key.Request.SessionId, f.Token)).Single();
                answer.AnswerChannel.Should().Be(scenario is "native" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice);
                var initiator = scenario is "native" ? SecurityAuditInitiator.LocalUser : SecurityAuditInitiator.VoiceCommand;
                audit.Events.Should().HaveCount(2).And.OnlyContain(item => item.Initiator == initiator);
                view.Status.Text.Should().Contain(scenario is "save-draft" ? "New temporary agent draft" : "It is not enabled or selected to run.");
            }
            else
            {
                File.Exists(destination.DisplayPath).Should().BeFalse();
                audit.Events.Should().BeEmpty();
            }
            f.Voice.IsCaptureQuiescent.Should().BeTrue();
            f.Main.CloseForObservedPrivacyEvent("Synthetic agent Save cleanup", hidePresentation: true);
            await f.Main.PrivacyClosureTask;
        });
    }

    private sealed class AgentSaveSpeech : ITextToSpeechService
    {
        private static readonly SpeechVoice Voice = new("synthetic", "Synthetic", "en-US", SpeechVoiceGender.Female);
        private static readonly AudioOutputDevice Output = new("synthetic", "Synthetic");
        internal List<string> Spoken { get; } = [];
        public bool IsSpeaking => false;
        public SpeechPlaybackFrame PlaybackFrame => SpeechPlaybackFrame.Inactive;
        public void InvalidateOutput() { }
        public IReadOnlyList<SpeechProvider> GetProviders() =>
            [new(SpeechProviderIds.Windows, "Synthetic Windows provider", "No installed engine", true, true, null, Voice.Id)];
        public IReadOnlyList<SpeechVoice> GetVoices() => [Voice];
        public SpeechVoice GetDefaultVoice() => Voice;
        public IReadOnlyList<AudioOutputDevice> GetOutputDevices() => [Output];
        public AudioOutputDevice GetDefaultOutputDevice() => Output;
        public Task SpeakAsync(string text, SpeechVoice voice, AudioOutputDevice outputDevice, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Spoken.Add(text);
            return Task.CompletedTask;
        }
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task InstallProviderAsync(string providerId, IProgress<SpeechProviderInstallProgress> progress,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task RemoveProviderAsync(string providerId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class AgentSaveCallState : ICallStateService
    {
        public event EventHandler<CallStateChangedEventArgs>? StateChanged;
        public CallState CurrentState { get; private set; } = CallState.Clear;
        internal void Set(CallState value) { CurrentState = value; StateChanged?.Invoke(this, new(value)); }
    }

    private sealed class AgentSaveTime : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public async Task ActualCommandsNativeConfirmationDurableInventoryAndReadOnlyReopenCompleteOperation(int observationFormat)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var f = new NativeUxFixtureSession(parent);
            await f.InitializeAsync();
            await using var admission = new InstructionControlAdmission(f.Interactions, f.Interactions, new HostTaskCoordinator(f.Tasks));
            var store = new WindowsOwnedAgentProfileStore(f);
            var workflow = new AgentProfileSaveWorkflow(store, admission, f.Audit);
            var controller = new AgentProfileEditorController(f.Main, workflow, () => true, () => 1,
                NullLogger<AgentProfileEditorController>.Instance);
            AgentProfileEditorWindow? editor = null;
            Window? dialog = null;
            TaskCompletionSource<Window>? nextDialog = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (window is AgentProfileEditorWindow selected) { editor = selected; }
                else { dialog = window; nextDialog?.TrySetResult(window); }
            });
            controller.Bind();
            async Task Run(string command)
            { f.Main.CommandText = command; await f.Main.RunTypedCommand.ExecuteAsync(); }
            await Run("agent author create example");
            editor.Should().NotBeNull();
            var source = WindowsOwnedAgentProfileStoreTests.Source;
            if (observationFormat != 0)
            {
                source = source.Replace("tools: none", "tools: application.get_version", StringComparison.Ordinal)
                    .Replace("maximum-calls: 0", "maximum-calls: 1", StringComparison.Ordinal);
                if (observationFormat == 4)
                {
                    source = source.Replace("kora-agent-format: 1", "kora-agent-format: 4", StringComparison.Ordinal)
                        .Replace("references: none", "references: disk.kora-profile.instruction.example", StringComparison.Ordinal);
                }
            }
            await Run("agent author source " + source);
            await Run("agent author validate");
            var target = Path.Combine(f.RoamingRoot, "OwnedAgents-v1", "example.agent.md");
            File.Exists(target).Should().BeFalse();
            await Run("agent author save as new");
            editor!.Review.Text.Should().Contain(source).And.Contain(target);
            if (observationFormat != 0)
            {
                editor.Review.Text.Should().Contain("Declared tools: application.get_version").And.Contain("Host clamps: calls 1");
                if (observationFormat == 4)
                { editor.Review.Text.Should().Contain("Declared references: disk.kora-profile.instruction.example"); }
            }
            File.Exists(target).Should().BeFalse();
            editor.Confirm.IsEnabled.Should().BeTrue();
            nextDialog = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Click(editor.Confirm);
            (await Task.WhenAny(controller.ActiveOperation, nextDialog.Task)).Should().BeSameAs(nextDialog.Task,
                "native confirmation must open; status: {0}", editor.Status.Text);
            dialog = await nextDialog.Task.WaitAsync(TestContext.Current.CancellationToken);
            File.Exists(target).Should().BeFalse();
            Click(dialog!, "Save as new");
            await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            File.ReadAllText(target).Should().Be(source);
            editor.Source.IsReadOnly.Should().BeTrue();
            await Run("agent author list");
            editor.Inventory.SelectedItem.Should().BeNull();
            await Run("agent author inspect example");
            editor.Source.Text.Should().Be(source);
            editor.Source.IsReadOnly.Should().BeTrue();
            editor.Status.Text.Should().Contain("It has not been selected, enabled or run.");
            await f.Main.ExitAsync();
            editor.IsVisible.Should().BeFalse();
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EditingRetiresReviewAndDirtyCloseCancelDiscardAndSaveRetainNativeChoice(bool observation)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var f = new NativeUxFixtureSession(parent);
            await f.InitializeAsync();
            await using var admission = new InstructionControlAdmission(f.Interactions, f.Interactions, new HostTaskCoordinator(f.Tasks));
            var controller = new AgentProfileEditorController(f.Main, new(new WindowsOwnedAgentProfileStore(f), admission, f.Audit),
                () => true, () => 1, NullLogger<AgentProfileEditorController>.Instance);
            AgentProfileEditorWindow? editor = null;
            Window? dialog = null;
            TaskCompletionSource<Window>? nextDialog = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (window is AgentProfileEditorWindow selected) { editor = selected; }
                else { dialog = window; nextDialog?.TrySetResult(window); }
            });
            controller.Bind();
            async Task Run(string command)
            { f.Main.CommandText = command; await f.Main.RunTypedCommand.ExecuteAsync(); }
            await Run("agent author create example");
            editor!.Source.Text = "Invalid source";
            await Run("agent author validate");
            editor.Status.Text.Should().Be("The requested operation failed or could not be confirmed. The cause is unknown. Inspect the affected item and any attempted destination before another request; completion or undo is not confirmed.");
            editor!.Source.Text = observation ? WindowsOwnedAgentProfileStoreTests.Source
                .Replace("tools: none", "tools: application.get_version", StringComparison.Ordinal)
                .Replace("maximum-calls: 0", "maximum-calls: 1", StringComparison.Ordinal) : WindowsOwnedAgentProfileStoreTests.Source;
            await Run("agent author save as new");
            editor.Source.Text += "\nEdited.";
            editor.Confirm.IsEnabled.Should().BeFalse();
            editor.Review.Text.Should().BeEmpty();
            var exit = f.Main.ExitAsync();
            Click(dialog!, "Cancel");
            var cancelled = async () => await exit;
            await cancelled.Should().ThrowAsync<OperationCanceledException>();
            editor.IsVisible.Should().BeTrue();
            var savedExit = f.Main.ExitAsync();
            nextDialog = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Click(dialog!, "Save");
            // Save on close still presents the complete separate native new-file confirmation.
            (await Task.WhenAny(savedExit, nextDialog.Task)).Should().BeSameAs(nextDialog.Task,
                "Save on close must open exact native confirmation; status: {0}", editor.Status.Text);
            dialog = await nextDialog.Task;
            dialog!.Title.Should().Be("Confirm Save as new");
            Click(dialog, "Cancel");
            var cancelledSave = async () => await savedExit;
            await cancelledSave.Should().ThrowAsync<OperationCanceledException>();
            File.Exists(Path.Combine(f.RoamingRoot, "OwnedAgents-v1", "example.agent.md")).Should().BeFalse();
            var discarded = f.Main.ExitAsync();
            Click(dialog!, "Discard");
            await discarded;
            editor.IsVisible.Should().BeFalse();
        });
    }

    [Theory]
    [InlineData(false, "Overwrite with Kora changes")]
    [InlineData(true, "Overwrite with Kora changes")]
    [InlineData(false, "Reload from disk (abandon draft)")]
    [InlineData(false, "Cancel (keep draft)")]
    public async Task ExistingOriginalEditReviewConflictRecoverySaveReadbackAndReopenAreNativeAndInert(bool combined, string recovery)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var f = new NativeUxFixtureSession(parent);
            await f.InitializeAsync();
            await using var admission = new InstructionControlAdmission(f.Interactions, f.Interactions, new HostTaskCoordinator(f.Tasks));
            var store = new WindowsOwnedAgentProfileStore(f);
            var original = WindowsOwnedAgentProfileStoreTests.Source;
            if (combined)
            {
                original = original.Replace("kora-agent-format: 1", "kora-agent-format: 4", StringComparison.Ordinal)
                    .Replace("references: none", "references: disk.kora-profile.instruction.example", StringComparison.Ordinal)
                    .Replace("tools: none", "tools: application.get_version", StringComparison.Ordinal)
                    .Replace("maximum-calls: 0", "maximum-calls: 1", StringComparison.Ordinal);
            }
            var destination = await store.PrepareNew("example", f.Token);
            _ = await store.Create(destination, OwnedAgentProfileDocument.Parse("example", original), () => true,
                operation => Task.FromResult(operation()), f.Token);
            var audit = new ObservedAudit(f.Audit);
            var controller = new AgentProfileEditorController(f.Main, new(store, admission, audit),
                () => true, () => 1, NullLogger<AgentProfileEditorController>.Instance);
            AgentProfileEditorWindow? editor = null;
            TaskCompletionSource<Window> nextDialog = new(TaskCreationOptions.RunContinuationsAsynchronously);
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (window is AgentProfileEditorWindow selected) { editor = selected; }
                else { nextDialog.TrySetResult(window); }
            });
            controller.Bind();
            async Task Run(string command)
            { f.Main.CommandText = command; await f.Main.RunTypedCommand.ExecuteAsync(); }
            async Task<Window> Dialog()
            {
                (await Task.WhenAny(nextDialog.Task, controller.ActiveOperation)).Should().BeSameAs(nextDialog.Task,
                    "the native decision must open; status: {0}", editor!.Status.Text);
                var result = await nextDialog.Task;
                nextDialog = new(TaskCreationOptions.RunContinuationsAsynchronously);
                return result;
            }
            await Run("agent author inspect example");
            editor!.Source.IsReadOnly.Should().BeTrue();
            Click(editor, "Edit existing original");
            await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            editor.Source.IsReadOnly.Should().BeFalse();
            editor.NameInput.IsReadOnly.Should().BeTrue();
            var draft = original + "\nNative edited guidance.";
            editor.Source.Text = draft;
            await Run("agent author validate");
            File.ReadAllText(destination.DisplayPath).Should().Be(original);
            await Run("agent author save as new");
            editor.Confirm.IsEnabled.Should().BeFalse("updating cannot masquerade as creating a new copy");
            Click(editor, "Review Save (new or existing original)");
            await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            editor.Review.Text.Should().Contain(original).And.Contain(draft).And.Contain(destination.DisplayPath)
                .And.Contain("BEFORE: COMPLETE ORIGINAL SOURCE").And.Contain("AFTER: COMPLETE PROPOSED SOURCE");
            File.ReadAllText(destination.DisplayPath).Should().Be(original);
            Click(editor.Confirm);
            Click(await Dialog(), "Cancel");
            await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            File.ReadAllText(destination.DisplayPath).Should().Be(original);
            editor.Source.Text.Should().Be(draft);
            Click(editor, "Review Save (new or existing original)");
            await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            editor.Source.Text += "\nInvalidates exact review";
            draft = editor.Source.Text!;
            editor.Confirm.IsEnabled.Should().BeFalse();
            Click(editor, "Review Save (new or existing original)");
            await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            var external = original + "\nExternal concurrent edit.";
            await File.WriteAllTextAsync(destination.DisplayPath, external, f.Token);
            Click(editor.Confirm);
            Click(await Dialog(), "Save existing original");
            var conflict = await Dialog();
            conflict.Title.Should().Be("Existing original changed");
            File.ReadAllText(destination.DisplayPath).Should().Be(external);
            Click(conflict, recovery);
            if (recovery is "Reload from disk (abandon draft)")
            {
                Click(await Dialog(), "Discard");
                await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
                editor.Source.Text.Should().Be(external);
                editor.Source.IsReadOnly.Should().BeTrue();
            }
            else if (recovery is "Cancel (keep draft)")
            {
                await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
                editor.Source.Text.Should().Be(draft);
                File.ReadAllText(destination.DisplayPath).Should().Be(external);
                var closing = f.Main.ExitAsync();
                Click(await Dialog(), "Cancel");
                var cancelled = async () => await closing;
                await cancelled.Should().ThrowAsync<OperationCanceledException>();
                editor.Source.Text.Should().Be(draft);
                var discard = f.Main.ExitAsync();
                Click(await Dialog(), "Discard");
                await discard;
                return;
            }
            else
            {
                await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
                editor.Confirm.IsEnabled.Should().BeTrue("overwrite prepares another review, not a write");
                editor.Review.Text.Should().Contain(external).And.Contain(draft);
                File.ReadAllText(destination.DisplayPath).Should().Be(external);
                await File.WriteAllTextAsync(destination.DisplayPath, external + "\nChanged again.", f.Token);
                Click(editor.Confirm);
                Click(await Dialog(), "Save existing original");
                Click(await Dialog(), "Overwrite with Kora changes");
                await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
                File.ReadAllText(destination.DisplayPath).Should().Be(external + "\nChanged again.");
                Click(editor.Confirm);
                Click(await Dialog(), "Save existing original");
                await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
                File.ReadAllText(destination.DisplayPath).Should().Be(draft);
                editor.Source.IsReadOnly.Should().BeTrue();
                await Run("agent author inspect example");
                editor.Source.Text.Should().Be(draft);
                editor.Status.Text.Should().Contain("It has not been selected, enabled or run.");
                audit.Events.Where(item => string.Equals(item.ActionId, "definition.agent.update", StringComparison.Ordinal)).Select(item => item.Outcome)
                    .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Failed,
                        SecurityAuditOutcome.Requested, SecurityAuditOutcome.Failed,
                        SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
            }
            (await store.List(f.Token)).Should().Equal("example");
            await f.Main.ExitAsync();
            editor.IsVisible.Should().BeFalse();
        });
    }

    [Theory]
    [InlineData(false, "Save")]
    [InlineData(false, "Discard")]
    [InlineData(false, "Cancel")]
    [InlineData(false, "Cancel save")]
    [InlineData(false, "Revoke")]
    [InlineData(true, "Save")]
    [InlineData(true, "Discard")]
    [InlineData(true, "Cancel")]
    [InlineData(true, "Cancel save")]
    [InlineData(true, "Revoke")]
    public async Task StartingAnotherAgentPreservesOriginalIdentityUntilDraftDispositionCompletes(bool existing, string decision)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var f = new NativeUxFixtureSession(parent);
            await f.InitializeAsync();
            await using var admission = new InstructionControlAdmission(f.Interactions, f.Interactions, new HostTaskCoordinator(f.Tasks));
            var store = new WindowsOwnedAgentProfileStore(f);
            var original = WindowsOwnedAgentProfileStoreTests.Source;
            var destination = await store.PrepareNew("example", f.Token);
            if (existing)
            {
                _ = await store.Create(destination, OwnedAgentProfileDocument.Parse("example", original), () => true,
                    operation => Task.FromResult(operation()), f.Token);
            }
            var audit = new ObservedAudit(f.Audit);
            var owner = 1L;
            var controller = new AgentProfileEditorController(f.Main, new(store, admission, audit), () => true, () => owner,
                NullLogger<AgentProfileEditorController>.Instance);
            AgentProfileEditorWindow? editor = null;
            var next = new TaskCompletionSource<Window>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (window is AgentProfileEditorWindow selected) { editor = selected; }
                else { next.TrySetResult(window); }
            });
            controller.Bind();
            async Task Run(string command)
            { f.Main.CommandText = command; await f.Main.RunTypedCommand.ExecuteAsync(); }
            async Task<Window> Dialog(Task operation)
            {
                (await Task.WhenAny(next.Task, operation).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken)).Should().BeSameAs(next.Task,
                    "the exact native decision must open; status: {0}", editor!.Status.Text);
                var result = await next.Task.WaitAsync(TestContext.Current.CancellationToken);
                next = new(TaskCreationOptions.RunContinuationsAsynchronously);
                return result;
            }
            await Run(existing ? "agent author inspect example" : "agent author create example");
            if (existing)
            {
                Click(editor!, "Edit existing original");
                await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            }
            var draft = original + "\nKeep the original draft at its original destination.";
            editor!.Source.Text = draft;
            editor.DescriptionRequest.Text = "Keep the original description.";
            var replacement = Run("agent author create replacement");
            var abandon = await Dialog(replacement);
            var nameDuringDecision = editor.NameInput.Text;
            var sourceDuringDecision = editor.Source.Text;
            var replacementPath = Path.Combine(f.RoamingRoot, "OwnedAgents-v1", "replacement.agent.md");
            File.Exists(replacementPath).Should().BeFalse();
            if (decision is "Revoke") { owner++; }
            Click(abandon, decision switch { "Cancel save" => "Save", "Revoke" => "Discard", _ => decision });
            if (decision is "Save" or "Cancel save")
            {
                var confirmation = await Dialog(replacement);
                confirmation.Title.Should().Be(existing ? "Confirm Save existing original" : "Confirm Save as new");
                editor.Review.Text.Should().Contain(draft).And.Contain(destination.DisplayPath).And.NotContain(replacementPath);
                Click(confirmation, decision is "Cancel save" ? "Cancel" : existing ? "Save existing original" : "Save as new");
            }
            await replacement;
            if (decision is "Cancel" or "Cancel save" or "Revoke")
            {
                var retainedName = editor.NameInput.Text;
                var retainedSource = editor.Source.Text;
                var retainedDescription = editor.DescriptionRequest.Text;
                var exit = f.Main.ExitAsync();
                Click(await Dialog(exit), "Discard");
                await exit;
                retainedName.Should().Be("example");
                retainedSource.Should().Be(draft);
                retainedDescription.Should().Be("Keep the original description.");
                audit.Events.Should().BeEmpty();
                File.Exists(replacementPath).Should().BeFalse();
            }
            else
            {
                editor.NameInput.Text.Should().Be("replacement");
                editor.Source.Text.Should().BeEmpty();
                editor.DescriptionRequest.Text.Should().BeEmpty();
                editor.Source.IsReadOnly.Should().BeFalse();
                editor.Confirm.IsEnabled.Should().BeFalse();
                var newSource = original.Replace("name: example", "name: replacement", StringComparison.Ordinal)
                    + "\nThe separate replacement draft.";
                await Run("agent author source " + newSource);
                await Run("agent author validate");
                await Run("agent author save as new");
                editor.Review.Text.Should().Contain(newSource).And.Contain(replacementPath);
                File.Exists(replacementPath).Should().BeFalse();
                Click(editor.Confirm);
                Click(await Dialog(controller.ActiveOperation), "Save as new");
                await controller.ActiveOperation.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
                File.ReadAllText(replacementPath).Should().Be(newSource);
                audit.Events.Select(item => item.Outcome).Should().Equal(decision is "Save"
                    ? [SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded,
                        SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded]
                    : [SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded]);
                await f.Main.ExitAsync();
            }
            nameDuringDecision.Should().Be("example");
            sourceDuringDecision.Should().Be(draft);
            if (decision is "Save") { File.ReadAllText(destination.DisplayPath).Should().Be(draft); }
            else if (existing) { File.ReadAllText(destination.DisplayPath).Should().Be(original); }
            else { File.Exists(destination.DisplayPath).Should().BeFalse(); }
            editor.IsVisible.Should().BeFalse();
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellingDescribedReplacementRetainsOriginalDraftWithoutEnteringAuthoring(bool nativeAdd)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var f = new NativeUxFixtureSession(parent);
            await f.InitializeAsync();
            await using var admission = new InstructionControlAdmission(f.Interactions, f.Interactions, new HostTaskCoordinator(f.Tasks));
            var store = new WindowsOwnedAgentProfileStore(f);
            var controller = new AgentProfileEditorController(f.Main, new(store, admission, f.Audit), () => true, () => 1,
                NullLogger<AgentProfileEditorController>.Instance);
            AgentProfileEditorWindow? editor = null;
            Window? dialog = null;
            var decisionOpened = new TaskCompletionSource<Window>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (window is AgentProfileEditorWindow selected) { editor = selected; }
                else { dialog = window; decisionOpened.TrySetResult(window); }
            });
            controller.Bind();
            async Task Run(string command)
            { f.Main.CommandText = command; await f.Main.RunTypedCommand.ExecuteAsync(); }
            await Run("agent author create example");
            editor!.Source.Text = WindowsOwnedAgentProfileStoreTests.Source;
            editor.DescriptionRequest.Text = "Keep this request.";
            var replacement = nativeAdd
                ? controller.Add("replacement", "A different role.", Kora.Core.Hosting.RequestOrigin.LocalUi, () => true)
                : Run("agent author draft replacement: A different role.");
            (await Task.WhenAny(decisionOpened.Task, replacement)).Should().BeSameAs(decisionOpened.Task);
            Click(await decisionOpened.Task.WaitAsync(TestContext.Current.CancellationToken), "Cancel");
            await replacement;
            var retainedName = editor.NameInput.Text;
            var retainedSource = editor.Source.Text;
            var retainedRequest = editor.DescriptionRequest.Text;
            var status = editor.Status.Text;
            var exit = f.Main.ExitAsync();
            Click(dialog!, "Discard");
            await exit;
            retainedName.Should().Be("example");
            retainedSource.Should().Be(WindowsOwnedAgentProfileStoreTests.Source);
            retainedRequest.Should().Be("Keep this request.");
            status.Should().NotContain("The requested operation failed or could not be confirmed.", "cancelled replacement must not attempt the absent authoring service");
            (await store.List(f.Token)).Should().BeEmpty();
        });
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static void Click(Window window, string label) =>
        Click(window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, label)));

    private sealed class ObservedAudit(ISecurityAuditLog inner) : ISecurityAuditLog
    {
        internal List<SecurityAuditEvent> Events { get; } = [];
        public void Write(SecurityAuditEvent auditEvent)
        {
            inner.Write(auditEvent);
            Events.Add(auditEvent);
        }
    }
}
