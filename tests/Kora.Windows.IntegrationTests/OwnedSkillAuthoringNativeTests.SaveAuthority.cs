using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using AwesomeAssertions;
using Kora.Application.Skills;
using Kora.Core.Auditing;
using Kora.Core.Skills;
using Kora.NativeUxFixture;
using Kora.Windows.Skills;
using Microsoft.Extensions.Logging.Abstractions;
using Kora.Core.Voice;

namespace Kora.Windows.IntegrationTests;

public sealed partial class OwnedSkillAuthoringNativeTests
{
    [Theory]
    [InlineData("publish", "current")]
    [InlineData("delete", "current")]
    [InlineData("rename", "current")]
    [InlineData("publish", "mismatch")]
    [InlineData("publish", "reentrant")]
    [InlineData("publish", "native-cancel")]
    public async Task SpokenExactStagesCompleteTheRealOwnedSourceOperationWithoutSpeakingItsContent(string operation, string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var f = new NativeUxFixtureSession(parent, syntheticVoice: true);
            var speech = new ConfirmationSpeech();
            f.SpeechOverride = speech;
            await f.InitializeAsync();
            f.Main.BindVoiceOwnershipGate(static () => true);
            await f.Main.SetVoiceConsentAsync(true);
            await using var admission = new OwnedSkillControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var store = new WindowsOwnedDeclarativeSkillStore(f);
            var audit = new SaveAuthorityAudit(f.Audit);
            var document = OwnedDeclarativeSkillDocument.Create("example", "1.0.0", "Example", "Description", "PRIVATE GUIDANCE NEVER SPOKEN");
            if (operation is not "publish")
            { await store.Publish(document, static () => true, action => Task.FromResult(action()), f.Token); }
            await using var controller = new OwnedSkillEditorController(f.Main, new(store, admission, audit), admission,
                static () => true, static () => 1, NullLogger<OwnedSkillEditorController>.Instance,
                renames: new(store, store, admission, audit, TimeProvider.System),
                deletion: new(store, admission, audit, TimeProvider.System));
            controller.Bind();
            OwnedSkillEditorWindow? editor = null;
            var next = new TaskCompletionSource<Window>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (window is OwnedSkillEditorWindow skill) { editor = skill; }
                else { next.TrySetResult(window); }
            });
            async Task Run(string text) { f.Main.CommandText = text; await f.Main.RunTypedCommand.ExecuteAsync(); }
            await Run("owned skill list");
            if (operation is "publish")
            {
                await Run("owned skill create example 1.0.0");
                await Run("owned skill name: Example");
                await Run("owned skill description: Description");
                await Run("owned skill guidance: PRIVATE GUIDANCE NEVER SPOKEN");
                await Run("owned skill validate");
            }
            async Task Speak(string command)
            {
                var calls = f.Voice.StartCalls;
                await f.Main.BeginPushToTalkCommand.ExecuteAsync();
                f.Voice.StartCalls.Should().Be(calls + 1);
                await f.Main.EndPushToTalkCommand.ExecuteAsync();
                f.Voice.PublishTranscript(f.Main.AssistantName + ", " + command);
            }
            await Speak(operation switch
            {
                "delete" => "owned skill delete example 1.0.0",
                "rename" => "owned skill rename example 1.0.0 renamed",
                _ => "owned skill save",
            });
            var first = await next.Task.WaitAsync(TimeSpan.FromSeconds(60), f.Token);
            next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var work = controller.ActiveOperation;
            var suffix = operation is "rename" ? " renamed" : "";
            first.IsVisible.Should().BeTrue();
            speech.Readbacks.Should().BeEmpty();
            if (boundary is "mismatch")
            {
                await Run("owned skill review publish other 1.0.0");
                await Run("owned skill confirm publish example 1.0.0");
                first.IsVisible.Should().BeTrue();
                speech.Readbacks.Should().BeEmpty();
                (await store.Read("example", "1.0.0", f.Token)).Should().BeNull();
            }
            Task? reentrant = null;
            if (boundary is "reentrant")
            { speech.BeforeSpeak = () => reentrant = Run("owned skill review publish example 1.0.0"); }
            if (boundary is "native-cancel")
            {
                speech.BeforeSpeak = () => first.GetLogicalDescendants().OfType<Button>()
                    .Single(button => Equals(button.Content, "Cancel"))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            await Speak($"owned skill review {operation} example 1.0.0{suffix}");
            if (boundary is "native-cancel")
            {
                await work.WaitAsync(TimeSpan.FromSeconds(60), f.Token);
                speech.Readbacks.Should().ContainSingle();
                next.Task.IsCompleted.Should().BeFalse();
                (await store.Read("example", "1.0.0", f.Token)).Should().BeNull();
                audit.Events.Should().OnlyContain(entry => entry.Initiator == SecurityAuditInitiator.VoiceCommand);
                return;
            }
            Window second;
            try { second = await next.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token); }
            catch (TimeoutException exception)
            {
                throw new InvalidOperationException("Second stage missing. Transcript: " + f.Main.Transcript
                    + ". Speech availability: " + f.Main.IsSpeechResponseEnabled + ". Readbacks: " + string.Join("|", speech.Readbacks)
                    + ". Editor: " + string.Join("|", editor!.GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text)), exception);
            }
            if (reentrant is not null) { await reentrant; }
            speech.BeforeSpeak = null;
            second.Should().NotBeSameAs(first);
            var beforeCommit = await store.Read("example", "1.0.0", f.Token);
            if (operation is "publish") { beforeCommit.Should().BeNull(); }
            else { beforeCommit.Should().NotBeNull(); }
            await Speak($"owned skill confirm {operation} example 1.0.0{suffix}");
            await work.WaitAsync(TimeSpan.FromSeconds(60), f.Token);
            speech.Readbacks.Should().HaveCount(2);
            var expectedFiles = operation is "publish" ? "2 files" : "Two files";
            speech.Readbacks.Should().OnlyContain(text => text.Contains("Example", StringComparison.Ordinal)
                && text.Contains("example", StringComparison.Ordinal) && text.Contains("1.0.0", StringComparison.Ordinal)
                && text.Contains(expectedFiles, StringComparison.Ordinal)
                && !text.Contains("PRIVATE GUIDANCE", StringComparison.Ordinal) && !text.Contains("manifest.yaml", StringComparison.Ordinal));
            if (operation is "delete") { (await store.Read("example", "1.0.0", f.Token)).Should().BeNull(); }
            else
            {
                var saved = await store.Read(operation is "rename" ? "renamed" : "example", "1.0.0", f.Token);
                saved.Should().NotBeNull();
                saved!.Document.IsAvailableForInvocation.Should().BeFalse();
                saved.Document.Guidance.Should().Be(document.Guidance);
            }
            audit.Events.Should().OnlyContain(entry => entry.Initiator == SecurityAuditInitiator.VoiceCommand);
            editor.Should().NotBeNull();
        });
    }

    private sealed class ConfirmationSpeech : ITextToSpeechService
    {
        private static readonly SpeechVoice Voice = new("fixture.confirmation", "Synthetic confirmation voice", "en-US", SpeechVoiceGender.Female);
        private static readonly AudioOutputDevice Output = new("fixture.confirmation", "Synthetic confirmation output");
        internal List<string> Readbacks { get; } = [];
        internal Action? BeforeSpeak { get; set; }
        public bool IsSpeaking => false;
        public SpeechPlaybackFrame PlaybackFrame => SpeechPlaybackFrame.Inactive;
        public void InvalidateOutput() { }
        public IReadOnlyList<SpeechProvider> GetProviders() =>
            [new(SpeechProviderIds.Windows, "Synthetic", "No audio", true, true, null, Voice.Id)];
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
    [InlineData("save", "current")]
    [InlineData("save", "review")]
    [InlineData("save", "confirm")]
    [InlineData("save", "after-commit")]
    [InlineData("create", "current")]
    [InlineData("create", "dirty")]
    [InlineData("create", "review")]
    [InlineData("create", "confirm")]
    [InlineData("generate", "current")]
    [InlineData("generate", "dirty")]
    [InlineData("generate", "confirm")]
    [InlineData("reopen", "current")]
    [InlineData("reopen", "dirty")]
    [InlineData("reopen", "confirm")]
    [InlineData("delete", "current")]
    [InlineData("delete", "dirty")]
    [InlineData("delete", "confirm")]
    public async Task SeparateSaveInputOwnsPublicationAndDirtySaveContinuations(string operation, string withdrawal)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var f = new NativeUxFixtureSession(parent, syntheticVoice: true);
            await f.InitializeAsync();
            await using var admission = new OwnedSkillControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var store = new WindowsOwnedDeclarativeSkillStore(f);
            var audit = new SaveAuthorityAudit(f.Audit);
            var existing = OwnedDeclarativeSkillDocument.Create("existing", "1.0.0", "Existing", "Description", "Existing source");
            var original = await store.Publish(existing, static () => true, action => Task.FromResult(action()), f.Token);
            await using var controller = new OwnedSkillEditorController(f.Main, new(store, admission, audit), admission,
                static () => true, static () => 1, NullLogger<OwnedSkillEditorController>.Instance,
                deletion: new(store, admission, f.Audit, TimeProvider.System));
            controller.Bind();
            OwnedSkillEditorWindow? editor = null;
            var next = new TaskCompletionSource<Window>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (window is OwnedSkillEditorWindow skill) { editor = skill; }
                else { next.TrySetResult(window); }
            });
            async Task Run(string text) { f.Main.CommandText = text; await f.Main.RunTypedCommand.ExecuteAsync(); }
            async Task<Window> Review(Task pending)
            {
                (await Task.WhenAny(next.Task, pending).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken)).Should().BeSameAs(next.Task,
                    "the exact native review must be reached before completion");
                var dialog = await next.Task;
                next = new(TaskCreationOptions.RunContinuationsAsynchronously);
                return dialog;
            }
            static void Choose(Window dialog, string caption) => dialog.GetLogicalDescendants().OfType<Button>()
                .Single(button => Equals(button.Content, caption)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            f.Main.BindVoiceOwnershipGate(static () => true);
            await f.Main.SetVoiceConsentAsync(true);
            await f.Main.BeginPushToTalkCommand.ExecuteAsync();
            await f.Voice.Started.Task.WaitAsync(f.Token);
            await f.Main.EndPushToTalkCommand.ExecuteAsync();
            await Run("owned skill create example 1.0.0");
            await Run("owned skill name: Example");
            await Run("owned skill description: Description");
            await Run("owned skill guidance: Complete literal guidance");
            await Run("owned skill validate");
            var draft = editor!.Document();
            if (withdrawal is "after-commit")
            {
                store.Checkpoint = point =>
                {
                    if (string.Equals(point, "after-commit", StringComparison.Ordinal)) { f.Voice.InvalidateCapture(); }
                };
            }
            var command = operation switch
            {
                "create" => "owned skill create next-draft 1.0.0",
                "generate" => "create a skill that explains a deployment failure",
                "reopen" => "owned skill reopen existing 1.0.0",
                "delete" => "owned skill delete existing 1.0.0",
                _ => "owned skill save",
            };
            f.Voice.PublishTranscript(f.Main.AssistantName + ", " + command);
            await next.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token);
            var saving = controller.ActiveOperation;
            if (operation is not "save")
            {
                var dirty = await Review(saving);
                dirty.Title.Should().Be("Unsaved skill draft");
                if (withdrawal is "dirty") { f.Voice.InvalidateCapture(); }
                Choose(dirty, "Save");
            }
            var saveReviews = new List<string>();
            while (await Task.WhenAny(next.Task, saving).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken) == next.Task)
            {
                var review = await Review(saving);
                if (string.Equals(review.Title, "Review complete skill package", StringComparison.Ordinal))
                {
                    saveReviews.Add(review.Title!);
                    review.GetLogicalDescendants().OfType<TextBox>().Select(box => box.Text)
                        .Should().Equal(draft.ManifestText, draft.Guidance);
                    if (withdrawal is "review") { f.Voice.InvalidateCapture(); }
                    Choose(review, "Continue to separate native publication confirmation");
                }
                else if (string.Equals(review.Title, "Confirm exact new skill publication", StringComparison.Ordinal))
                {
                    saveReviews.Add(review.Title!);
                    if (withdrawal is "confirm") { f.Voice.InvalidateCapture(); }
                    Choose(review, "Publish exact new version");
                }
                else if (withdrawal is "current" && operation is "delete")
                {
                    Choose(review, string.Equals(review.Title, "Review exact owned skill source deletion", StringComparison.Ordinal)
                        ? "Continue to separate deletion confirmation" : "Delete only this exact owned source");
                }
                else { Choose(review, "Cancel"); }
            }
            await saving.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            var saved = await store.Read("example", "1.0.0", f.Token);
            var createAudit = audit.Events.Where(entry => string.Equals(entry.ActionId, "definition.owned-skill.create", StringComparison.Ordinal)).ToArray();
            var retainedDraft = editor.Guidance.Text;
            var retainedId = editor.IdInput.Text;
            var retainedPurpose = editor.Purpose.Text;
            var status = string.Join("\n", editor.GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text));
            if (withdrawal is "after-commit")
            {
                await Run("owned skill save");
                next.Task.IsCompleted.Should().BeFalse("unconfirmed publication holds further mutation without retry");
            }
            using var cleanup = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (string.Equals(window.Title, "Unsaved skill draft", StringComparison.Ordinal))
                { Avalonia.Threading.Dispatcher.UIThread.Post(() => Choose(window, "Discard")); }
            });
            (await controller.PrepareClose()).Should().BeTrue();
            saveReviews.Should().HaveCount(withdrawal switch { "dirty" => 0, "review" => 1, _ => 2 });
            if (withdrawal is "current")
            {
                saved.Should().NotBeNull();
                saved!.Document.RevisionDigest.Should().Be(draft.RevisionDigest);
                saved.Document.IsAvailableForInvocation.Should().BeFalse();
                createAudit.Select(entry => entry.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
                createAudit.Should().OnlyContain(entry => entry.Initiator == SecurityAuditInitiator.VoiceCommand);
                if (operation is "create") { retainedId.Should().Be("next-draft"); }
                if (operation is "generate") { retainedPurpose.Should().Be("explains a deployment failure"); }
                if (operation is "reopen") { retainedId.Should().Be("existing"); }
            }
            else if (withdrawal is "after-commit")
            {
                saved.Should().NotBeNull("authority withdrawal after the native commit is not rollback");
                saved!.Document.RevisionDigest.Should().Be(draft.RevisionDigest);
                createAudit.Select(entry => entry.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Unknown);
                status.Should().Contain("The package may have been saved. Do not repeat Save. Use List and Reopen for the same ID and version to inspect it; undo and invocation are not confirmed.");
                retainedDraft.Should().Be(draft.Guidance);
            }
            else
            {
                saved.Should().BeNull("native assent cannot replace the withdrawn initiating Save input");
                createAudit.Should().BeEmpty();
                retainedDraft.Should().Be(draft.Guidance);
                retainedId.Should().Be(draft.Id);
                status.Should().ContainAny("authority", "authoring failed");
            }
            var retained = await store.Read("existing", "1.0.0", f.Token);
            if (operation is "delete" && withdrawal is "current") { retained.Should().BeNull(); }
            else { retained!.IsSameRevision(original).Should().BeTrue(); }
        });
    }

    private sealed class SaveAuthorityAudit(ISecurityAuditLog inner) : ISecurityAuditLog
    {
        internal List<SecurityAuditEvent> Events { get; } = [];
        public void Write(SecurityAuditEvent entry) { inner.Write(entry); Events.Add(entry); }
    }
}
