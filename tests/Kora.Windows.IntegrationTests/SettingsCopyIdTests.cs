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
    [InlineData("Spoken summary limits", "settings.speech-audio.output.summary-words")]
    [InlineData("Spoken summary limits", "settings.speech-audio.output.summary-sentences")]
    [InlineData("Default service and model", "settings.providers.model")]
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
                var item = copy.Command is not null ? copy
                    : copy.Items.OfType<MenuItem>().Single(option => string.Equals(option.Header as string, id, StringComparison.Ordinal));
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
                var ids = browser.SettingIds.ToArray();
                ids.Should().OnlyHaveUniqueItems();
                ids.Should().Contain(
                [
                    "settings.appearance.presence.show", "settings.speech-audio.input.profile", "settings.speech-audio.input.resource", "settings.speech-audio.input.residency",
                    SpeechTextCommand.OptionId, SpeechTextCommand.PlacementId, SpeechTextCommand.DelayId,
                    SpeechTextCommand.WordEmphasisId, SpeechTextCommand.PinId, "settings.responses.presentation.speech-text-screen",
                    "settings.sessions.retention.archive-after-days", "settings.sessions.retention.delete-after-days",
                    ProviderModeCommand.OptionId, ProviderProfileCommand.ServiceOption, ProviderProfileCommand.ProfileOption,
                    "settings.speech-audio.input.continue-last-chat", "settings.speech-audio.input.new-chat-after", "settings.speech-audio.input.one-off",
                    "settings.speech-audio.input.wake-word",
                ]);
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
                f.Main.SelectedSpeechCaptionOption.Should().Be(SpeechCaptionOption.WordEmphasis);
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
            cog.BindSettingIdCopy(["test.setting"], Copy, exception => failure.TrySetResult(exception));
            cog.BindSettingIdCopy(["test.setting"], Copy, exception => failure.TrySetResult(exception));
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
