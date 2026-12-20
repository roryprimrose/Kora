using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ModelPhrasesAnswerFromCachedCataloguesAndPageWithoutWritingOrRefreshing(bool voice)
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.LargeCatalogue = true;
        f.ProfilePreferences.Value = new(ProviderService.Claude,
            [new(ProviderService.Claude, new("account"), new(1), new("exact-model0"), new("managed-effort0"), new("managed-window0"))]);
        f.Voice.Microphones = [new MicrophoneDevice("voice-fixture", "Synthetic microphone")];
        f.Voice.DefaultMicrophoneId = "voice-fixture";
        await f.ViewModel.InitializeAsync();
        async Task Ask(string text)
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + text, 1); }
            else { await f.RunAsync(text); }
        }

        await Ask("what AI services can I use?");
        f.ViewModel.ResponseTitle.Should().Be("AI services");
        f.ViewModel.ResponseBody.Should().Contain("Claude: 64 models.").And.EndWith("Default service: Claude.");
        await Ask("more Claude models");
        f.ViewModel.ResponseBody.Should().StartWith("Claude models: ").And.Contain("And 58 more; say 'more Claude models'.");
        await Ask("more Claude models");
        f.ViewModel.ResponseBody.Should().StartWith("More Claude models: ").And.Contain("And 52 more");
        await Ask("more Copilot models");
        f.ViewModel.ResponseBody.Should().StartWith("GitHub Copilot models: ");
        await Ask("what Claude models are available");
        f.ProfileCatalogue.Revision = 2;
        await Ask("more Claude models");
        f.ViewModel.ResponseBody.Should().StartWith("Claude models: ");
        await Ask("what's my default Claude model?");
        f.ViewModel.ResponseTitle.Should().Be("Default Claude model");
        f.ViewModel.ResponseBody.Should().Contain("isn't available because Claude's model list changed since it was chosen");
        f.ViewModel.CanChangeProviderProfile.Should().BeTrue();
        f.ProfileCatalogue.Refreshes.Should().BeEmpty();
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task ModelPhrasesReportUnavailableHostsAndFailuresWithoutChangingSettings()
    {
        var missing = new Fixture();
        await using var missingAdmission = missing.OutputAdmission;
        await missing.ViewModel.InitializeAsync();
        await missing.RunAsync("what AI services can I use");
        missing.ViewModel.Transcript.Should().Contain("AI service information needs original input");

        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        await f.RunAsync("what Claude models are available");
        f.ViewModel.ResponseBody.Should().Be("Claude's model list isn't available because Claude isn't available to me yet. Choose another service.");
        f.ProfileCatalogue.BeforeObservation = () => throw new HttpRequestException("Synthetic offline service");
        await f.RunAsync("what Claude models are available");
        f.ViewModel.ResponseTitle.Should().Be("AI service information unavailable.");
        f.ViewModel.CanChangeProviderProfile.Should().BeTrue();
        f.ProfilePreferences.Writes.Should().Be(0);
        var calls = f.ProfileCatalogue.Calls;
        f.ViewModel.Dispose();
        await f.ViewModel.ExecuteModelSelectionQueryAsync(new(ModelSelectionQuery.Services), Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand,
            TestContext.Current.CancellationToken);
        f.ProfileCatalogue.Calls.Should().Be(calls);
    }

    [Theory]
    [InlineData("foreground")]
    [InlineData("last-selected")]
    [InlineData("none")]
    [InlineData("typed-last-selected")]
    [InlineData("unbound")]
    [InlineData("failure")]
    [InlineData("stale-foreground")]
    [InlineData("stale-last")]
    public async Task ChatModelPhraseReadsOnlyTheAddressedChatWithoutAppFallback(string target)
    {
        var f = new Fixture();
        await using var admission = f.OutputAdmission;
        await using var policy = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        if (target is not "unbound") { f.ViewModel.BindSessionProviderProfiles(policy.Service); }
        f.Voice.Microphones = [new MicrophoneDevice("voice-fixture", "Synthetic microphone")];
        f.Voice.DefaultMicrophoneId = "voice-fixture";
        await f.ViewModel.InitializeAsync();
        var entry = new SessionWorkspaceEntry(policy.Session, null);
        if (target is "last-selected" or "typed-last-selected") { f.ViewModel.PublishLastSelectedConversationTarget(new(entry, static () => true)); }
        else if (target is "stale-last") { f.ViewModel.PublishLastSelectedConversationTarget(new(entry, static () => false)); }
        else if (target is "stale-foreground") { f.ViewModel.PublishForegroundConversationTarget(new(entry, static () => false)); }
        else if (target is not "none") { f.ViewModel.PublishForegroundConversationTarget(new(entry, static () => true)); }
        if (target is "failure") { policy.AfterProfileRead = _ => throw new IOException("Synthetic unreadable policy"); }

        if (target is "typed-last-selected") { await f.RunAsync("which model is this session using?"); }
        else { await f.RaiseActivatedTranscriptAsync("Kora, which model is this session using?", 1); }

        if (target is "failure")
        {
            f.ViewModel.ResponseTitle.Should().Be("This session's model is unavailable.");
            f.ViewModel.ResponseBody.Should().EndWith(" Nothing was changed.");
        }
        else
        {
            (f.ViewModel.ResponseTitle, f.ViewModel.ResponseBody).Should().Be(target switch
            {
                "foreground" or "last-selected" => ("This session's model",
                    "This session uses On-device (Ollama) Advertised fake model with thinking level Provider-managed reasoning and conversation size Provider-managed context, saved for this chat."),
                "none" or "typed-last-selected" or "stale-foreground" or "stale-last" =>
                    ("Select a session first.", "Open or select a session, then ask again. No app default was substituted."),
                _ => ("This session's model is unavailable.", "Session model settings aren't available in this host."),
            });
        }
        policy.Snapshot.Revision.Should().Be(0);
        policy.Profiles.Preferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("restricted", true)]
    [InlineData("allowed", false)]
    [InlineData("unbound", false)]
    [InlineData("none", false)]
    public async Task SpokenListsSayWhenTheAddressedChatCantUseOnlineServices(string target, bool note)
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await using var policy = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        policy.Modes.Mode = target is "allowed" ? Kora.Core.Dependencies.ModelProviderMode.HostedPreferred
            : Kora.Core.Dependencies.ModelProviderMode.LocalOnly;
        if (target is not "unbound") { f.ViewModel.BindSessionProviderProfiles(policy.Service); }
        await f.ViewModel.InitializeAsync();
        if (target is not "none") { f.ViewModel.PublishForegroundConversationTarget(new(new SessionWorkspaceEntry(policy.Session, null), static () => true)); }

        await f.RunAsync("what AI services can I use?");
        var services = f.ViewModel.ResponseBody;
        await f.RunAsync("what Claude models are available?");

        services.EndsWith("This session uses on-device models only, so it can't use online services.", StringComparison.Ordinal).Should().Be(note);
        f.ViewModel.ResponseBody.EndsWith("This session uses on-device models only, so it can't use these.", StringComparison.Ordinal).Should().Be(note);
    }

    [Fact]
    public async Task SettingsServiceStatusExplainsAnUnavailableSavedChoice()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Claude,
            [new(ProviderService.Claude, new("account"), new(1), new("retired-model"), new("managed-effort"), new("managed-window"))]);
        await f.ViewModel.InitializeAsync();
        await f.RunAsync("get settings.providers.profile");

        f.ViewModel.ProviderSelectedServiceStatus.Should().EndWith(
            "The saved model isn't available because Claude no longer offers that model. "
            + "Choose a Claude model in Settings, Models. Say 'what Claude models are available' to hear them.");
        f.ProfilePreferences.Writes.Should().Be(0);
    }
}
