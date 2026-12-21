using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("current", 1)]
    [InlineData("source", 0)]
    [InlineData("native", 0)]
    [InlineData("copy", 0)]
    [InlineData("voice", 0)]
    [InlineData("closed", 0)]
    [InlineData("replaced", 0)]
    public async Task Diagnostic_links_require_the_exact_current_native_frame_without_granting_other_effects(string loss, int opens)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        var current = true;
        var issue = CreateDiagnosticIssue(() => current);
        var action = ResponseAction.Diagnostics(issue);
        main.ReportHostInteractionFailure("Diagnostics", "The view did not open.", [action], () => issue.IsCurrent);
        var feedback = main.ResponseFeedback!;
        var calls = 0;
        main.DiagnosticsRequested += request =>
        {
            request.Issue.Should().BeSameAs(issue);
            request.IsCurrent.Should().BeTrue();
            calls++;
            return Task.FromResult(true);
        };
        if (loss is "source") { current = false; }
        if (loss is "closed") { f.Session.IsUnlocked = false; }
        if (loss is "replaced") { main.ReportHostInteractionFailure("A different issue.", []); }
        await HostRequestRunner.RunAsync(loss is "voice" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(main, loss is "copy" ? action with { } : action,
                () => loss is not "native", TestContext.Current.CancellationToken));
        calls.Should().Be(opens);
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
    }

    [Fact]
    public async Task Replaced_opening_failure_keeps_original_issue_and_never_retains_its_executable_link()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        var issue = CreateDiagnosticIssue(static () => true);
        var calls = 0;
        main.DiagnosticsRequested += request =>
        {
            request.Issue.Should().BeSameAs(issue);
            calls++;
            main.ReportHostInteractionFailure("Diagnostics", "The view did not open.",
                [ResponseAction.Diagnostics(request.Issue)], () => issue.IsCurrent);
            return Task.FromResult(false);
        };
        main.ReportHostInteractionFailure("Original issue", "Automatic listening was not confirmed.",
            [ResponseAction.Diagnostics(issue)], () => issue.IsCurrent);
        var first = main.ResponseFeedback!;
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => first.ExecuteAsync(main, first.Actions.Single()));
        first.IsCurrent.Should().BeFalse();
        var recovery = main.ResponseFeedback!;
        recovery.IsCurrent.Should().BeTrue();
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => recovery.ExecuteAsync(main, recovery.Actions.Single()));
        calls.Should().Be(2);
        main.SettingsRequested += (_, _) => main.ReportHostInteractionFailure("Diagnostics", "The view did not open.",
            [ResponseAction.Diagnostics(issue)]);
        var reply = await main.RunChatCommandAsync("open settings");
        main.ResponseActions.Should().ContainSingle().Which.Kind.Should().Be(ResponseActionKind.OpenDiagnostics);
        reply.Actions.Should().BeEmpty("volatile diagnostic filter context is not a retained Settings link");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Diagnostics_opening_failure_is_reported_only_while_its_source_is_still_current(bool current)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        var issue = CreateDiagnosticIssue(static () => true);
        main.DiagnosticsRequested += _ =>
        {
            if (!current) { f.Session.IsUnlocked = false; }
            throw new InvalidOperationException("Synthetic diagnostics view failure.");
        };

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => main.ExecuteSettingsFeedbackActionAsync(ResponseAction.Diagnostics(issue), static () => true,
                TestContext.Current.CancellationToken));

        if (current)
        {
            main.ResponseTitle.Should().Be("Diagnostics");
            main.ResponseBody.Should().Contain("Diagnostics could not finish opening.");
        }
        else { main.ResponseTitle.Should().NotBe("Diagnostics"); }
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Diagnostic_links_outside_a_local_request_or_without_navigation_never_open_diagnostics()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        var calls = 0;
        main.DiagnosticsRequested += _ => { calls++; return Task.FromResult(true); };

        await main.ExecuteSettingsFeedbackActionAsync(ResponseAction.Diagnostics(), static () => true,
            TestContext.Current.CancellationToken);
        main.Transcript.Should().Be("Diagnostics did not open. Use the link in the current visible message in the unlocked app.");
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => main.ExecuteSettingsFeedbackActionAsync(new ResponseAction(ResponseActionKind.OpenDiagnostics, "Open diagnostics"),
                static () => true, TestContext.Current.CancellationToken));

        calls.Should().Be(0);
    }

    private static DiagnosticIssueContext CreateDiagnosticIssue(Func<bool> current)
    {
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        var setup = DiagnosticIssueContext.Scope.Capture()!;
        using var child = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        return new(setup, DiagnosticIssueContext.Scope.Capture(), preferChoice: true, current);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Feedback_navigation_hands_off_its_native_source_only_after_dispatch_admission(bool current)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Open Models", "settings.models");
        var feedback = new SettingsFeedbackActions([action], static () => true);
        var handedOff = false;
        var nativeCurrent = true;
        f.Dispatcher.BeforeInvokeAsync = () =>
        {
            handedOff.Should().BeFalse("the source must stay presented through queued dispatch");
            nativeCurrent = current;
            return Task.CompletedTask;
        };
        presenter.AfterNavigate = () => handedOff.Should().BeTrue("handoff precedes synchronous native navigation");

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(main, action, () => nativeCurrent, navigating: () => handedOff = true));

        handedOff.Should().Be(current);
        presenter.Filters.Should().HaveCount(current ? 1 : 0);
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Voluntary_exit_and_handoff_join_complete_native_feedback_before_closing(bool handoff)
    {
        var f = await Fixture.CreateInitializedAsync();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review microphone", "settings.speech-audio.input.device");
        var feedback = new SettingsFeedbackActions([action], static () => true);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cleanupStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cleanupRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var native = HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => f.ViewModel.RunNativeSettingsFeedbackOperationAsync(async () =>
            {
                started.SetResult();
                await release.Task.WaitAsync(TestContext.Current.CancellationToken);
                await feedback.ExecuteAsync(f.ViewModel, action, TestContext.Current.CancellationToken);
                cleanupStarted.SetResult();
                await cleanupRelease.Task.WaitAsync(TestContext.Current.CancellationToken);
            }));
        await started.Task.WaitAsync(TestContext.Current.CancellationToken);
        var handoffPrepared = false;
        var closing = HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
        {
            if (handoff) { handoffPrepared = await f.ViewModel.TryPrepareHandoffAsync(); }
            else { await f.ViewModel.ExitAsync(); }
        });
        var lateStarts = 0;
        Func<Task> late = () => HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => f.ViewModel.RunNativeSettingsFeedbackOperationAsync(() =>
            {
                lateStarts++;
                return Task.CompletedTask;
            }));
        try
        {
            closing.IsCompleted.Should().BeFalse();
            f.WindowActions.Should().NotContain(WindowAction.Close);
            await FluentActions.Awaiting(late).Should().ThrowAsync<InvalidOperationException>();
            release.SetResult();
            await cleanupStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
            closing.IsCompleted.Should().BeFalse("finishing navigation is not joining the whole native boundary");
            presenter.Filters.Should().BeEmpty();
        }
        finally
        {
            release.TrySetResult();
            cleanupRelease.TrySetResult();
            await native.WaitAsync(TestContext.Current.CancellationToken);
            await closing.WaitAsync(TestContext.Current.CancellationToken);
        }
        if (handoff) { handoffPrepared.Should().BeTrue(); f.ViewModel.Dispose(); }
        else { f.WindowActions.Where(value => value == WindowAction.Close).Should().ContainSingle(); }
        await FluentActions.Awaiting(late).Should().ThrowAsync<InvalidOperationException>();
        lateStarts.Should().Be(0);
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Owned_feedback_revalidates_access_after_deferred_dispatch_without_navigation()
    {
        var f = await Fixture.CreateInitializedAsync();
        var transcript = f.ViewModel.Transcript;
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review microphone", "settings.speech-audio.input.device");
        var feedback = new SettingsFeedbackActions([action], static () => true);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Dispatcher.BeforeInvokeAsync = async () =>
        {
            started.SetResult();
            await release.Task.WaitAsync(TestContext.Current.CancellationToken);
        };
        var native = HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => f.ViewModel.RunNativeSettingsFeedbackOperationAsync(
                () => feedback.ExecuteAsync(f.ViewModel, action, TestContext.Current.CancellationToken)));
        await started.Task.WaitAsync(TestContext.Current.CancellationToken);
        f.Session.IsUnlocked = false;
        release.SetResult();
        await native.WaitAsync(TestContext.Current.CancellationToken);

        presenter.Filters.Should().BeEmpty();
        f.ViewModel.Transcript.Should().Be(transcript, "revoked feedback cannot publish a failure into its replacement");
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
    }

    [Fact]
    public async Task Failed_native_feedback_releases_ownership_only_after_its_final_cleanup()
    {
        var f = await Fixture.CreateInitializedAsync();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var native = HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => f.ViewModel.RunNativeSettingsFeedbackOperationAsync(async () =>
            {
                try { throw new IOException("native callback failed"); }
                finally
                {
                    started.SetResult();
                    await release.Task.WaitAsync(TestContext.Current.CancellationToken);
                }
            }));
        await started.Task.WaitAsync(TestContext.Current.CancellationToken);
        var closing = HostRequestRunner.RunAsync(RequestOrigin.LocalUi, f.ViewModel.ExitAsync);
        try
        {
            closing.IsCompleted.Should().BeFalse();
            f.WindowActions.Should().NotContain(WindowAction.Close);
        }
        finally
        {
            release.TrySetResult();
            await FluentActions.Awaiting(() => native).Should().ThrowAsync<IOException>();
            await closing.WaitAsync(TestContext.Current.CancellationToken);
        }
        f.WindowActions.Where(value => value == WindowAction.Close).Should().ContainSingle();
    }

    [Fact]
    public async Task Native_feedback_ownership_rejects_missing_requests_and_disposed_hosts()
    {
        var f = new Fixture();
        var starts = 0;
        Task Operation() { starts++; return Task.CompletedTask; }
        await FluentActions.Awaiting(() => f.ViewModel.RunNativeSettingsFeedbackOperationAsync(null!))
            .Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => f.ViewModel.RunNativeSettingsFeedbackOperationAsync(Operation))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice,
            () => f.ViewModel.RunNativeSettingsFeedbackOperationAsync(Operation)))
            .Should().ThrowAsync<InvalidOperationException>();
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid()));
        using (var activity = HostActivity.BeginRoot(request, Kora.Core.Diagnostics.HostActivityLayer.Application,
            Kora.Core.Diagnostics.HostOperation.Request))
        {
            await FluentActions.Awaiting(() => f.ViewModel.RunNativeSettingsFeedbackOperationAsync(Operation))
                .Should().ThrowAsync<InvalidOperationException>();
        }
        f.ViewModel.Dispose();
        await FluentActions.Awaiting(() => HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => f.ViewModel.RunNativeSettingsFeedbackOperationAsync(Operation)))
            .Should().ThrowAsync<InvalidOperationException>();
        starts.Should().Be(0);
    }

    [Fact]
    public async Task A_new_response_without_recovery_links_cannot_reuse_the_previous_recovery()
    {
        var f = new Fixture();
        await using var main = f.ViewModel;
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review microphone", "settings.speech-audio.input.device");
        main.ReportHostInteractionFailure("Review microphone.", [action]);
        var previous = main.ResponseFeedback!;

        main.ReportHostInteractionFailure("The operation could not finish.", []);
        main.ResponseActions.Should().BeEmpty();
        main.ResponseFeedback.Should().BeNull();
        previous.IsCurrent.Should().BeFalse();
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => previous.ExecuteAsync(main, action));
        presenter.Filters.Should().BeEmpty();
        main.ResponseTitle.Should().Be("The requested operation could not finish.");
        main.ResponseBody.Should().Be("The operation could not finish.");
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public void Copied_chat_reply_links_keep_value_equality_without_ignoring_changed_targets()
    {
        var reply = new ChatCommandResult(true, KoraEntryRetention.Content, KoraEntryOutcome.Information,
            "Setup needs review.", "Review the speaker setting.")
        {
            Actions = [new(ResponseActionKind.OpenSettings, "Review speaker", "settings.speech-audio.output.device")],
        };
        var copied = reply with
        {
            Actions = [new(ResponseActionKind.OpenSettings, "Review speaker", "settings.speech-audio.output.device")],
        };

        copied.Should().Be(reply);
        copied.GetHashCode().Should().Be(reply.GetHashCode());
        (copied with { Actions = [new(ResponseActionKind.OpenSettings, "Review microphone", "settings.speech-audio.input.device")] })
            .Should().NotBe(reply);
        (copied with { Actions = [] }).Should().NotBe(reply);
        (reply with { Actions = [] }).Should().Be(reply with { Actions = [] });
        (reply with { IsCommand = false }).Should().NotBe(reply);
        (reply with { Retention = KoraEntryRetention.Marker }).Should().NotBe(reply);
        (reply with { Outcome = KoraEntryOutcome.Failure }).Should().NotBe(reply);
        (reply with { Title = "A different result." }).Should().NotBe(reply);
        (reply with { Body = "A different recovery." }).Should().NotBe(reply);
        reply.Equals(null).Should().BeFalse();
    }

    [Theory]
    [InlineData("current", 1)]
    [InlineData("source", 0)]
    [InlineData("status", 0)]
    [InlineData("response", 0)]
    public async Task Detail_status_links_preserve_the_reply_and_retire_with_their_exact_source(string loss, int navigations)
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review reading size", "settings.appearance");
        var current = true;
        var original = new SettingsFeedbackActions([action], () => current);
        var title = f.ViewModel.ResponseTitle;
        var body = f.ViewModel.ResponseBody;
        f.ViewModel.ReportWebResultDetailStatus("The reading area cannot open.", original);
        var feedback = f.ViewModel.WebResultDetailStatusFeedback!;
        f.ViewModel.ResponseTitle.Should().Be(title);
        f.ViewModel.ResponseBody.Should().Be(body);
        if (string.Equals(loss, "source", StringComparison.Ordinal)) { current = false; }
        if (string.Equals(loss, "status", StringComparison.Ordinal))
        {
            f.ViewModel.ReportWebResultDetailStatus("Another status.");
            f.ViewModel.WebResultDetailStatusFeedback.Should().BeNull();
        }
        if (string.Equals(loss, "response", StringComparison.Ordinal))
        { f.ViewModel.ReportHostInteractionFailure("Another response."); }

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(f.ViewModel, feedback.Actions.Single(), TestContext.Current.CancellationToken));

        presenter.Filters.Should().HaveCount(navigations);
        f.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task Native_failure_response_preserves_the_original_feedback_source(bool sourceCurrent, int navigations)
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review reading size", "settings.appearance");
        var current = true;
        var original = new SettingsFeedbackActions([action], () => current);
        f.ViewModel.ReportHostInteractionFailure("The reading area cannot open.", "Review reading size.",
            original.Actions, () => original.IsCurrent);
        var response = f.ViewModel.ResponseFeedback!;
        current = sourceCurrent;

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => response.ExecuteAsync(f.ViewModel, response.Actions.Single(), TestContext.Current.CancellationToken));

        presenter.Filters.Should().HaveCount(navigations);
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Published_response_frame_opens_its_exact_recovery_setting_without_enabling_voice()
    {
        var f = new Fixture();
        f.VoiceConsent.Consent = null;
        f.Voice.Microphones = [new("0", "Headset")];
        f.Voice.DefaultMicrophoneId = "0";
        await f.ViewModel.InitializeAsync();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        var feedback = f.ViewModel.ResponseFeedback!;
        var action = feedback.Actions.Single(item => item.Kind == ResponseActionKind.OpenSettings);

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(f.ViewModel, action));

        presenter.Filters.Should().Equal("settings.speech-audio.input.listening-permission");
        f.ViewModel.HasVoiceConsent.Should().BeFalse();
        f.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("active", 1)]
    [InlineData("source", 0)]
    [InlineData("native", 0)]
    [InlineData("copy", 0)]
    [InlineData("empty", 0)]
    public async Task Feedback_frames_require_the_exact_action_and_live_source_and_native_view(string loss, int navigations)
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review microphone", "settings.speech-audio.input.device");
        var supplied = new List<ResponseAction> { action };
        var source = !string.Equals(loss, "source", StringComparison.Ordinal);
        var native = !string.Equals(loss, "native", StringComparison.Ordinal);
        var feedback = new SettingsFeedbackActions(
            string.Equals(loss, "empty", StringComparison.Ordinal) ? [] : supplied, () => source);
        feedback.IsCurrent.Should().Be(source);
        supplied.Clear();
        var requested = string.Equals(loss, "copy", StringComparison.Ordinal)
            ? new ResponseAction(action.Kind, action.Label, action.SettingsPath) : action;

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(f.ViewModel, requested, () => native));

        presenter.Filters.Should().HaveCount(navigations);
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task Feedback_rejects_missing_inputs_and_non_navigation_actions()
    {
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review Readiness", "settings.readiness");
        var feedback = new SettingsFeedbackActions([action], static () => true);
        var f = new Fixture();
        FluentActions.Invoking(() => new ResponseAction(ResponseActionKind.OpenSettings, "Review", "https://example.test"))
            .Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new ResponseAction(ResponseActionKind.OpenVoiceSettings, "Review", "settings.readiness"))
            .Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new SettingsFeedbackActions(null!, static () => true)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new SettingsFeedbackActions([action], null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new SettingsFeedbackActions([null!], static () => true)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new SettingsFeedbackActions(
            [new(ResponseActionKind.OpenVoiceSettings, "Review voice")], static () => true)).Should().Throw<ArgumentException>();
        await FluentActions.Awaiting(() => feedback.ExecuteAsync(null!, action, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => feedback.ExecuteAsync(f.ViewModel, null!, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => feedback.ExecuteAsync(f.ViewModel, action, null!, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task Transcript_links_preserve_the_reply_and_retire_when_feedback_changes()
    {
        var f = new Fixture();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        var title = f.ViewModel.ResponseTitle;
        var body = f.ViewModel.ResponseBody;
        var inChat = f.ViewModel.IsResponseInChat;
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review Readiness", "settings.readiness");
        f.ViewModel.ReportTranscriptFeedback("Review PowerShell setup.", [action]);
        var feedback = f.ViewModel.TranscriptFeedback!;

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(f.ViewModel, action));

        presenter.Filters.Should().Equal("settings.readiness");
        f.ViewModel.ResponseTitle.Should().Be(title);
        f.ViewModel.ResponseBody.Should().Be(body);
        f.ViewModel.IsResponseInChat.Should().Be(inChat);
        f.ViewModel.TranscriptFeedback.Should().BeNull();
        f.ViewModel.ReportTranscriptFeedback("Another status.", []);
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(f.ViewModel, action));
        presenter.Filters.Should().ContainSingle();
        FluentActions.Invoking(() => f.ViewModel.ReportTranscriptFeedback(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task PowerShell_link_requires_the_original_native_status_view()
    {
        var f = new Fixture();
        f.Probe.Status = new(f.PowerShell.TaskId, f.PowerShell.TaskName,
            Kora.Core.Dependencies.DependencyReadiness.Missing, "PowerShell is not installed.");
        await f.ViewModel.InitializeAsync();
        var presenter = new SettingsNavigationFake();
        f.ViewModel.BindSettingsSectionNavigation(presenter);
        var action = f.ViewModel.PowerShellSetupAction!;

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => f.ViewModel.ExecutePowerShellSetupActionAsync(action, static () => false));
        presenter.Filters.Should().BeEmpty();
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => f.ViewModel.ExecutePowerShellSetupActionAsync(action, static () => true));
        presenter.Filters.Should().Equal("settings.readiness");
        f.PowerShell.InstallCalls.Should().Be(0);
    }

    [Fact]
    public void Native_feedback_errors_keep_exception_details_out_of_user_text()
    {
        var f = new Fixture();
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review Readiness", "settings.readiness");
        f.ViewModel.ReportHostInteractionFailure(new IOException("exception-only-detail"),
            "Setup needs review.", "Review setup in Readiness.", [action]);
        f.ViewModel.ResponseBody.Should().Be("Review setup in Readiness.");
        f.ViewModel.ResponseActions.Should().Equal(action);
        var title = f.ViewModel.ResponseTitle;
        var body = f.ViewModel.ResponseBody;
        f.ViewModel.ReportSettingsFeedbackFailure(new IOException("exception-only-detail"));
        f.ViewModel.Transcript.Should().Contain("could not be confirmed").And.NotContain("exception-only-detail");
        f.ViewModel.ResponseTitle.Should().Be(title);
        f.ViewModel.ResponseBody.Should().Be(body);
        FluentActions.Invoking(() => f.ViewModel.ReportHostInteractionFailure(null!, "title", "detail")).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => f.ViewModel.ReportSettingsFeedbackFailure(null!)).Should().Throw<ArgumentNullException>();
    }
}
