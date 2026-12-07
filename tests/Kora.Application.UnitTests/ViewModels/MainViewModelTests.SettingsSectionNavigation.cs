using System.Reflection;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task SettingsSectionNavigationPreservesPendingDetailsQuestion()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var details = new PendingDetailsQuestion(f);
        await details.PresentAsync();
        var title = f.ViewModel.ResponseTitle;
        var body = f.ViewModel.ResponseBody;
        var question = f.ViewModel.CurrentDetailsOffer;
        f.ViewModel.BindSettingsSectionNavigation(new SettingsNavigationFake());
        await f.RunAsync("open call settings");
        await f.RunAsync("open speech settings and approve once");
        var queued = typeof(Kora.Application.ViewModels.MainViewModel).GetMethod("ExecuteSettingsSectionCommand",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        await (Task)queued.Invoke(f.ViewModel,
            [Kora.Application.Configuration.SettingsSectionCommand.Parse("open speech settings and approve once", f.ViewModel.AssistantName),
                "open speech settings and approve once", Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand, null])!;
        f.ViewModel.HasDetailsQuestion.Should().BeTrue();
        f.ViewModel.CurrentDetailsOffer.Should().BeSameAs(question);
        f.ViewModel.ResponseTitle.Should().Be(title);
        f.ViewModel.ResponseBody.Should().Be(body);
        f.ViewModel.HostedModelsEnabled.Should().BeFalse();
        f.Session.LockCalls.Should().Be(0);
        f.ViewModel.Transcript.Should().StartWith("Choose a Settings page, group or full setting ID.");
    }

    [Theory]
    [InlineData("show setting settings.speech-audio.output.windows-rate")]
    [InlineData("view setting settings.speech-audio.output.windows-rate")]
    [InlineData("open setting settings.speech-audio.output.windows-rate")]
    public async Task SettingsSearchCommandOpensTheFilterWithoutChangingSettings(string phrase)
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        await f.RunAsync(phrase);
        presenter.Filters.Should().Equal("settings.speech-audio.output.windows-rate");
        presenter.Sections.Should().BeEmpty();
        f.ViewModel.Transcript.Should().Be("Settings opened. No setting or permission changed.");
        f.AppearancePreferences.SavedMode.Should().BeNull();
        f.ViewModel.IsVoiceEnabled.Should().BeFalse();

        f.Audit.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData("source")]
    [InlineData("token")]
    [InlineData("lifetime")]
    [InlineData("locked")]
    [InlineData("owner")]
    [InlineData("owner-revision")]
    [InlineData("owner-binding")]
    [InlineData("presenter")]
    [InlineData("name")]
    [InlineData("call")]
    public async Task ConversationalSettingsSearchRevalidatesTheOriginalHostAcrossUiDispatch(string loss)
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        long ownerRevision = 1;
        f.ViewModel.BindCallOwnershipGate(static () => true, () => ownerRevision);
        using var cancellation = new CancellationTokenSource();
        var source = true;
        f.Dispatcher.BeforeInvokeAsync = async () =>
        {
            switch (loss)
            {
                case "source": source = false; break;
                case "token": cancellation.Cancel(); break;
                case "lifetime": presenter.Live = false; break;
                case "locked": f.Session.IsUnlocked = false; break;
                case "owner": f.ViewModel.BindCallOwnershipGate(static () => false); break;
                case "owner-revision": ownerRevision++; break;
                case "owner-binding": f.ViewModel.BindCallOwnershipGate(static () => true, () => ownerRevision); break;
                case "presenter": f.ViewModel.BindSettingsSectionNavigation(null); break;
                case "name":
                    f.ViewModel.AssistantNameInput = "Nova";
                    await f.ViewModel.ApplyAssistantNameCommand.ExecuteAsync();
                    break;
                case "call":
                    await f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi,
                        f.ViewModel.CallPolicyRevision, TestContext.Current.CancellationToken);
                    break;
            }
        };
        await FluentActions.Awaiting(() => HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => f.ViewModel.ShowSettingFilterAsync("voice speed", () => source, cancellation.Token)))
            .Should().ThrowAsync<OperationCanceledException>();
        presenter.Filters.Should().BeEmpty();
    }

    [Fact]
    public async Task ConversationalSettingsSearchRejectsMissingPresenterAndInvalidFiltersBeforeDispatch()
    {
        var f = new Fixture();
        await FluentActions.Awaiting(() => f.ViewModel.ShowSettingFilterAsync("voice", null!, CancellationToken.None))
            .Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => f.ViewModel.ShowSettingFilterAsync("", static () => true, CancellationToken.None))
            .Should().ThrowAsync<ArgumentException>();
        await FluentActions.Awaiting(() => f.ViewModel.ShowSettingFilterAsync("voice", static () => true, CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData("open appearance settings", SettingsSection.Appearance)]
    [InlineData("open speech settings", SettingsSection.SpeechAudio)]
    [InlineData("open audio settings", SettingsSection.SpeechAudio)]
    [InlineData("open microphone settings", SettingsSection.SpeechAudio)]
    [InlineData("open response settings", SettingsSection.Responses)]
    [InlineData("open session settings", SettingsSection.Sessions)]
    [InlineData("open call settings", SettingsSection.Calls)]
    public async Task SettingsSectionNavigationUsesOnlyTheTypedPresenterWithoutSettingOrAudioEffects(
        string phrase, SettingsSection section)
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        var events = f.Events.ToArray();
        var preferences = f.Preferences.LoadSelection();
        var originalTitle = f.ViewModel.ResponseTitle;
        var originalBody = f.ViewModel.ResponseBody;
        var generic = 0;
        f.ViewModel.SettingsRequested += (_, _) => generic++;

        await f.RunAsync(phrase);
        await f.RunAsync(phrase);

        presenter.Sections.Should().Equal(section, section);
        presenter.Origins.Should().OnlyContain(origin => origin == RequestOrigin.LocalUi);
        presenter.Requests.Should().OnlyHaveUniqueItems();
        f.ViewModel.Transcript.Should().Be("Settings opened. No setting or permission changed.");
        f.ViewModel.ResponseTitle.Should().Be(originalTitle);
        f.ViewModel.ResponseBody.Should().Be(originalBody);
        f.Events.Should().Equal(events);
        f.Preferences.LoadSelection().Should().Be(preferences);
        f.AppearancePreferences.SavedMode.Should().BeNull();
        f.AudioPreferences.SavedMicrophoneId.Should().BeNull();
        f.Voice.StartedMicrophone.Should().BeNull();
        f.ViewModel.IsVoiceEnabled.Should().BeFalse();
        f.ViewModel.HasVoiceConsent.Should().BeFalse();
        f.ViewModel.IsManualCallActive.Should().BeFalse();

        f.Audit.Events.Should().BeEmpty();
        generic.Should().Be(0);
    }

    [Fact]
    public async Task SettingsSectionNavigationFailsClosedWhenTheSavedNameIsInvalid()
    {
        var f = new Fixture();
        f.NamePreferences.Name = "\0";
        await f.ViewModel.InitializeAsync();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        await f.RunAsync("open appearance settings");
        presenter.Sections.Should().BeEmpty();
        f.ViewModel.Transcript.Should().StartWith("Settings were not opened from this request.");
    }

    [Theory]
    [InlineData("unbound")]
    [InlineData("lifetime")]
    [InlineData("locked")]
    [InlineData("private")]
    [InlineData("owner")]
    [InlineData("owner-revision")]
    [InlineData("owner-rebound")]
    [InlineData("rebind")]
    [InlineData("name")]
    [InlineData("disposed")]
    [InlineData("hide-reshow")]
    public async Task SettingsSectionNavigationRejectsAdmissionLossBeforeUiDispatch(string loss)
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(string.Equals(loss, "unbound", StringComparison.Ordinal) ? null : presenter);
        long owner = 1;
        f.ViewModel.BindCallOwnershipGate(static () => true, () => owner);
        f.Dispatcher.BeforeInvoke = () =>
        {
            switch (loss)
            {
                case "lifetime": presenter.Live = false; break;
                case "locked": f.Session.IsUnlocked = false; break;
                case "private": f.ViewModel.CloseForObservedPrivacyEvent("fixture", true); break;
                case "owner": f.ViewModel.BindCallOwnershipGate(static () => false); break;
                case "owner-revision": owner++; break;
                case "owner-rebound":
                    f.ViewModel.BindCallOwnershipGate(static () => false);
                    f.ViewModel.BindCallOwnershipGate(static () => true);
                    break;
                case "rebind": f.ViewModel.BindSettingsSectionNavigation(null); break;
                case "name": f.ViewModel.BindSettingsSectionNavigation(new SettingsNavigationFake()); break;
                case "disposed": f.ViewModel.Dispose(); break;
                case "hide-reshow": presenter.Revision += 2; break;
            }
        };
        await f.RunAsync("open audio settings");
        presenter.Sections.Should().BeEmpty();
        f.ViewModel.Transcript.Should().StartWith(string.Equals(loss, "unbound", StringComparison.Ordinal)
            ? "The Settings window is unavailable in this app session."
            : "Settings could not be confirmed open.");

    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SettingsSectionNavigationReportsNativeAndDispatcherFailures(bool dispatcher)
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake { Failure = new InvalidOperationException("native unavailable") };
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        if (dispatcher) { f.Dispatcher.InvokeException = new InvalidOperationException("dispatch unavailable"); }
        await f.RunAsync("open audio settings");
        f.ViewModel.Transcript.Should().StartWith("Settings could not be confirmed open.");

    }

    [Fact]
    public async Task SettingsSectionNavigationRejectsAdmissionLossInsideThePresenter()
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake { AfterNavigate = () => f.Session.IsUnlocked = false };
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        await f.RunAsync("open audio settings");
        f.ViewModel.Transcript.Should().StartWith("Settings could not be confirmed open.");
    }

    [Theory]
    [InlineData("Nova Prime, open microphone settings", true)]
    [InlineData("open microphone settings", false)]
    public async Task SettingsSectionNavigationRequiresCurrentNameForVoiceAndRetainsOriginalOrigin(string phrase, bool expected)
    {
        var f = new Fixture();
        await f.ViewModel.InitializeAsync();
        f.ViewModel.AssistantNameInput = "Nova Prime";
        await f.ViewModel.ApplyAssistantNameCommand.ExecuteAsync();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        await f.RaiseActivatedTranscriptAsync(phrase, 1);
        presenter.Sections.Should().HaveCount(expected ? 1 : 0);
        presenter.Origins.Should().OnlyContain(origin => origin == RequestOrigin.ActivatedVoice);
        f.ViewModel.Transcript.Should().StartWith(expected ? "Settings opened." : "Settings were not opened from this request.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SettingsSectionNavigationRejectsVoiceGenerationLossAcrossBothDispatches(bool firstDispatch)
    {
        var f = new Fixture();
        await f.RaiseActivatedTranscriptAsync("Kora, what can you do", 1);
        await f.ViewModel.BeginPushToTalkAsync();
        await f.ViewModel.EndPushToTalkAsync();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        f.Dispatcher.BeforeInvoke = firstDispatch
            ? f.Voice.AdvanceGeneration
            : () => f.Dispatcher.BeforeInvoke = f.Voice.AdvanceGeneration;
        await f.Voice.RaiseTranscriptAsync("Kora, open audio settings", 1);
        presenter.Sections.Should().BeEmpty();
        f.ViewModel.Transcript.Should().StartWith(firstDispatch ? "Settings navigation was not opened because" : "Settings could not be confirmed open.");
    }

    [Fact]
    public async Task SettingsSectionNavigationNeverAcceptsAnExternalAuthority()
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        await HostRequestRunner.RunAsync(RequestOrigin.HostSystem, () => f.RunAsync("open audio settings"));
        presenter.Sections.Should().BeEmpty();
        f.ViewModel.Transcript.Should().StartWith("Settings were not opened from this request.");
    }

    [Theory]
    [InlineData(SecurityAuditInitiator.ModelSuggestion)]
    [InlineData(SecurityAuditInitiator.LocalUser)]
    [InlineData((SecurityAuditInitiator)999)]
    public async Task SettingsSectionNavigationRejectsNonCommandInitiatorsAtThePrivateRoutingBoundary(
        SecurityAuditInitiator initiator)
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        await InvokeTranscriptForTest(f.ViewModel, "open audio settings", initiator);
        presenter.Sections.Should().BeEmpty();
        f.ViewModel.Transcript.Should().StartWith("Settings were not opened from this request.");
    }

    private sealed class SettingsNavigationFake : ISettingsSectionNavigation
    {
        public bool Live { get; set; } = true;
        public long Revision { get; set; }
        public InvalidOperationException? Failure { get; init; }
        public Action? AfterNavigate { get; set; }
        public List<SettingsSection> Sections { get; } = [];
        public List<string> Filters { get; } = [];
        public List<RequestOrigin> Origins { get; } = [];
        public List<HostId<RequestIdentity>> Requests { get; } = [];

        public Func<bool> CaptureLifetime()
        {
            var revision = Revision;
            return () => Live && Revision == revision;
        }

        public void Navigate(SettingsSection section, Func<bool> admitted)
        {
            admitted().Should().BeTrue();
            if (Failure is not null) { throw Failure; }
            Sections.Add(section);
            Origins.Add(HostActivity.Current!.Request.Origin);
            Requests.Add(HostActivity.Current.Request.RequestId);
            AfterNavigate?.Invoke();
        }

        public void ShowFilter(string query, Func<bool> admitted)
        {
            admitted().Should().BeTrue();
            if (Failure is not null) { throw Failure; }
            Filters.Add(query);
            Origins.Add(HostActivity.Current!.Request.Origin);
            Requests.Add(HostActivity.Current.Request.RequestId);
            AfterNavigate?.Invoke();
        }
    }
}
