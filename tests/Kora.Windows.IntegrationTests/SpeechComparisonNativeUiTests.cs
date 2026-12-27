using System.Reflection;

using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Application.Voice;
using Kora.Controls;
using Kora.Core.Voice;
using Kora.NativeUxFixture;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SpeechComparisonNativeUiTests
{
    private static readonly string[] SpeechSetupPaths = ["settings.speech-audio.setup", "SPEECH-AUDIO.SETUP"];
    private static readonly string[] UnsupportedSettings =
    [
        "settings.speech-audio.setup.setup-comparison",
        "settings.responses.output.muted-output-fallback",
        "settings.responses.presentation.speech-text-word-emphasis",
    ];

    [Fact]
    public async Task Unsupported_settings_cannot_be_revealed_by_search()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var fixture = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await fixture.InitializeAsync();
            var window = new SettingsWindow(fixture.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                foreach (var id in UnsupportedSettings)
                {
                    browser.ShowFilter(id);
                    browser.MatchCount.Should().Be(0, id);
                }
                browser.ShowFilter("settings.speech-audio.input.device");
                browser.MatchCount.Should().Be(1);
                browser.ShowFilter("settings.responses.presentation.speech-text");
                browser.MatchCount.Should().Be(1);
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SpeechSetupSearchKeepsOnlyAvailableRowsInTheirNewGroups(bool hasProfiles)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            const string downloadsId = "settings.speech-audio.setup.provider";
            const string comparisonId = "settings.speech-audio.setup.setup-comparison";
            const string voiceId = "settings.speech-audio.output.voice";
            var runtime = new Runtime();
            await using var comparison = new SpeechSetupComparison(runtime, runtime);
            await using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true);
            await fixture.InitializeAsync(null, speechSetupComparison: hasProfiles ? comparison : null);
            var window = new SettingsWindow(fixture.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                var speech = window.FindControl<SettingsPage>("SpeechAudioTab")!;
                browser.ShowGroup(speech, "Output");
                speech.GetVisualDescendants().OfType<Border>().Where(card => card.IsEffectivelyVisible)
                    .Select(SettingsSearch.GetId).Where(id => id.Length > 0).Take(2)
                    .Should().Equal(downloadsId, voiceId);
                browser.IsSettingVisible(comparisonId).Should().BeFalse();
                browser.ShowGroup(speech, "Input");
                browser.IsSettingVisible(comparisonId).Should().Be(hasProfiles);
                browser.IsSettingVisible(downloadsId).Should().BeFalse();

                browser.ShowFilter("Setup");
                browser.IsSettingVisible(downloadsId).Should().BeTrue();
                browser.IsSettingVisible(comparisonId).Should().Be(hasProfiles);
                foreach (var path in SpeechSetupPaths)
                {
                    browser.ShowFilter(path);
                    browser.SelectedItem.Should().BeSameAs(speech);
                    browser.MatchCount.Should().Be(hasProfiles ? 2 : 1);
                    browser.IsSettingVisible(downloadsId).Should().BeTrue();
                    browser.IsSettingVisible(comparisonId).Should().Be(hasProfiles);
                    var groups = ((TreeViewItem)browser.SectionTree.SelectedItem!).Items.Cast<TreeViewItem>();
                    groups.Single(item => item.Header is "Input").IsVisible.Should().Be(hasProfiles);
                    browser.SectionTree.SelectedItem = groups.Single(item => item.Header is "Output");
                    browser.MatchCount.Should().Be(1);
                    browser.IsSettingVisible(downloadsId).Should().BeTrue();
                    browser.IsSettingVisible(voiceId).Should().BeFalse();
                }

                browser.ShowFilter("settings.speech-audio.output");
                browser.IsSettingVisible(downloadsId).Should().BeTrue();
                browser.IsSettingVisible(comparisonId).Should().BeFalse();
                browser.ShowFilter("settings.speech-audio.input");
                browser.IsSettingVisible(comparisonId).Should().Be(hasProfiles);
                browser.IsSettingVisible(downloadsId).Should().BeFalse();
                browser.ShowFilter(comparisonId);
                browser.MatchCount.Should().Be(hasProfiles ? 1 : 0);
                browser.ExactSettingId.Should().Be(hasProfiles ? comparisonId : null);
                browser.RevealSetting(downloadsId);
                browser.SelectedItem.Should().BeSameAs(speech);
                browser.IsSettingVisible(downloadsId).Should().BeTrue();
                runtime.Captures.Should().Be(0);
                fixture.Voice.StartCalls.Should().Be(0);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task ActualSettingsControlsCompleteReviewTestResultsCancelJoinRecoveryAndCloseWithInertFakes()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var runtime = new Runtime();
            await using var comparison = new SpeechSetupComparison(runtime, runtime);
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true);
            await using var admission = new AudioControlAdmission(fixture.Interactions, fixture.Interactions, new(fixture.Tasks));
            var detailPreferences = new LocalDetailPresentationPreferences(fixture);
            var details = new DetailPresentationConfigurationService(detailPreferences, admission, fixture.Audit, TimeProvider.System);
            var executionPreferences = new LocalConversationExecutionPreferences(fixture);
            var execution = new ConversationExecutionConfigurationService(executionPreferences, admission, fixture.Audit);
            execution.Observe();
            await using var startupAdmission = new LogonStartupAdmission(fixture.Interactions, fixture.Interactions, new(fixture.Tasks));
            var startupPreferences = new LocalStartupPresentationPreferences(fixture);
            var startup = new StartupPresentationConfigurationService(startupPreferences, startupAdmission, fixture.Audit, TimeProvider.System);
            await fixture.InitializeAsync(null, speechSetupComparison: comparison, detailPresentationConfiguration: details,
                conversationExecution: execution, startupPresentationConfiguration: startup);
            fixture.Main.DetailPresentationStatus.Should().Be(details.Description);
            fixture.Main.ConversationExecutionStatus.Should().Be(execution.Description);
            fixture.Main.StartupPresentationNote.Should().BeNull();
            detailPreferences.Load().Should().BeNull();
            executionPreferences.Load().Should().BeNull();
            startupPreferences.Load().Should().BeNull();
            fixture.Main.BindVoiceOwnershipGate(static () => true);
            await fixture.Main.SetVoiceConsentAsync(true);
            await fixture.Main.ToggleListeningCommand.ExecuteAsync();
            fixture.Main.IsVoiceEnabled.Should().BeFalse();
            using var controller = new SettingsWindowController(fixture.Main, NullLogger<SettingsWindowController>.Instance);
            fixture.Main.ShowSettings();
            // Read only the existing singleton window handle; exercise its real bindings and lifecycle.
            var window = (SettingsWindow)typeof(SettingsWindowController).GetField("window",
                BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(controller)!;
            window.ShowVoiceRecovery();
            window.UpdateLayout();
            var controls = window.GetVisualDescendants().ToArray();
            var phrase = controls.OfType<TextBox>().Single(box =>
                string.Equals(ControlAutomationPeer.CreatePeerForElement(box)!.GetName(),
                    "Phrase you’ll say during the test", StringComparison.Ordinal));
            phrase.Text = "Kora confirm operation";
            Dispatcher.UIThread.RunJobs();
            fixture.Main.SpeechComparisonPhrase.Should().Be("Kora confirm operation");
            var review = Button(fixture.Main.ReviewSpeechComparisonCommand);
            var test = Button(fixture.Main.TestSpeechComparisonCommand);
            var cancel = Button(fixture.Main.CancelSpeechComparisonCommand);
            ControlAutomationPeer.CreatePeerForElement(test)!.GetName().Should().Be("Test with microphone");
            runtime.Captures.Should().Be(0);
            await ((AsyncCommand)review.Command!).ExecuteAsync();
            Dispatcher.UIThread.RunJobs();
            test.IsEnabled.Should().BeTrue(fixture.Main.SpeechComparisonStatus);
            await ((AsyncCommand)test.Command!).ExecuteAsync();
            Dispatcher.UIThread.RunJobs();
            fixture.Main.SpeechComparisonResults.Should().Contain("correct").And.Contain("12.0 ms").And.Contain("unknown");
            fixture.Main.SpeechComparisonStatus.Should().Contain("complete");
            runtime.Captures.Should().Be(2);
            await ((AsyncCommand)cancel.Command!).ExecuteAsync();
            fixture.Main.SpeechComparisonResults.Should().BeEmpty();

            runtime.Hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
            await ((AsyncCommand)review.Command!).ExecuteAsync();
            var run = ((AsyncCommand)test.Command!).ExecuteAsync();
            await runtime.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);
            var stopping = ((AsyncCommand)cancel.Command!).ExecuteAsync();
            stopping.IsCompleted.Should().BeFalse();
            comparison.IsRunning.Should().BeTrue();
            runtime.Hold.SetResult(new("Late inert result", TimeSpan.FromMilliseconds(12)));
            await Task.WhenAll(run, stopping);
            fixture.Main.SpeechComparisonResults.Should().BeEmpty();
            comparison.IsRunning.Should().BeFalse();
            runtime.Hold = null;
            await ((AsyncCommand)review.Command!).ExecuteAsync();
            await ((AsyncCommand)test.Command!).ExecuteAsync();
            fixture.Main.SpeechComparisonResults.Should().Contain("correct");
            fixture.Voice.StartCalls.Should().Be(0);
            fixture.Main.IsVoiceEnabled.Should().BeFalse();
            fixture.Main.HasVoiceConsent.Should().BeTrue();
            window.Close();
            Dispatcher.UIThread.RunJobs();
            fixture.Main.SpeechComparisonResults.Should().BeEmpty();
            fixture.Main.SpeechComparisonPhrase.Should().NotContain("confirm operation");
            detailPreferences.Load().Should().BeNull();
            executionPreferences.Load().Should().BeNull();
            startupPreferences.Load().Should().BeNull();

            Button Button(AsyncCommand command) => controls.OfType<Button>().Single(button => ReferenceEquals(button.Command, command));
        });
    }

    private sealed class Runtime : ISpeechSetupComparisonRuntime, ISpeechInputProfileRuntime
    {
        public SpeechInputGeneration ProfileGeneration { get; } = new(0, SpeechInputSelection.Default);
        public bool IsProfileAvailable => true;
        public int Captures { get; private set; }
        public TaskCompletionSource<SpeechComparisonObservation>? Hold { get; set; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public IReadOnlyList<SpeechComparisonProfile> GetComparisonProfiles() => [new(SpeechInputSelection.Default, "Installed fixture profile")];
        public Task<ISpeechSetupComparisonLease> AcquireComparisonAsync(SpeechInputGeneration generation,
            MicrophoneDevice microphone, Func<bool> eligible, CancellationToken cancellationToken)
        {
            eligible().Should().BeTrue();
            return Task.FromResult<ISpeechSetupComparisonLease>(new Lease(this));
        }
        public void InitializeProfile(SpeechInputSelection? selection) => throw new NotSupportedException();
        public Task<ISpeechInputProfileSwitch> RetireProfileAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        private sealed class Lease(Runtime owner) : ISpeechSetupComparisonLease
        {
            public Task<SpeechComparisonObservation> CaptureAsync(SpeechComparisonProfile profile, Action recordingStarted,
                CancellationToken cancellationToken)
            {
                recordingStarted();
                owner.Captures++;
                if (owner.Hold is { } held) { owner.Entered.TrySetResult(); return held.Task; }
                return Task.FromResult(new SpeechComparisonObservation("Kora confirm operation", TimeSpan.FromMilliseconds(12)));
            }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
