using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Controls;
using Kora.Core.Voice;
using Kora.NativeUxFixture;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SettingsCopyIdTests
{
    [Theory]
    [InlineData("Reduced motion", "settings.appearance.theme-and-reading.reduced-motion")]
    [InlineData("Escape hides Kora", "settings.appearance.response-window.escape-hides")]
    [InlineData("Show presence", "settings.appearance.presence.show")]
    [InlineData("Speech downloads", "settings.speech-audio.setup.provider")]
    [InlineData("Maximum spoken summary words", "settings.speech-audio.output.summary-words")]
    [InlineData("Maximum spoken summary sentences", "settings.speech-audio.output.summary-sentences")]
    [InlineData("For new chats", "settings.providers.profile")]
    [InlineData("Listen for Kora", "settings.speech-audio.input.automatic-listening")]
    [InlineData("Voice routing times", "settings.speech-audio.input.voice-routing-times")]
    [InlineData("Enter sends the message", "settings.speech-audio.input.enter-submits")]
    [InlineData("Session inactivity retention", "settings.sessions.retention.inactive-sessions")]
    [InlineData("Caption position", "settings.responses.presentation.speech-text-placement")]
    [InlineData("Keep captions after speech", "settings.responses.presentation.speech-text-dismissal-delay")]
    [InlineData("Speech captions", "settings.responses.presentation.speech-text")]
    [InlineData("Caption screen", "settings.responses.presentation.speech-text-screen")]
    public async Task CogCopiesOneExactIdAndPastingItShowsOnlyThatSetting(string settingName, string id)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                browser.ShowFilter(id);
                var cog = window.GetLogicalDescendants().OfType<SettingActionsButton>()
                    .Single(button => string.Equals(button.SettingName, settingName, StringComparison.Ordinal));
                var copy = ((MenuFlyout)cog.Flyout!).Items.OfType<MenuItem>().Single(item => item.Header is "Copy Setting ID");
                ControlAutomationPeer.CreatePeerForElement(copy)!.GetName().Should().Contain("Copy Setting ID");
                copy.Items.Should().BeEmpty("a row exposes one canonical ID, never an input-ID submenu");
                copy.Command.Should().NotBeNull();
                var item = copy;
                var clipboard = window.Clipboard!;
                await clipboard.SetTextAsync("previous synthetic clipboard text");
                var theme = f.Main.ThemeMode;
                var consent = f.Main.HasVoiceConsent;
                await ((AsyncCommand)item.Command!).ExecuteAsync();
                var copied = await clipboard.TryGetTextAsync();
                copied.Should().Be(id);
                f.Main.ThemeMode.Should().Be(theme);
                f.Main.HasVoiceConsent.Should().Be(consent);
                browser.SelectedItem = window.FindControl<SettingsPage>("CallsTab");
                browser.Filter = "  " + copied!.ToUpperInvariant() + "  ";
                Dispatcher.UIThread.RunJobs();
                browser.SelectedItem.Should().BeNull();
                browser.MatchCount.Should().Be(1);
                browser.IsSettingVisible(id).Should().BeTrue();

                window.Hide();
                await FluentActions.Awaiting(() => ((AsyncCommand)item.Command!).ExecuteAsync())
                    .Should().ThrowAsync<InvalidOperationException>();
                (await clipboard.TryGetTextAsync()).Should().Be(id);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task AllIndividualAndCollectionIdsAreUniqueAndResolveToOneResult()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                var ids = browser.Items.SelectMany(page => page.GetLogicalDescendants().OfType<Control>())
                    .Select(SettingsSearch.GetId).Where(id => id.Length > 0).ToArray();
                ids.Select(id => id.ToUpperInvariant()).Should().OnlyHaveUniqueItems(
                    "each declared row must have a distinct ID before the case-insensitive search index is built");
                browser.SettingIds.Should().BeEquivalentTo(ids);
                ids.Should().Contain(
                [
                    "settings.appearance.presence.show", "settings.speech-audio.input.automatic-listening",
                    "settings.speech-audio.input.components",
                    SpeechTextCommand.OptionId, SpeechTextCommand.PlacementId, SpeechTextCommand.DelayId,
                    "settings.responses.presentation.speech-text-screen",
                    "settings.sessions.retention.inactive-sessions",
                    ProviderModeCommand.OptionId, ProviderProfileCommand.ProfileOption,
                    "settings.speech-audio.input.voice-routing-times", "settings.speech-audio.input.one-off",
                ]);
                ids.Should().NotContain(SpeechTextCommand.WordEmphasisId);
                foreach (var id in ids)
                {
                    window.ShowFilter(id);
                    browser.MatchCount.Should().Be(1, id + " must resolve to one setting result");
                    browser.IsSettingVisible(id).Should().BeTrue();
                }
                window.ShowFilter("settings.appearance.presence.show");
                browser.MatchCount.Should().Be(1);
                browser.IsSettingVisible("settings.appearance.presence.show").Should().BeTrue();
                var withoutIds = new List<string>();
                foreach (var cog in window.GetLogicalDescendants().OfType<SettingActionsButton>())
                {
                    var copy = ((MenuFlyout)cog.Flyout!).Items.OfType<MenuItem>()
                        .SingleOrDefault(item => item.Header is "Copy Setting ID");
                    if (copy is null) { withoutIds.Add(cog.SettingName!); }
                }
                // Readiness reports status and offers actions, so its cogs have no setting ID to copy.
                withoutIds.Should().BeEquivalentTo(["Speech and audio", "Readiness", "the on-device AI model", "PowerShell", "the GitHub Copilot CLI"],
                    "every other setting must expose its exact setting IDs");
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task ExactGroupedOptionNavigationSelectsItsEditorWithoutSaving()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                browser.Filter = VoiceCaptureTiming.TrailingSilenceId;
                Dispatcher.UIThread.RunJobs();
                f.Main.SelectedVoiceTimingOption.Should().Be(VoiceCaptureTiming.TrailingSilenceId);
                browser.MatchCount.Should().Be(1);
                window.ShowFilter(SpeechTextCommand.DelayId);
                f.Main.SelectedSpeechCaptionOption.Should().Be(SpeechCaptionOption.DismissalDelay);
                browser.MatchCount.Should().Be(1);
                window.ShowFilter(SpeechTextCommand.WordEmphasisId);
                browser.MatchCount.Should().Be(0);
                f.Main.SelectedSpeechCaptionOption.Should().Be(SpeechCaptionOption.DismissalDelay);
                window.ShowFilter(SpeechTextCommand.PlacementId);
                f.Main.SelectedSpeechCaptionOption.Should().Be(SpeechCaptionOption.Placement);
                browser.MatchCount.Should().Be(1);
                f.Main.IsVoiceEnabled.Should().BeFalse();
                f.Main.HasVoiceConsent.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task RetiredUiIdsDoNotResolveOrBecomeCommandAliases()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                foreach (var id in new[]
                {
                    "settings.speech-audio.input.wake-word",
                    "settings.speech-audio.input.profile", "settings.speech-audio.input.resource", "settings.speech-audio.input.residency",
                    "settings.speech-audio.input.continue-last-chat", "settings.speech-audio.input.new-chat-after",
                    "settings.sessions.retention.archive-after-days", "settings.sessions.retention.delete-after-days",
                    "settings.providers.default-service", "settings.providers.model", "settings.providers.reasoning", "settings.providers.context",
                    SpeechTextCommand.PinId,
                })
                {
                    browser.ShowFilter(id);
                    browser.MatchCount.Should().Be(0, id + " is not a current public row ID");
                    browser.ExactSettingId.Should().BeNull();
                    browser.IsSettingVisible(id).Should().BeFalse();
                }
                // The Speech-to-text provider row and its command grammar keep the current components ID.
                browser.ShowFilter("settings.speech-audio.input.components");
                browser.MatchCount.Should().Be(1);
                browser.ExactSettingId.Should().Be("settings.speech-audio.input.components");
                browser.IsSettingVisible("settings.speech-audio.input.components").Should().BeTrue();
                SpeechInputCommand.Parse("get settings.speech-audio.input.components", "Kora")!.Operation
                    .Should().Be(AppearanceCommandOperation.Get);
                SpeechInputCommand.Parse("get settings.speech-audio.input.profile", "Kora").Should().BeNull();
                ProviderProfileCommand.Parse("get " + ProviderProfileCommand.ServiceOption, "Kora").Should().NotBeNull();
                SpeechTextCommand.Parse("get " + SpeechTextCommand.PinId, "Kora").Should().NotBeNull();
                f.Main.IsVoiceEnabled.Should().BeFalse();
                f.Main.HasVoiceConsent.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task FailedCopyReportsTheFailureWithoutResetOrAutomaticRetry()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var resets = 0;
            var copies = 0;
            var failure = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
            var reset = new AsyncCommand(() => { resets++; return Task.CompletedTask; }, exception => failure.TrySetException(exception));
            var cog = new SettingActionsButton { SettingName = "Test setting", ResetCommand = reset };
            cog.BindSettingIdCopy("test.setting", Copy, exception => failure.TrySetResult(exception));
            cog.BindSettingIdCopy("test.setting", Copy, exception => failure.TrySetResult(exception));
            var menu = (MenuFlyout)cog.Flyout!;
            var copy = menu.Items.OfType<MenuItem>().Single(item => item.Header is "Copy Setting ID");
            menu.Items.OfType<MenuItem>().Single(item => item.Header is "Reset setting").Command.Should().BeSameAs(reset);
            copy.Command!.Execute(null);
            (await failure.Task).Should().BeOfType<IOException>();
            copies.Should().Be(1);
            resets.Should().Be(0);

            Task Copy(string id)
            {
                id.Should().Be("test.setting");
                copies++;
                return Task.FromException(new IOException("Deterministic clipboard write failure."));
            }
        });
    }
}
