using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Refresh_reports_a_missing_pinned_microphone_even_when_another_device_is_available()
    {
        var f = new Fixture();
        f.Voice.Microphones = [new Kora.Core.Voice.MicrophoneDevice("0", "Headset")];
        f.Voice.DefaultMicrophoneId = "0";
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.DependencyStartupCheck.WaitAsync(TestContext.Current.CancellationToken);
        await f.ViewModel.SelectMicrophoneAsync(f.ViewModel.Microphones.Single(device =>
            string.Equals(device.Id, "0", StringComparison.Ordinal)), f.ViewModel.MicrophoneTopologyRevision);
        f.Voice.Microphones = [new Kora.Core.Voice.MicrophoneDevice("other", "Other microphone")];
        f.Voice.DefaultMicrophoneId = "other";
        f.WindowActions.Clear();

        await f.ViewModel.DetectMicrophonesAsync();

        f.ViewModel.SelectedMicrophone!.Id.Should().Be("0");
        f.ViewModel.ResponseTitle.Should().Be("The selected microphone is unavailable.");
        f.ViewModel.ResponseActions.Should().ContainSingle().Which.SettingsPath.Should().Be("settings.speech-audio.input.device");
        f.WindowActions.Should().Contain(WindowAction.Show);
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Ready_refresh_preserves_the_current_reply_and_does_not_publish_a_window()
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.RunAsync("stop speaking");
        var title = f.ViewModel.ResponseTitle;
        var body = f.ViewModel.ResponseBody;
        var actions = f.ViewModel.ResponseActions;
        var speech = f.TextToSpeech.SpeakCalls;
        f.WindowActions.Clear();

        await f.ViewModel.DetectMicrophonesAsync();

        f.ViewModel.ResponseTitle.Should().Be(title);
        f.ViewModel.ResponseBody.Should().Be(body);
        f.ViewModel.ResponseActions.Should().BeSameAs(actions);
        f.WindowActions.Should().BeEmpty();
        f.TextToSpeech.SpeakCalls.Should().Be(speech);
        f.ViewModel.IsSpeechOutputAvailable.Should().BeTrue();
    }

    [Fact]
    public async Task Ready_startup_leaves_the_conversation_empty_without_starting_capture()
    {
        var f = new Fixture();
        f.Voice.Microphones = [new Kora.Core.Voice.MicrophoneDevice("0", "Headset")];
        f.Voice.DefaultMicrophoneId = "0";
        await f.ViewModel.InitializeAsync();
        f.ViewModel.ResponseTitle.Should().BeEmpty();
        f.ViewModel.ResponseBody.Should().BeEmpty();
        f.ViewModel.ResponseActions.Should().BeEmpty();
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
        f.WindowActions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("missing-scope")]
    [InlineData("system")]
    [InlineData("voice")]
    [InlineData("invocation")]
    public async Task Settings_feedback_requires_a_genuine_original_local_request(string source)
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review voice", "settings.speech-audio.output.voice");

        if (string.Equals(source, "missing-scope", StringComparison.Ordinal))
        {
            await f.ViewModel.ExecuteSettingsFeedbackActionAsync(action, static () => true, TestContext.Current.CancellationToken);
        }
        else
        {
            var origin = string.Equals(source, "system", StringComparison.Ordinal) ? RequestOrigin.HostSystem
                : string.Equals(source, "voice", StringComparison.Ordinal) ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
            var root = HostRequest.Create(origin);
            var request = string.Equals(source, "invocation", StringComparison.Ordinal)
                ? new HostRequest(root.RequestId, root.SessionId, root.TaskId, origin, new(Guid.NewGuid()))
                : root;
            using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
            await f.ViewModel.ExecuteSettingsFeedbackActionAsync(action, static () => true, TestContext.Current.CancellationToken);
        }

        presenter.Filters.Should().BeEmpty();
        f.ViewModel.Transcript.Should().StartWith("Settings were not opened.");
        f.Voice.StartCalls.Should().Be(0);
        f.Preferences.LoadSelection().Should().BeNull();
    }

    [Theory]
    [InlineData("source")]
    [InlineData("token")]
    [InlineData("lifetime")]
    [InlineData("locked")]
    [InlineData("owner")]
    [InlineData("owner-revision")]
    [InlineData("owner-binding")]
    [InlineData("presenter-rebind")]
    [InlineData("name")]
    [InlineData("call")]
    [InlineData("decision")]
    public async Task Settings_feedback_rechecks_source_and_host_before_native_disclosure(string loss)
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        var sourceCurrent = true;
        long ownerRevision = 1;
        f.ViewModel.BindCallOwnershipGate(static () => true, () => ownerRevision);
        using var cancellation = new CancellationTokenSource();
        string? transcriptAfterChange = null;
        f.Dispatcher.BeforeInvokeAsync = async () =>
        {
            switch (loss)
            {
                case "source": sourceCurrent = false; break;
                case "token": cancellation.Cancel(); break;
                case "lifetime": presenter.Live = false; break;
                case "locked": f.Session.IsUnlocked = false; break;
                case "owner": f.ViewModel.BindCallOwnershipGate(static () => false); break;
                case "owner-revision": ownerRevision++; break;
                case "owner-binding": f.ViewModel.BindCallOwnershipGate(static () => true, () => ownerRevision); break;
                case "presenter-rebind":
                    f.ViewModel.BindSettingsSectionNavigation(null);
                    f.ViewModel.BindSettingsSectionNavigation(presenter);
                    break;
                case "name":
                    f.ViewModel.AssistantNameInput = "Nova";
                    await f.ViewModel.ApplyAssistantNameCommand.ExecuteAsync();
                    break;
                case "call":
                    await f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi,
                        f.ViewModel.CallPolicyRevision, TestContext.Current.CancellationToken);
                    break;
                case "decision": f.ViewModel.BindResponseReadDecisionGate(static () => false); break;
            }
            transcriptAfterChange = f.ViewModel.Transcript;
        };
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review voice", "settings.speech-audio.output.voice");

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => f.ViewModel.ExecuteSettingsFeedbackActionAsync(action, () => sourceCurrent, cancellation.Token));

        presenter.Filters.Should().BeEmpty();
        if (loss is "source" or "token" or "locked" or "owner" or "name" or "call" or "decision")
        { f.ViewModel.Transcript.Should().Be(transcriptAfterChange, "retired feedback must not replace the current transcript"); }
        else
        { f.ViewModel.Transcript.Should().StartWith("The requested Settings section could not be confirmed."); }
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Settings_feedback_does_not_report_success_when_the_native_window_closes_during_navigation()
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake();
        presenter.AfterNavigate = () => presenter.Live = false;
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review voice", "settings.speech-audio.output.voice");

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => f.ViewModel.ExecuteSettingsFeedbackActionAsync(action, static () => true));

        presenter.Filters.Should().Equal(action.SettingsPath!);
        f.ViewModel.Transcript.Should().StartWith("The requested Settings section could not be confirmed.");
        f.ViewModel.HasVoiceConsent.Should().BeFalse();
    }

    [Fact]
    public async Task Settings_feedback_preserves_the_original_request_and_only_navigates()
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review voice", "settings.speech-audio.output.voice");
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var title = f.ViewModel.ResponseTitle;
        var body = f.ViewModel.ResponseBody;

        await f.ViewModel.ExecuteSettingsFeedbackActionAsync(action, static () => true, TestContext.Current.CancellationToken);

        presenter.Filters.Should().Equal(action.SettingsPath!);
        presenter.Requests.Should().Equal(request.RequestId);
        f.ViewModel.ResponseTitle.Should().Be(title);
        f.ViewModel.ResponseBody.Should().Be(body);
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
        f.ViewModel.HasVoiceConsent.Should().BeFalse();
    }

    [Theory]
    [InlineData("rename")]
    [InlineData("replace")]
    [InlineData("hide")]
    public async Task A_retired_response_link_cannot_open_settings(string retirement)
    {
        var f = new Fixture();
        f.VoiceConsent.Consent = null;
        f.Voice.Microphones = [new Kora.Core.Voice.MicrophoneDevice("0", "Headset")];
        f.Voice.DefaultMicrophoneId = "0";
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.DependencyStartupCheck.WaitAsync(TestContext.Current.CancellationToken);
        var action = f.ViewModel.ResponseActions.Single(item => item.Kind == ResponseActionKind.OpenSettings);
        var frame = f.ViewModel.ResponseFeedback!;
        frame.Actions.Single(item => item.Kind == ResponseActionKind.OpenSettings).Should().BeSameAs(action);
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        if (string.Equals(retirement, "rename", StringComparison.Ordinal))
        {
            f.NamePreferences.Name = "Nova";
            await f.ViewModel.DetectMicrophonesAsync();
            f.ViewModel.ResponseActions.Single(item => item.Kind == ResponseActionKind.OpenSettings).Should().BeSameAs(action);
        }
        else if (string.Equals(retirement, "replace", StringComparison.Ordinal)) { await f.RunAsync("stop speaking"); }
        else { f.ViewModel.HideApplication(); }

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => f.ViewModel.ExecuteResponseActionAsync(action));
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => frame.ExecuteAsync(f.ViewModel, action));

        presenter.Filters.Should().BeEmpty();
        f.ViewModel.HasVoiceConsent.Should().BeFalse();
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task PowerShell_feedback_only_navigates_for_its_exact_current_action()
    {
        var f = new Fixture();
        f.Probe.Status = new(f.PowerShell.TaskId, f.PowerShell.TaskName,
            Kora.Core.Dependencies.DependencyReadiness.Missing, "PowerShell is not installed.");
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.DependencyStartupCheck.WaitAsync(TestContext.Current.CancellationToken);
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        var action = f.ViewModel.PowerShellSetupAction!;
        action.Should().NotBeNull();
        var copy = new ResponseAction(action.Kind, action.Label, action.SettingsPath);

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => f.ViewModel.ExecutePowerShellSetupActionAsync(copy));
        presenter.Filters.Should().BeEmpty();
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => f.ViewModel.ExecutePowerShellSetupActionAsync(action));

        presenter.Filters.Should().Equal("settings.readiness");
        f.ViewModel.IsPowerShellSetupActive.Should().BeFalse();
        f.PowerShell.InstallCalls.Should().Be(0);
        f.Audit.Events.Should().NotContain(entry => entry.ActionId == "powershell.install");

        await f.ViewModel.DetectMicrophonesAsync();
        var current = f.ViewModel.PowerShellSetupAction!;
        current.Should().NotBeSameAs(action);
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => f.ViewModel.ExecutePowerShellSetupActionAsync(action));
        presenter.Filters.Should().Equal("settings.readiness");
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => f.ViewModel.ExecutePowerShellSetupActionAsync(current));
        presenter.Filters.Should().Equal("settings.readiness", "settings.readiness");
        f.PowerShell.InstallCalls.Should().Be(0);
    }

    [Fact]
    public async Task Greeting_uses_the_current_assistant_name_without_changing_listening_permission()
    {
        var f = new Fixture();
        f.NamePreferences.Name = "Nova";
        f.UserName.AddressName = null;
        f.VoiceConsent.Consent = null;

        await f.ViewModel.InitializeAsync();

        f.ViewModel.ResponseTitle.Should().Be("Hi, I'm Nova.");
        f.ViewModel.ResponseActions.Single(item => item.Kind == ResponseActionKind.OpenSettings).SettingsPath.Should()
            .Be("settings.speech-audio.input.listening-permission");
        f.ViewModel.HasVoiceConsent.Should().BeFalse();
        f.ViewModel.IsVoiceEnabled.Should().BeFalse();
        f.ViewModel.IsListening.Should().BeFalse();
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("current")]
    [InlineData("granted")]
    [InlineData("changed")]
    [InlineData("replaced")]
    [InlineData("copy")]
    [InlineData("foreign")]
    [InlineData("native")]
    [InlineData("retired-after-read")]
    [InlineData("owner")]
    [InlineData("rebind")]
    [InlineData("locked")]
    [InlineData("voice")]
    [InlineData("system")]
    [InlineData("invocation")]
    [InlineData("cancelled")]
    [InlineData("cancelled-while-reading")]
    [InlineData("read-failure")]
    [InlineData("save-failure")]
    public async Task Only_the_current_native_greeting_can_decline_initial_listening_once(string scenario)
    {
        var f = new Fixture();
        var main = f.ViewModel;
        f.VoiceConsent.Consent = null;
        await main.InitializeAsync();
        var frame = main.ResponseFeedback!;
        var decline = frame.Actions.Single(action => action.Kind == ResponseActionKind.ContinueWithoutVoice);
        var writes = 0;
        f.VoiceConsent.BeforeSave = _ => writes++;
        if (scenario is "granted") { await main.SetVoiceConsentAsync(true); }
        if (scenario is "changed") { f.VoiceConsent.Consent = true; }
        if (scenario is "replaced") { main.ReportHostInteractionFailure("Replaced"); }
        if (scenario is "copy") { decline = decline with { }; }
        if (scenario is "foreign") { frame = SettingsFeedbackActions.FirstLaunch(static () => true); decline = frame.Actions[0]; }
        if (scenario is "owner" or "rebind") { main.BindVoiceOwnershipGate(() => scenario is not "owner"); }
        if (scenario is "locked") { f.Session.IsUnlocked = false; }
        if (scenario is "read-failure") { f.VoiceConsent.Failure = new IOException(); }
        using var cancellation = new CancellationTokenSource();
        if (scenario is "cancelled") { await cancellation.CancelAsync(); }
        if (scenario is "cancelled-while-reading")
        {
            f.VoiceConsent.BeforeLoad = () =>
            {
                cancellation.Cancel();
                cancellation.Token.ThrowIfCancellationRequested();
            };
        }
        if (scenario is "save-failure") { f.VoiceConsent.BeforeSave = _ => { writes++; throw new IOException(); }; }
        var origin = scenario switch
        {
            "voice" => RequestOrigin.ActivatedVoice,
            "system" => RequestOrigin.HostSystem,
            _ => RequestOrigin.LocalUi,
        };
        var root = HostRequest.Create(origin);
        var request = scenario is "invocation"
            ? new HostRequest(root.RequestId, root.SessionId, root.TaskId, origin, new(Guid.NewGuid())) : root;
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var observations = 0;
        bool NativeCurrent() => scenario is not "native" && (scenario is not "retired-after-read" || ++observations == 1);
        Task Click() => frame.ExecuteNativeAsync(main, decline, NativeCurrent,
            static () => throw new InvalidOperationException("Declining must not navigate."), cancellation.Token);
        await Click();
        await Click();
        writes.Should().Be(scenario is "current" or "save-failure" or "granted" ? 1 : 0);
        f.VoiceConsent.Consent.Should().Be(scenario is "current" ? false : scenario is "granted" or "changed" ? true : null);
        main.HasVoiceConsent.Should().Be(scenario is "granted");
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
        if (scenario is "read-failure" or "save-failure")
        {
            main.ResponseBody.Should().Contain(scenario is "read-failure" ? "Nothing was saved" : "could not be confirmed");
            main.ResponseActions.Should().ContainSingle().Which.SettingsPath.Should().Be("settings.speech-audio.input.listening-permission");
        }
        if (scenario is "cancelled-while-reading")
        {
            main.ResponseFeedback.Should().BeSameAs(frame);
            main.ResponseBody.Should().NotContain("Nothing was saved").And.NotContain("could not be confirmed");
        }
        if (scenario is "current")
        {
            var restart = new Fixture();
            await using var restarted = restart.ViewModel;
            restart.VoiceConsent.Consent = f.VoiceConsent.Consent;
            await restarted.InitializeAsync();
            restarted.NeedsVoiceConsent.Should().BeFalse();
            restarted.ResponseTitle.Should().BeEmpty();
            restarted.ResponseActions.Should().BeEmpty();
            restart.Voice.StartCalls.Should().Be(0);
        }
        if (scenario is "save-failure")
        {
            await ((Func<Task>)(async () => await main.DisposeAsync())).Should().ThrowAsync<IOException>();
        }
        else { await main.DisposeAsync(); }
    }

    [Fact]
    public async Task Greeting_decline_cannot_be_replayed_through_public_feedback_or_help_navigation()
    {
        var f = new Fixture();
        await using var main = f.ViewModel;
        f.VoiceConsent.Consent = null;
        await main.InitializeAsync();
        var frame = main.ResponseFeedback!;
        var decline = frame.Actions[0];
        FluentActions.Invoking(() => new SettingsFeedbackActions([decline], static () => true)).Should().Throw<ArgumentException>();
        var help = new SettingsFeedbackActions([frame.Actions[1]], static () => true);
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
        {
            await main.ExecuteResponseActionAsync(decline);
            await frame.ExecuteAsync(main, decline);
            await frame.ExecuteAsync(main, decline, static () => true);
            await frame.ExecuteAsync(main, decline, static () => true, static () => { });
            await help.ExecuteNativeAsync(main, decline, static () => true, static () => { }, TestContext.Current.CancellationToken);
        });
        f.VoiceConsent.Consent.Should().BeNull();
        main.NeedsVoiceConsent.Should().BeTrue();
        f.Voice.StartCalls.Should().Be(0);
    }
}
