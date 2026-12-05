using System.Security.Principal;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Definitions;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Tools;
using Kora.Core.Agents;
using Kora.Core.Customizations;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Voice;
using Kora.Definitions.Artifacts;
using Kora.NativeUxFixture;
using Kora.Windows.Artifacts;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.ArtifactDiscovery;

public sealed partial class CustomizationWindowTests
{
    [Theory]
    [InlineData("read")]
    [InlineData("hosted-source")]
    [InlineData("retention")]
    [InlineData("changed-task")]
    [InlineData("complete")]
    [InlineData("dirty-draft")]
    [InlineData("missing-source")]
    [InlineData("workflow-unavailable")]
    [InlineData("stop-join")]
    [InlineData("task-join")]
    [InlineData("close-join")]
    public Task SelectedCopilotNativeUiRequiresAllSeparateDecisionsBeforeCanonicalRetention(string stop) =>
        SelectedHostedNativeUiRequiresDecisions(stop, "Copilot");

    [Theory]
    [InlineData("Copilot")]
    [InlineData("Claude")]
    public Task SelectedHostedVoiceDecisionsRetainOriginalWithVoiceOrigin(string provider) =>
        SelectedHostedNativeUiRequiresDecisions("complete", provider, voice: true);

    [Fact]
    public Task SelectedHostedRefusedPlaybackKeepsNativeReviewAndLaterNativeChoiceCannotDowngradeVoice() =>
        SelectedHostedNativeUiRequiresDecisions("complete", "Copilot", voice: true, mixed: true);

    [Fact]
    public Task SelectedHostedNativeConfirmationCannotReviveRevokedVoiceAuthority() =>
        SelectedHostedNativeUiRequiresDecisions("revoked-voice", "Copilot", voice: true, mixed: true);

    private Task SelectedHostedNativeUiRequiresDecisions(string stop, string provider, bool voice = false, bool mixed = false) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: voice);
            var speech = new SelectedSourceSpeech();
            if (voice) { f.SpeechOverride = speech; }
            await f.InitializeAsync();
            if (voice)
            {
                f.Main.BindVoiceOwnershipGate(() => true);
                await f.Main.SetVoiceConsentAsync(true);
                f.Main.IsSpeechResponseEnabled.Should().BeTrue(f.Main.ResponseOutputStatus);
            }
            await using var admission = new InstructionControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var profile = Path.Combine(f.LocalRoot, "copilot-profile");
            var store = new WindowsCustomizationStore(f, profile, Path.Combine(f.LocalRoot, "copilot-user"));
            var source = await store.Create(CustomizationKind.Agent, CustomizationScope.Kora, "reviewed", f.Token);
            var original = OwnedAgentProfileDocument.ProposeToolFree("reviewed", string.Empty, "Reviewed", "Use brief paragraphs.").Document;
            using var identity = WindowsIdentity.GetCurrent();
            var owner = identity.User ?? throw new InvalidOperationException("The private fixture owner is unavailable.");
            if (!Directory.Exists(f.RoamingRoot)) { RestrictedStorageDirectory.CreateRestrictedDirectory(f.RoamingRoot, owner); }
            RestrictedStorageDirectory.CreateRestrictedDirectory(Path.GetDirectoryName(source.Location)!, owner);
            WindowsOwnedInstructionStoreTests.WriteOwnedFile(source.Location, original.CopyBytes());
            var use = new ArtifactUsePreferences(f);
            using var catalogue = EmbeddedArtifactCatalogue.Load();
            var paused = stop.EndsWith("-join", StringComparison.Ordinal) ? new PausedCustomizationStore(store) : null;
            ICustomizationStore sources = paused is null ? store : paused;
            var management = new CustomizationManagementService(sources, admission, use, catalogue, f.Audit);
            var directories = new LocalArtifactDirectoryPreferences(f);
            using var reload = new ArtifactCatalogueReloadService(catalogue, f, directories,
                new ArtifactDirectoryConfigurationService(directories, f.Audit),
                new McpServerConfigurationService(f, directories, profile),
                NullLogger<ArtifactCatalogueReloadService>.Instance, profileRoamingRoot: profile);
            using var dependencies = new DependencyBootstrapper([], NullLogger<DependencyBootstrapper>.Instance);
            var observation = new Kora.Tools.Runtime.RecordedRuntimeObservation(dependencies);
            var registry = new ReadOnlyCapabilityRegistry(f.Access, new(), new(), new(new Kora.Application.AssemblyApplicationInfo()),
                new(dependencies), new(observation), new(observation), NullLogger<ReadOnlyCapabilityRegistry>.Instance);
            await using var models = new ModelTurnHost(f.Interactions, f.Access, f.Access, registry, f.Audit,
                NullLogger<ModelTurnHost>.Instance, f.Time, []);
            await using var conversation = new SessionConversationService(f.Interactions, f.Interactions, f.Sessions,
                f.Access, models, f.Time, NullLogger<SessionConversationService>.Instance, execution: models, cancellationAudit: f.Audit);
            var target = await f.Sessions.CreateAsync(new("Selected Copilot target"), RequestOrigin.LocalUi, f.Token);
            var authoring = new Authoring();
            using var controller = new CustomizationWindowController(f.Main, management, authoring, catalogue, reload,
                () => true, () => 1, NullLogger<CustomizationWindowController>.Instance,
                copilotWorkflow: stop is "workflow-unavailable" ? null
                    : () => new(management, f.Sessions, conversation, models, f.Audit, f.Time),
                claudeWorkflow: stop is "workflow-unavailable" ? null
                    : () => new(management, f.Sessions, conversation, models, f.Audit, f.Time, Kora.Core.Providers.ProviderService.Claude));
            CustomizationWindow? editor = null;
            var selectionStatuses = new List<string?>();
            var next = new TaskCompletionSource<Window>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((view, _) =>
            {
                if (view is CustomizationWindow selected)
                {
                    editor = selected;
                    selected.Status.PropertyChanged += (_, change) =>
                    {
                        if (change.Property == TextBlock.TextProperty && selectionStatuses.Count < 16)
                        { selectionStatuses.Add(selected.Status.Text); }
                    };
                }
                else { next.TrySetResult(view); }
            });
            controller.Bind();
            if (stop is "missing-source") { controller.Open(); }
            else
            {
                f.Main.CommandText = "edit reviewed agent";
                await f.Main.RunTypedCommand.ExecuteAsync();
            }
            await controller.WaitForOperation();
            editor.Should().NotBeNull();
            if (stop is not "missing-source")
            {
                editor!.Details.Text.Should().Contain(source.Location,
                    "the typed command must select the exact fixture source before Copilot dispatch; selection status: {0}; initial statuses: {1}; visible inventory: {2}",
                    editor.Status.Text, string.Join(" -> ", selectionStatuses), editor.View.FilterSummary.Text);
                editor.Editor.Text.Should().Be(original.Text,
                    "the selected source must load completely before Copilot dispatch; selection status: {0}",
                    editor.Status.Text);
            }
            async Task<Window> NextReview()
            {
                try
                {
                    await Task.WhenAny(next.Task, controller.WaitForOperation()).WaitAsync(TimeSpan.FromSeconds(20), f.Token);
                }
                catch (TimeoutException)
                {
                    Assert.Fail("Selected review did not advance: " + editor!.Status.Text
                        + "; transcript: " + f.Main.Transcript + "; playback count: " + speech.Spoken.Count
                        + "; listening: " + f.Main.ListeningStatus);
                }
                next.Task.IsCompleted.Should().BeTrue(editor!.Status.Text + "; transcript: " + f.Main.Transcript);
                return await next.Task;
            }
            editor!.View.CopilotTarget.Text = target.Metadata!.Name.Value;
            const string body = "  original UI task\r\n unchanged  ";
            editor.Request.Text = body;
            if (stop is "dirty-draft") { editor.Editor.Text += "\nUnsent draft change."; }
            if (paused is not null) { paused.Pause = true; }
            Choose(editor, "Run selected with " + provider);
            if (stop is "dirty-draft" or "missing-source" or "workflow-unavailable")
            {
                await controller.WaitForOperation();
                editor.Status.Text.Should().Be((stop switch
                {
                    "dirty-draft" => "Save or reload the current customization draft before running the selected source with Copilot. No request was submitted.",
                    "missing-source" => "Select and load one saved exact source before running it with Copilot. No request was submitted.",
                    _ => "Selected Copilot workflow is unavailable. No source was read or request submitted.",
                }).Replace("Copilot", provider, StringComparison.Ordinal));
                next.Task.IsCompleted.Should().BeFalse();
                (await f.Interactions.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Token)).Messages.Should().BeEmpty();
                (await File.ReadAllBytesAsync(source.Location, f.Token)).Should().Equal(original.CopyBytes());
                authoring.Calls.Should().Be(0);
                controller.Dispose();
                return;
            }
            var read = await NextReview();
            ReadText(read).Should().Contain(source.Location).And.Contain(source.PrimaryFile);
            async Task Decide(Window review, string choice)
            {
                if (stop is "revoked-voice" && choice is "Retain and submit this one request")
                { f.Main.BindVoiceOwnershipGate(() => false); }
                if (!voice || mixed && choice is "Retain and submit this one request")
                { Choose(review, choice); return; }
                var refused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                {
                    if (args.PropertyName is nameof(f.Main.Transcript) && f.Main.Transcript.Contains("reply refused", StringComparison.Ordinal))
                    { refused.TrySetResult(); }
                }
                var output = f.Main.DefaultResponseMode;
                var forbid = mixed && choice is "Read this exact source";
                if (forbid)
                {
                    f.Main.DefaultResponseMode = ResponseOutputMode.VisualOnly;
                    f.Main.PropertyChanged += Changed;
                }
                await f.Main.BeginPushToTalkAsync();
                f.Voice.IsListening.Should().BeTrue(f.Main.ListeningStatus);
                await f.Main.EndPushToTalkAsync();
                f.Voice.PublishTranscript("Kora, " + choice);
                if (forbid)
                {
                    try { await refused.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token); }
                    finally { f.Main.PropertyChanged -= Changed; f.Main.DefaultResponseMode = output; }
                    speech.Spoken.Should().BeEmpty();
                    review.IsVisible.Should().BeTrue("refused speech must leave the exact native card actionable");
                    Choose(review, choice);
                }
            }
            if (stop is "read") { Choose(read, "Cancel"); }
            else
            {
                next = new(TaskCreationOptions.RunContinuationsAsynchronously);
                await Decide(read, "Read this exact source");
                if (paused is not null)
                {
                    await paused.Entered.Task.WaitAsync(f.Token);
                    var owned = controller.WaitForOperation();
                    try
                    {
                        var other = provider is "Claude" ? "Copilot" : "Claude";
                        Choose(editor, "Run selected with " + other);
                        paused.PausedReads.Should().Be(1);
                        if (stop is "task-join") { editor.Request.Text = "Changed original task"; }
                        else if (stop is "close-join") { editor.Close(); }
                        else { Choose(editor, "Stop selected " + other + " request"); }
                        owned.IsCompleted.Should().BeFalse("cancellation or closing cannot release the selected slot before the read joins");
                        (await f.Interactions.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Token)).Messages.Should().BeEmpty();
                    }
                    finally { paused.Release.TrySetResult(); }
                    await owned.WaitAsync(f.Token);
                    paused.PausedReads.Should().Be(1);
                    (await f.Interactions.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Token)).Messages.Should().BeEmpty();
                    editor.Close();
                    return;
                }
                var sourceReview = await NextReview();
                ReadText(sourceReview).Should().Contain(original.Text).And.Contain(body).And.Contain(target.Metadata.Name.Value);
                (await f.Interactions.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Token)).Messages.Should().BeEmpty();
                if (stop is "hosted-source") { Choose(sourceReview, "Cancel"); }
                else
                {
                    next = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    await Decide(sourceReview, "Authorize this exact hosted copy");
                    var retention = await NextReview();
                    ReadText(retention).Should().Contain(body).And.Contain(original.Text);
                    (await f.Interactions.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Token)).Messages.Should().BeEmpty();
                    if (stop is "retention") { Choose(retention, "Cancel"); }
                    else
                    {
                        if (stop is "changed-task") { editor.Request.Text = "Replacement task must not be sent"; }
                        next = new(TaskCreationOptions.RunContinuationsAsynchronously);
                        await Decide(retention, "Retain and submit this one request");
                        if (stop is "complete")
                        {
                            var result = await NextReview();
                            ReadText(result).Should().Contain("No assistant answer retained.");
                            Choose(result, "Close");
                        }
                    }
                }
            }
            await controller.WaitForOperation();
            var messages = (await f.Interactions.ReadConversationPageAsync(target.Authority.SessionId, null, 25, f.Token)).Messages;
            if (stop is "complete")
            {
                var message = messages.Should().ContainSingle().Subject;
                message.Body.Should().Be(body);
                message.Request.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                if (voice)
                {
                    speech.Spoken.Should().HaveCount(mixed ? 1 : 3);
                    foreach (var playback in speech.Spoken)
                    {
                        playback.Should().Contain("Selected source: reviewed").And.Contain("Kind: Agent")
                            .And.Contain("Byte size: " + original.CopyBytes().Length)
                            .And.Contain("Target conversation: " + target.Metadata.Name.Value)
                            .And.Contain("Provider: " + provider).And.Contain(original.Text).And.Contain(body);
                    }
                }
                message.AssistantResponse.Should().BeNull();
                message.Outcome.Should().NotBe(Kora.Core.Dependencies.ModelTurnOutcome.Succeeded);
            }
            else { messages.Should().BeEmpty(); }
            (await File.ReadAllBytesAsync(source.Location, f.Token)).Should().Equal(original.CopyBytes());
            authoring.Calls.Should().Be(0);
            editor.Close();
        });

    private static void Choose(Window view, string caption) => view.GetVisualDescendants().OfType<Button>()
        .Single(button => Equals(button.Content, caption)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static string ReadText(Window view) => string.Join("\n", view.GetVisualDescendants().OfType<TextBox>().Select(box => box.Text));

    private sealed class SelectedSourceSpeech : ITextToSpeechService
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
}
