using AwesomeAssertions;

using System.Reflection;

using Kora.Application.Dependencies;
using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Voice;
using Kora.Testing;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task WakeWordOnCannotClearAManualStopThatArrivedDuringVerification()
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        var model = wake.Fixture.ViewModel;
        wake.Fixture.VoiceConsent.Consent = true;
        model.BindVoiceOwnershipGate(static () => true);
        await model.InitializeAsync();
        BindWakeWordSettings(model);
        wake.Runtime.VerificationGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var originalProfile = configuration.Get();
        var turningOn = model.TurnWakeWordOnCommand.ExecuteAsync();
        try
        {
            await wake.Runtime.VerificationStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            await model.DisableListeningFromTrayAsync();
            wake.Runtime.VerificationGate.SetResult();
            await turningOn;

            model.IsVoiceEnabled.Should().BeFalse();
            wake.Stage.OpenCount.Should().Be(0);
            wake.Fixture.Voice.StartCalls.Should().Be(0);
            configuration.Get().Revision.Should().Be(originalProfile.Revision);
            configuration.Get().Desired.Should().Be(originalProfile.Desired);
            wake.Fixture.InputPreferences.Value.Should().BeNull();
            model.IsWakeWordOn.Should().BeFalse();
            model.ResponseTitle.Should().NotBe("Automatic listening started.");
            await model.DetectMicrophonesAsync();
            model.IsVoiceEnabled.Should().BeFalse("metadata refresh cannot release the manual stop");
            await model.SetVoiceConsentAsync(true);
            model.IsVoiceEnabled.Should().BeFalse("the stop is still held; permission is not a new explicit listening recovery");
        }
        finally
        {
            wake.Runtime.VerificationGate.TrySetResult();
            try { await turningOn; }
            finally { model.Dispose(); }
        }
    }

    [Fact]
    public async Task WakeWordOnCommitsItsOwnProfileOnceAndStartsOnlyWithItsOriginalPermission()
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        var model = wake.Fixture.ViewModel;
        wake.Fixture.VoiceConsent.Consent = true;
        model.BindVoiceOwnershipGate(static () => true);
        await model.InitializeAsync();
        BindWakeWordSettings(model);
        var originalRevision = configuration.Get().Revision;
        try
        {
            await model.TurnWakeWordOnCommand.ExecuteAsync();
            configuration.Get().Revision.Should().Be(originalRevision + 1);
            configuration.Get().Desired.Should().Be(SpeechInputProfileCatalogue.NativeWakeSelection);
            wake.Stage.OpenCount.Should().Be(1);
            model.ListeningStatus.Should().Be("Wake listening - local name detection only");
            model.IsPushToTalkVisible.Should().BeFalse();
        }
        finally { model.Dispose(); }
    }

    [Theory]
    [InlineData("current", SecurityAuditOutcome.Succeeded)]
    [InlineData("review-failed", SecurityAuditOutcome.Failed)]
    [InlineData("settings-closed", SecurityAuditOutcome.Cancelled)]
    public async Task Wake_on_confirms_only_the_current_review_on_the_UI_dispatcher(string scenario, SecurityAuditOutcome outcome)
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await using var model = wake.Fixture.ViewModel;
        wake.Fixture.VoiceConsent.Consent = true;
        model.BindVoiceOwnershipGate(static () => true);
        await model.InitializeAsync();
        BindWakeWordSettings(model);
        const string action = "configuration.speech-input-profile";
        var dispatched = new AsyncLocal<bool>();
        wake.Fixture.Audit.BeforeWrite = entry =>
        {
            if (entry is { ActionId: action, Outcome: SecurityAuditOutcome.Requested })
            {
                wake.Fixture.Dispatcher.BeforeInvoke = () => dispatched.Value = true;
            }
        };
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is not nameof(model.HasSpeechInputReview) || !model.HasSpeechInputReview) { return; }
            if (!dispatched.Value) { throw new InvalidOperationException("A desktop subscriber requires UI access."); }
            if (scenario is "review-failed") { throw new InvalidOperationException("Fixture presentation failure."); }
            if (scenario is "settings-closed") { model.BindSpeechInputNativeLifetime(static () => false); }
        };

        await model.TurnWakeWordOnCommand.ExecuteAsync();

        var events = wake.Fixture.Audit.Events.Where(entry => entry.ActionId is action).ToArray();
        events.Select(entry => entry.Outcome).Should().Equal(SecurityAuditOutcome.Requested, outcome);
        events[1].CorrelationId.Should().Be(events[0].CorrelationId);
        model.HasSpeechInputReview.Should().BeFalse();
        if (outcome == SecurityAuditOutcome.Succeeded)
        {
            configuration.Get().Effective!.Selection.Should().Be(SpeechInputProfileCatalogue.NativeWakeSelection);
            model.IsWakeWordOn.Should().BeTrue();
            wake.Stage.OpenCount.Should().Be(1);
            return;
        }
        events[1].ReasonCode.Should().Be(scenario is "review-failed" ? "profile-review-unconfirmed" : "profile-selection-cancelled");
        model.WakeWordStatus.Should().Contain("wasn't saved").And.Contain("Listen for \"Kora\"").And.NotContain("Fixture");
        model.IsWakeWordOn.Should().BeFalse();
        wake.Fixture.InputPreferences.Value.Should().BeNull();
        wake.Stage.OpenCount.Should().Be(0);
    }

    [Fact]
    public async Task WakeWordDownloadsMissingDataOnceThenSwitchesOnAndOffAndRemovesData()
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await wake.Fixture.ViewModel.InitializeAsync();
        var model = wake.Fixture.ViewModel;
        model.CanChangeWakeWord.Should().BeFalse("Settings must be open to change the wake word");
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        wake.Data.Store.Inspections.Should().Be(0);
        BindWakeWordSettings(model);
        model.IsWakeWordAvailable.Should().BeTrue();
        model.WakeWordDescription.Should().Contain("Say \"Kora\"").And.Contain("about 1 MB");
        model.WakeWordStatus.Should().StartWith("Off.");
        model.CanRemoveWakeWordData.Should().BeTrue();

        await model.TurnWakeWordOnCommand.ExecuteAsync();

        wake.Data.Store.Prepares.Should().Be(1);
        model.IsWakeWordOn.Should().BeTrue();
        model.HasWakeWordFailure.Should().BeFalse();
        model.WakeWordStatus.Should().Contain("Allow listening on this device");
        model.CanRemoveWakeWordData.Should().BeFalse("data in use is never removed");
        await model.RemoveWakeWordDataCommand.ExecuteAsync();
        wake.Data.Store.Removals.Should().Be(0);
        configuration.Get().Effective!.Selection.Should().Be(SpeechInputProfileCatalogue.NativeWakeSelection);

        await model.TurnWakeWordOffCommand.ExecuteAsync();
        model.IsWakeWordOn.Should().BeFalse();
        configuration.Get().Effective!.Selection.Should().Be(SpeechInputSelection.Default);
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        wake.Data.Store.Prepares.Should().Be(1, "verified data is not downloaded again");
        model.IsWakeWordOn.Should().BeTrue();
        await model.TurnWakeWordOffCommand.ExecuteAsync();

        wake.Data.Store.State = new(true, true, SpeechComponentOwnership.Managed, "verified")
        { ExactBytes = 72, Inventory = "Exact fixture inventory." };
        await model.RemoveWakeWordDataCommand.ExecuteAsync();
        wake.Data.Store.Removals.Should().Be(1);
        model.WakeWordStatus.Should().Be("Downloaded speech data removed.");
        model.HasWakeWordFailure.Should().BeFalse();
        wake.Fixture.Voice.StartCalls.Should().Be(0, "changing the wake word never opens the microphone");
        model.Dispose();
    }

    [Fact]
    public async Task WakeWordReportsDownloadSwitchAndRemovalFailuresWithoutTurningOn()
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await wake.Fixture.ViewModel.InitializeAsync();
        var model = wake.Fixture.ViewModel;
        BindWakeWordSettings(model);
        bool? changeableDuringDownload = null;
        wake.Data.Store.BeforeWrite = () => changeableDuringDownload = model.CanChangeWakeWord;
        wake.Data.Store.WriteFailure = new IOException("Fixture download failure.");

        await model.TurnWakeWordOnCommand.ExecuteAsync();

        changeableDuringDownload.Should().BeFalse();
        model.IsWakeWordOn.Should().BeFalse();
        model.HasWakeWordFailure.Should().BeTrue();
        model.WakeWordStatus.Should().Contain("couldn't finish preparing the speech data").And.NotContain("download");

        wake.Data.Store.WriteFailure = null;
        wake.Data.Store.InspectionFailure = new IOException("Fixture inspection failure.");
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        wake.Data.Store.Prepares.Should().Be(0, "unreadable data is neither assumed ready nor downloaded over");
        model.IsWakeWordOn.Should().BeFalse();
        model.WakeWordStatus.Should().Contain("couldn't check the speech data");
        wake.Data.Store.InspectionFailure = null;
        wake.Fixture.InputPreferences.WriteFailure = new IOException("Fixture preference failure.");
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        wake.Data.Store.Prepares.Should().Be(1);
        model.IsWakeWordOn.Should().BeFalse();
        model.HasWakeWordFailure.Should().BeTrue();
        model.WakeWordStatus.Should().StartWith("Speech data passed its checks, but Kora couldn't confirm automatic listening.")
            .And.NotContain("download").And.Contain("diagnostic records aren't available");

        wake.Data.Store.State = new(false, false, SpeechComponentOwnership.Missing, "missing");
        await model.RemoveWakeWordDataCommand.ExecuteAsync();
        model.HasWakeWordFailure.Should().BeTrue();
        model.WakeWordStatus.Should().Be("Speech data removal couldn't be confirmed. Check wake-word status in Settings > Speech & audio before changing it again.");
        model.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Wake_failure_diagnostics_capture_both_exact_requests_and_retire_on_a_new_operation(bool retire)
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await using var model = wake.Fixture.ViewModel;
        await model.InitializeAsync();
        BindWakeWordSettings(model);
        Kora.Application.Presentation.DiagnosticIssueContext? issue = null;
        model.DiagnosticsRequested += request =>
        {
            request.IsCurrent.Should().BeTrue();
            issue = request.Issue;
            return Task.FromResult(true);
        };
        wake.Fixture.InputPreferences.WriteFailure = new IOException("Fixture saved choice failure.");
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        model.WakeWordStatus.Should().Contain("Speech data passed its checks").And.NotContain("download");
        model.CanViewWakeWordDiagnostics.Should().BeTrue();
        var prepares = wake.Data.Store.Prepares;
        await model.ViewWakeWordDiagnosticsCommand.ExecuteAsync();
        issue.Should().NotBeNull();
        issue!.SetupQuery.Source.Should().Be(Kora.Core.Diagnostics.EvidenceSource.Log);
        issue.ChoiceQuery.Should().NotBeNull();
        issue.ChoiceQuery!.Source.Should().Be(Kora.Core.Diagnostics.EvidenceSource.Audit);
        issue.ChoiceQuery.ActionId.Should().Be("configuration.speech-input-profile");
        issue.ChoiceQuery.RequestId.Should().NotBe(issue.SetupQuery.RequestId);
        issue.ChoiceQuery.TraceId.Should().NotBe(issue.SetupQuery.TraceId);
        issue.PreferChoice.Should().BeTrue();
        if (retire) { await model.TurnWakeWordOnCommand.ExecuteAsync(); }
        issue.IsCurrent.Should().Be(!retire);
        wake.Data.Store.Prepares.Should().Be(prepares);
        wake.Fixture.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Preparation_failure_has_only_its_original_scope_and_no_false_ready_or_choice_claim()
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await using var model = wake.Fixture.ViewModel;
        await model.InitializeAsync();
        BindWakeWordSettings(model);
        Kora.Application.Presentation.DiagnosticIssueContext? issue = null;
        model.DiagnosticsRequested += request => { issue = request.Issue; return Task.FromResult(true); };
        wake.Data.Store.WriteFailure = new IOException("Fixture preparation failure.");
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        await model.ViewWakeWordDiagnosticsCommand.ExecuteAsync();
        issue.Should().NotBeNull();
        issue!.ChoiceQuery.Should().BeNull();
        issue.PreferChoice.Should().BeFalse();
        model.WakeWordStatus.Should().Contain("couldn't finish preparing").And.NotContain("passed its checks");
        model.IsWakeWordOn.Should().BeFalse();
        wake.Fixture.InputPreferences.Value.Should().BeNull();
        wake.Fixture.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("current", 1)]
    [InlineData("replacement", 0)]
    [InlineData("native", 0)]
    [InlineData("voice", 0)]
    [InlineData("privacy", 0)]
    public async Task Wake_failure_inline_link_reads_only_its_current_issue_without_retrying_setup(string loss, int reads)
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await using var model = wake.Fixture.ViewModel;
        await model.InitializeAsync();
        BindWakeWordSettings(model);
        DiagnosticIssueContext? opened = null;
        var calls = 0;
        model.DiagnosticsRequested += request =>
        {
            request.IsCurrent.Should().BeTrue();
            opened = request.Issue;
            calls++;
            return Task.FromResult(true);
        };
        wake.Fixture.InputPreferences.WriteFailure = new IOException("Fixture preference failure.");
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        var inspections = wake.Data.Store.Inspections;
        var prepares = wake.Data.Store.Prepares;
        var feedback = model.WakeWordStatusFeedback!;
        feedback.Should().NotBeNull();
        model.BindSpeechComponentNativeLifetime(static () => true);
        model.WakeWordStatusFeedback.Should().BeSameAs(feedback,
            "an unchanged issue frame must survive Settings lifetime notifications during admitted native navigation");
        var action = feedback.Actions.Should().ContainSingle().Which;
        action.Kind.Should().Be(Kora.Application.ViewModels.ResponseActionKind.OpenDiagnostics);
        action.Label.Should().Be("Open diagnostics");
        action.DiagnosticIssue.Should().NotBeNull();
        model.WakeWordStatus.Should().Contain("Speech data passed its checks").And.NotContain("actions menu");
        wake.Data.Store.Inspections.Should().Be(inspections, "reading feedback is inert");
        wake.Data.Store.Prepares.Should().Be(prepares);
        if (loss is "replacement") { await model.TurnWakeWordOnCommand.ExecuteAsync(); }
        if (loss is "privacy") { wake.Fixture.Session.IsUnlocked = false; }
        inspections = wake.Data.Store.Inspections;
        prepares = wake.Data.Store.Prepares;
        await HostRequestRunner.RunAsync(loss is "voice" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(model, action, () => loss is not "native"));
        calls.Should().Be(reads);
        if (reads > 0) { opened.Should().BeSameAs(action.DiagnosticIssue); }
        wake.Data.Store.Inspections.Should().Be(inspections);
        wake.Data.Store.Prepares.Should().Be(prepares);
        model.IsWakeWordOn.Should().BeFalse();
        wake.Fixture.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task WakeWordStartupCheckVerifiesColdSavedIntentBeforeOpeningAndRetainsIntentAfterFailure()
    {
        var wake = CreateWakeWordFixture(SpeechInputProfileCatalogue.NativeWakeSelection);
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        var model = wake.Fixture.ViewModel;
        wake.Fixture.VoiceConsent.Consent = true;
        wake.Runtime.VerificationGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        model.BindVoiceOwnershipGate(static () => true);
        configuration.Get().Effective.Should().BeNull("saved intent is not current-host verification");
        model.IsWakeWordOn.Should().BeTrue();
        model.IsWakeWordAvailable.Should().BeTrue("the setup offer must not require capture verification");
        var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (string.Equals(args.PropertyName, nameof(model.IsBusy), StringComparison.Ordinal) && !model.IsBusy) { refreshed.TrySetResult(); }
        }
        model.PropertyChanged += Changed;
        model.StartWakeWordStartupCheck();
        var initialization = model.InitializeAsync();
        try
        {
            await Task.WhenAll(refreshed.Task, wake.Runtime.VerificationStarted.Task)
                .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            initialization.IsCompleted.Should().BeFalse();
            wake.Stage.OpenCount.Should().Be(0);
            wake.Data.Store.Prepares.Should().Be(0);
            model.WakeWordStatus.Should().Be("Checking speech data...");
            wake.Runtime.VerificationGate.SetResult();
            await initialization;
            wake.Stage.OpenCount.Should().Be(1, "verified startup has an available fake microphone");
            var capture = await wake.Stage.NextAsync()
                .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            capture.Binding.Profile.Selection.Should().Be(SpeechInputProfileCatalogue.NativeWakeSelection);
            model.ListeningStatus.Should().Be("Wake listening - local name detection only");
            model.IsPushToTalkVisible.Should().BeFalse();
            model.StartWakeWordStartupCheck();
            await model.WakeWordStartupCheck;
            wake.Data.RuntimeAdapter.Checks.Should().Be(1, "startup verification has one owned operation");
            wake.Data.Store.Prepares.Should().Be(0);
        }
        finally
        {
            wake.Runtime.VerificationGate.TrySetResult();
            try { await initialization; }
            finally
            {
                model.PropertyChanged -= Changed;
                model.Dispose();
            }
        }

        var failed = CreateWakeWordFixture(SpeechInputProfileCatalogue.NativeWakeSelection);
        await using var failedConfiguration = failed.Fixture.InputConfiguration!;
        await using var failedVoice = failed.Voice();
        failed.Fixture.VoiceConsent.Consent = true;
        failed.Fixture.ViewModel.BindVoiceOwnershipGate(static () => true);
        failed.Data.RuntimeAdapter.Functional = SpeechComponentFunctionalEvidence.NotChecked;
        await failed.Fixture.ViewModel.InitializeAsync();
        failed.Fixture.ViewModel.IsWakeWordOn.Should().BeTrue("failure retains saved intent, not capture authority");
        failed.Fixture.ViewModel.HasWakeWordFailure.Should().BeTrue();
        failed.Fixture.ViewModel.WakeWordStatus.Should().Be(failed.Fixture.ViewModel.WakeWordStartupFailure);
        failed.Stage.OpenCount.Should().Be(0);
        failed.Data.Store.Prepares.Should().Be(0);
        failed.Fixture.InputPreferences.Value.Should().Be(SpeechInputProfileCatalogue.NativeWakeSelection);
        failed.Fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("consent")]
    [InlineData("ownership")]
    [InlineData("name")]
    [InlineData("off")]
    public async Task WakeWordStartupVerificationCannotRenewChangedInputAuthority(string change)
    {
        var wake = CreateWakeWordFixture(SpeechInputProfileCatalogue.NativeWakeSelection);
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        var model = wake.Fixture.ViewModel;
        wake.Fixture.VoiceConsent.Consent = true;
        model.BindVoiceOwnershipGate(static () => true);
        BindWakeWordSettings(model);
        wake.Runtime.VerificationGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (string.Equals(args.PropertyName, nameof(model.IsBusy), StringComparison.Ordinal) && !model.IsBusy) { refreshed.TrySetResult(); }
        }
        model.PropertyChanged += Changed;
        var initialization = model.InitializeAsync();
        try
        {
            await Task.WhenAll(refreshed.Task, wake.Runtime.VerificationStarted.Task)
                .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            switch (change)
            {
                case "consent": await model.SetVoiceConsentAsync(false); break;
                case "ownership": model.BindVoiceOwnershipGate(static () => false); break;
                case "name": await model.SetAssistantNameAsync("Nova"); break;
                case "off": await model.TurnWakeWordOffCommand.ExecuteAsync(); break;
            }
            wake.Runtime.VerificationGate.SetResult();
            await initialization;
            wake.Stage.OpenCount.Should().Be(0);
            wake.Fixture.Voice.StartCalls.Should().Be(0);
            wake.Data.Store.Prepares.Should().Be(0);
            if (string.Equals(change, "off", StringComparison.Ordinal))
            {
                model.IsWakeWordOn.Should().BeFalse();
                wake.Fixture.InputPreferences.Value.Should().Be(SpeechInputSelection.Default);
            }
            else { wake.Fixture.InputPreferences.Value.Should().Be(SpeechInputProfileCatalogue.NativeWakeSelection); }
        }
        finally
        {
            wake.Runtime.VerificationGate.TrySetResult();
            try { await initialization; }
            finally
            {
                model.PropertyChanged -= Changed;
                model.Dispose();
            }
        }
    }

    [Fact]
    public async Task WakeWordIsUnavailableForOtherNamesAndWithoutSpeechData()
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await wake.Fixture.ViewModel.InitializeAsync();
        var model = wake.Fixture.ViewModel;
        BindWakeWordSettings(model);
        await model.SetAssistantNameAsync("Nova");
        model.IsWakeWordAvailable.Should().BeFalse();
        model.CanChangeWakeWord.Should().BeFalse();
        model.WakeWordStatus.Should().Contain("currently supports only Kora");
        await model.TurnWakeWordOffCommand.ExecuteAsync();
        model.Dispose();

        var plain = new Fixture();
        plain.ViewModel.IsWakeWordAvailable.Should().BeFalse();
        plain.ViewModel.IsWakeWordOn.Should().BeFalse();
        plain.ViewModel.CanRemoveWakeWordData.Should().BeFalse();
        plain.ViewModel.WakeWordDescription.Should().Contain("not offered by this Kora installation");
        plain.ViewModel.WakeWordStatus.Should().Contain("does not offer the required automatic-listening setup");
        await plain.ViewModel.RemoveWakeWordDataCommand.ExecuteAsync();
        plain.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("unavailable")]
    [InlineData("locked")]
    [InlineData("hidden")]
    public async Task WakeWordDataRemovalRequiresAnAvailableOpenSettingsHost(string blocker)
    {
        var data = new SpeechComponentSetupFixture();
        data.Store.State = new(true, true, SpeechComponentOwnership.Managed, "verified")
        { ExactBytes = 72, Inventory = "Exact fixture inventory." };
        var fixture = new Fixture(speechComponentSetup: data.Service, enableSpeechInput: true);
        await using var configuration = fixture.InputConfiguration!;
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.BindSpeechInputNativeLifetime(() => true);
        fixture.ViewModel.BindSpeechComponentNativeLifetime(() => blocker is not "hidden");
        if (blocker is "unavailable") { fixture.InputRuntime.InitializeProfile(null); }
        if (blocker is "locked") { fixture.Session.IsUnlocked = false; }
        fixture.ViewModel.IsWakeWordOn.Should().BeFalse();
        fixture.ViewModel.IsWakeWordAvailable.Should().BeFalse("this runtime offers no wake profile");
        fixture.ViewModel.WakeWordStatus.Should().Contain("cannot confirm");
        fixture.ViewModel.CanRemoveWakeWordData.Should().Be(blocker is "unavailable");
        await fixture.ViewModel.RemoveWakeWordDataCommand.ExecuteAsync();
        data.Store.Removals.Should().Be(blocker is "unavailable" ? 1 : 0);
        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("inspect", "couldn't check the speech data")]
    [InlineData("review", "couldn't finish preparing the speech data")]
    [InlineData("reviewed", "couldn't finish preparing the speech data")]
    [InlineData("verify", "couldn't confirm the speech data is ready")]
    [InlineData("select", "Speech data passed its checks")]
    public async Task Wake_on_reports_the_stage_that_lost_its_original_request(string loss, string expected)
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await using var model = wake.Fixture.ViewModel;
        await model.InitializeAsync();
        BindWakeWordSettings(model);
        var active = typeof(MainViewModel).GetField("speechInputActive", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var recovery = typeof(MainViewModel).GetField("voiceRecoveryRevision", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var inspections = 0;
        wake.Data.Store.AfterInspect = () =>
        {
            inspections++;
            if (loss is "inspect" && inspections == 1 || loss is "review" && inspections == 2)
            { model.BindSpeechComponentNativeLifetime(static () => true); }
            if (loss is "reviewed" && inspections == 2) { recovery.SetValue(model, (long)recovery.GetValue(model)! + 1); }
        };
        if (loss is "verify")
        {
            wake.Data.Store.State = new(true, true, SpeechComponentOwnership.Managed, "verified")
            { ExactBytes = 72, Inventory = "Exact fixture inventory." };
            wake.Data.RuntimeAdapter.Functional = SpeechComponentFunctionalEvidence.NotChecked;
        }
        if (loss is "select") { wake.Data.Store.AfterWrite = () => active.SetValue(model, true); }

        await model.TurnWakeWordOnCommand.ExecuteAsync();

        active.SetValue(model, false);
        model.HasWakeWordFailure.Should().BeTrue();
        model.WakeWordStatus.Should().Contain(expected);
        model.IsWakeWordOn.Should().BeFalse();
        wake.Fixture.InputPreferences.Value.Should().BeNull();
        wake.Fixture.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Wake_on_retired_by_turning_off_during_its_check_leaves_only_the_newer_result()
    {
        var wake = CreateWakeWordFixture(SpeechInputProfileCatalogue.NativeWakeSelection);
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await using var model = wake.Fixture.ViewModel;
        await model.InitializeAsync();
        BindWakeWordSettings(model);
        model.IsWakeWordOn.Should().BeTrue();
        Task? turningOff = null;
        var inspections = 0;
        wake.Data.Store.AfterInspect = () =>
        {
            if (++inspections == 2) { turningOff = model.TurnWakeWordOffCommand.ExecuteAsync(); }
        };

        await model.TurnWakeWordOnCommand.ExecuteAsync();
        await turningOff!;

        model.IsWakeWordOn.Should().BeFalse();
        model.HasWakeWordFailure.Should().BeFalse();
        model.WakeWordStatus.Should().StartWith("Off.");
        wake.Fixture.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task WakeWordStartupCheckFailsVisiblyWhenThisInstallationOffersNoSpeechData()
    {
        var data = new SpeechComponentSetupFixture();
        var service = new SpeechComponentSetupService(new([]), data.Store, data.RuntimeAdapter,
            data.AuditLog, data.Logger, data.Time);
        var fixture = new Fixture(enableSpeechInput: true, speechComponentSetup: service,
            initialSpeechInput: SpeechInputProfileCatalogue.NativeWakeSelection);
        await using var configuration = fixture.InputConfiguration!;
        await fixture.ViewModel.InitializeAsync();

        fixture.ViewModel.IsWakeWordOn.Should().BeTrue();
        fixture.ViewModel.HasWakeWordFailure.Should().BeTrue();
        fixture.ViewModel.WakeWordStatus.Should().Be(fixture.ViewModel.WakeWordStartupFailure);
        data.Store.Inspections.Should().Be(0);
        fixture.Voice.StartCalls.Should().Be(0);
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task WakeWordOffNeverClaimsOffWhenTheMicrophoneReleaseIsUnconfirmed()
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        var voice = wake.Voice();
        var model = wake.Fixture.ViewModel;
        wake.Fixture.VoiceConsent.Consent = true;
        model.BindVoiceOwnershipGate(static () => true);
        await model.InitializeAsync();
        BindWakeWordSettings(model);
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        var capture = await wake.Stage.NextAsync().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        capture.FailClose = true;

        await model.TurnWakeWordOffCommand.ExecuteAsync();

        model.HasWakeWordFailure.Should().BeTrue();
        model.WakeWordStatus.Should().StartWith("The automatic-listening stop or saved choice could not be confirmed.");
        model.IsWakeWordOn.Should().BeTrue();
        model.Dispose();
        var dispose = async () => await voice.DisposeAsync();
        await dispose.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task WakeWordOffReportsAnUnconfirmedSavedChoiceWithoutClaimingOff()
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await using var model = wake.Fixture.ViewModel;
        await model.InitializeAsync();
        BindWakeWordSettings(model);
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        model.IsWakeWordOn.Should().BeTrue();
        wake.Fixture.InputPreferences.WriteFailure = new IOException("Fixture preference failure.");

        await model.TurnWakeWordOffCommand.ExecuteAsync();

        model.HasWakeWordFailure.Should().BeTrue();
        model.WakeWordStatus.Should().Contain("could not be confirmed");
        model.IsWakeWordOn.Should().BeTrue();
        wake.Fixture.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Wake_diagnostics_open_only_for_a_current_issue_while_both_settings_frames_are_current()
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await using var model = wake.Fixture.ViewModel;
        await model.InitializeAsync();
        BindWakeWordSettings(model);
        var calls = 0;
        model.CanViewWakeWordDiagnostics.Should().BeFalse("no wake word issue has been recorded");
        await model.ViewWakeWordDiagnosticsCommand.ExecuteAsync();
        wake.Fixture.InputPreferences.WriteFailure = new IOException("Fixture saved choice failure.");
        await model.TurnWakeWordOnCommand.ExecuteAsync();
        model.CanViewWakeWordDiagnostics.Should().BeFalse("no diagnostics view is attached");
        model.DiagnosticsRequested += _ => { calls++; return Task.FromResult(true); };
        model.CanViewWakeWordDiagnostics.Should().BeTrue();
        wake.Fixture.Session.IsUnlocked = false;
        model.CanViewWakeWordDiagnostics.Should().BeFalse("private settings feedback is hidden while the session is locked");
        wake.Fixture.Session.IsUnlocked = true;
        var busy = typeof(MainViewModel).GetProperty(nameof(MainViewModel.IsBusy))!;
        busy.SetValue(model, true);
        model.CanViewWakeWordDiagnostics.Should().BeFalse("Settings feedback waits for the current operation");
        busy.SetValue(model, false);
        model.CanViewWakeWordDiagnostics.Should().BeTrue();
        model.BindSpeechInputNativeLifetime(static () => false);
        await model.ViewWakeWordDiagnosticsCommand.ExecuteAsync();
        model.BindSpeechInputNativeLifetime(static () => true);
        model.BindSpeechComponentNativeLifetime(static () => false);
        await model.ViewWakeWordDiagnosticsCommand.ExecuteAsync();
        calls.Should().Be(0);
        model.BindSpeechComponentNativeLifetime(static () => true);
        await model.ViewWakeWordDiagnosticsCommand.ExecuteAsync();
        calls.Should().Be(1);
        wake.Fixture.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("access")]
    [InlineData("revision")]
    public async Task Wake_on_that_changes_after_its_choice_is_confirmed_never_opens_the_microphone(string change)
    {
        var wake = CreateWakeWordFixture();
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await using var model = wake.Fixture.ViewModel;
        wake.Fixture.VoiceConsent.Consent = true;
        model.BindVoiceOwnershipGate(static () => true);
        await model.InitializeAsync();
        BindWakeWordSettings(model);
        var state = typeof(SpeechInputConfigurationService).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var changed = false;
        model.PropertyChanged += (_, args) =>
        {
            if (changed || !string.Equals(args.PropertyName, nameof(model.IsWakeWordOn), StringComparison.Ordinal)
                || !model.IsWakeWordOn) { return; }
            changed = true;
            if (change is "access") { wake.Fixture.Session.IsUnlocked = false; }
            else { state.SetValue(configuration, configuration.Get() with { Revision = configuration.Get().Revision + 1 }); }
        };

        await model.TurnWakeWordOnCommand.ExecuteAsync();

        changed.Should().BeTrue();
        model.IsWakeWordOn.Should().BeTrue();
        wake.Stage.OpenCount.Should().Be(0);
    }

    [Fact]
    public async Task An_unreadable_saved_speech_input_choice_never_reports_the_wake_word_as_on()
    {
        var fixture = new Fixture(enableSpeechInput: true,
            initialSpeechInput: new("unknown-profile", SpeechInputResource.WindowsManaged, SpeechInputResidency.CaptureLifetime));
        await using var configuration = fixture.InputConfiguration!;
        await fixture.ViewModel.InitializeAsync();

        configuration.Get().Desired.Should().BeNull();
        fixture.ViewModel.IsWakeWordOn.Should().BeFalse();
        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Listening_never_starts_from_a_startup_check_that_outlived_its_voice_setup(bool dispose)
    {
        var wake = CreateWakeWordFixture(SpeechInputProfileCatalogue.NativeWakeSelection);
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await using var model = wake.Fixture.ViewModel;
        wake.Fixture.VoiceConsent.Consent = true;
        wake.Runtime.VerificationGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        model.BindVoiceOwnershipGate(static () => true);
        var initialization = model.InitializeAsync();
        await wake.Runtime.VerificationStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var enable = (Task)typeof(MainViewModel).GetMethod("StartListeningAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(model, [null, 0L, true, true])!;
        if (dispose) { model.Dispose(); }
        else
        {
            var revision = typeof(MainViewModel).GetField("voiceRecoveryRevision", BindingFlags.Instance | BindingFlags.NonPublic)!;
            revision.SetValue(model, (long)revision.GetValue(model)! + 1);
        }

        wake.Runtime.VerificationGate.SetResult();
        await initialization;
        await enable;

        wake.Stage.OpenCount.Should().Be(0);
        wake.Fixture.Voice.StartCalls.Should().Be(0);
        model.IsVoiceEnabled.Should().BeFalse();
        model.ResponseTitle.Should().NotBe("Readiness changed.").And.NotBe("Listening cannot be enabled.");
    }

    [Fact]
    public async Task Wake_status_follows_automatic_listening_while_it_starts_runs_and_closes()
    {
        var wake = CreateWakeWordFixture(SpeechInputProfileCatalogue.NativeWakeSelection);
        await using var configuration = wake.Fixture.InputConfiguration!;
        await using var voice = wake.Voice();
        await using var model = wake.Fixture.ViewModel;
        wake.Fixture.VoiceConsent.Consent = true;
        model.BindVoiceOwnershipGate(static () => true);
        var active = typeof(MainViewModel).GetField("automaticListeningStarting", BindingFlags.Instance | BindingFlags.NonPublic)!;
        string? starting = null;
        model.PropertyChanged += (_, args) =>
        {
            if (starting is null && (bool)active.GetValue(model)!
                && string.Equals(args.PropertyName, nameof(MainViewModel.WakeWordStatus), StringComparison.Ordinal))
            { starting = model.WakeWordStatus; }
        };
        const string paused = "Automatic listening is paused. Turn Listen for \"Kora\" off and on to resume; push-to-talk remains available.";

        await model.InitializeAsync();

        starting.Should().Be("Starting automatic name listening...");
        voice.State.Should().Be(HandsFreeVoiceState.WakeListening);
        model.WakeWordStatus.Should().Be("Wake listening - local name detection only");
        wake.Stage.Closed = true;
        model.WakeWordStatus.Should().Be(paused);
        wake.Stage.Closed = false;
        await model.ToggleListeningCommand.ExecuteAsync();
        voice.State.Should().Be(HandsFreeVoiceState.Stopped);
        model.WakeWordStatus.Should().Be(paused);
        voice.InitializeProfile(null);
        configuration.Get().Effective.Should().BeNull();
        model.WakeWordStatus.Should().Contain("cannot confirm that its wake speech data is ready");
        wake.Stage.OpenCount.Should().Be(1);
    }

    private static void BindWakeWordSettings(MainViewModel model)
    {
        model.BindSpeechInputNativeLifetime(() => true);
        model.BindSpeechComponentNativeLifetime(() => true);
    }

    private static (Fixture Fixture, SpeechComponentSetupFixture Data, Func<HandsFreeVoiceRecognitionService> Voice,
        HandsFreeStage Stage, WakeWordRuntime Runtime) CreateWakeWordFixture(SpeechInputSelection? initialSpeechInput = null)
    {
        var data = new SpeechComponentSetupFixture();
        if (initialSpeechInput is not null)
        {
            data.Store.State = new(true, true, SpeechComponentOwnership.Managed, "verified")
            { ExactBytes = 72, Inventory = "Exact fixture inventory." };
        }
        var runtime = new WakeWordRuntime(data.RuntimeAdapter);
        var service = new SpeechComponentSetupService(new([data.Component]), data.Store, runtime,
            data.AuditLog, data.Logger, data.Time);
        var stage = new HandsFreeStage
        {
            SupportedNames = [SpeechInputProfileCatalogue.WakeName],
            Verified = () => runtime.Verified && data.RuntimeAdapter.Leases == data.RuntimeAdapter.Releases,
        };
        HandsFreeVoiceRecognitionService? voice = null;
        var fixture = new Fixture(enableSpeechInput: true, speechComponentSetup: service, voiceDecorator: native =>
            voice = new HandsFreeVoiceRecognitionService(native, stage, NullLogger<HandsFreeVoiceRecognitionService>.Instance),
            initialSpeechInput: initialSpeechInput);
        fixture.Voice.Microphones = [new("wake-test-mic", "Headset")];
        fixture.Voice.DefaultMicrophoneId = "wake-test-mic";
        fixture.VoiceConsent.Consent = false;
        return (fixture, data, () => voice!, stage, runtime);
    }

    private sealed class WakeWordRuntime(ISpeechComponentRuntime inner) : ISpeechComponentRuntime
    {
        internal bool Verified { get; private set; }
        internal TaskCompletionSource? VerificationGate { get; set; }
        internal TaskCompletionSource VerificationStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public SpeechComponentRuntimeObservation Observe(SpeechComponentDefinition component) => inner.Observe(component);
        public void HoldUnavailable(SpeechComponentDefinition component)
        {
            Verified = false;
            inner.HoldUnavailable(component);
        }
        public ValueTask<SpeechComponentMutationAdmission> TryAcquireExclusiveAsync(
            SpeechComponentDefinition component, CancellationToken cancellationToken)
        {
            Verified = false;
            return inner.TryAcquireExclusiveAsync(component, cancellationToken);
        }
        public async Task<SpeechComponentRuntimeObservation> VerifyAsync(
            SpeechComponentDefinition component, CancellationToken cancellationToken)
        {
            VerificationStarted.TrySetResult();
            if (VerificationGate is { } pending) { await pending.Task.WaitAsync(cancellationToken); }
            var result = await inner.VerifyAsync(component, cancellationToken);
            Verified = result.Functional == SpeechComponentFunctionalEvidence.Verified;
            return result;
        }
    }
}
