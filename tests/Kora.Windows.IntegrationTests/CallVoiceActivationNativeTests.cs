using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.Interactivity;
using AwesomeAssertions;
using Kora.Application.Auditing;
using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Communication;
using Kora.NativeUxFixture;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class CallVoiceActivationNativeTests
{
    [Fact]
    public async Task Native_voice_enablement_click_persists_default_off_choice_without_enabling_capture_or_call_activation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            await f.Main.SetAllowVoiceActivationDuringCallsAsync(false);
            f.Main.BindCallVoiceActivationVoiceEnablementPreferences(new(f));
            var window = new SettingsWindow(f.Main);
            window.Show();
            window.ShowSection(SettingsSection.Calls);
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var toggle = window.FindControl<CheckBox>("CallVoiceActivationVoiceEnablement")!;
                async Task Click()
                {
                    window.UpdateLayout();
                    toggle.IsEffectivelyVisible.Should().BeTrue();
                    toggle.IsEffectivelyEnabled.Should().BeTrue();
                    toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await window.View.CallVoiceActivationVoiceEnablementWork;
                }
                // Showing Calls reads the saved choice without changing it.
                await window.View.CallVoiceActivationVoiceEnablementWork;
                f.Main.CallVoiceActivationVoiceEnablementStatus.Should().Contain("Off");
                toggle.IsChecked.Should().BeFalse();
                await Click();
                new LocalCallVoiceActivationVoiceEnablementPreferences(f).Load().Should().Be(CallVoiceActivationVoiceEnablement.On);
                f.Main.CallVoiceActivationVoiceEnablementStatus.Should().Contain("On");
                toggle.IsChecked.Should().BeTrue();
                await Click();
                new LocalCallVoiceActivationVoiceEnablementPreferences(f).Load().Should().Be(CallVoiceActivationVoiceEnablement.Off);
                toggle.IsChecked.Should().BeFalse();
                f.Main.AllowVoiceActivationDuringCalls.Should().BeFalse();
                f.Main.HasVoiceConsent.Should().BeFalse();
                f.Main.IsVoiceEnabled.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Reopened_native_voice_enablement_inspection_reads_latest_saved_choice_after_original_join()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var audits = new EnablementAuditObserver();
            f.Loggers.AddProvider(audits);
            using var release = new ManualResetEventSlim();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var token = TestContext.Current.CancellationToken;
            var reads = 0;
            var store = new EnablementStore
            {
                BeforeRead = () =>
                {
                    if (Interlocked.Increment(ref reads) != 1) { return; }
                    entered.TrySetResult();
                    release.Wait(token);
                },
            };
            store.Values[EnablementStore.FileName] = "v1:On";
            f.Main.BindCallVoiceActivationVoiceEnablementPreferences(new(store));
            var publishedChoices = new List<bool>();
            f.Main.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(f.Main.IsCallVoiceActivationVoiceEnablementOn), StringComparison.Ordinal))
                { publishedChoices.Add(f.Main.IsCallVoiceActivationVoiceEnablementOn); }
            };
            var window = new SettingsWindow(f.Main);
            window.Show();
            window.ShowSection(SettingsSection.Calls);
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            var inspection = window.View.CallVoiceActivationVoiceEnablementWork;
            try
            {
                await entered.Task.WaitAsync(token);
                window.ShowSection(SettingsSection.Appearance);
                window.ShowSection(SettingsSection.Calls);
                window.ShowSection(SettingsSection.Appearance);
                window.ShowSection(SettingsSection.Calls);
                f.Main.ReportHostInteractionFailure("Current feedback", "Keep this feedback.");
                store.SavedReads.Should().Be(1);
                store.OverlappedReads.Should().BeFalse();
                release.Set();
                await inspection;
                window.FindControl<CheckBox>("CallVoiceActivationVoiceEnablement")!.IsChecked.Should().BeTrue();
                f.Main.CallVoiceActivationVoiceEnablementStatus.Should().Contain("On");
                publishedChoices.Should().Equal(true);
                store.SavedReads.Should().Be(2);
                store.OverlappedReads.Should().BeFalse();
                store.Values.Should().ContainSingle().Which.Value.Should().Be("v1:On");
                store.Writes.Should().Be(0);
                audits.Writes.Should().Be(0);
                f.Main.ResponseTitle.Should().Be("Current feedback");
                f.Main.ResponseBody.Should().Be("Keep this feedback.");
                f.Voice.StartCalls.Should().Be(0);
                f.Main.HasVoiceConsent.Should().BeFalse();
                f.Main.IsVoiceEnabled.Should().BeFalse();
            }
            finally
            {
                release.Set();
                await inspection;
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Reentrant_queued_native_voice_enablement_inspection_is_joined_without_replacement_after_close()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var audits = new EnablementAuditObserver();
            f.Loggers.AddProvider(audits);
            using var firstRelease = new ManualResetEventSlim();
            using var replacementRelease = new ManualResetEventSlim();
            var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var replacementEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var token = TestContext.Current.CancellationToken;
            var reads = 0;
            var store = new EnablementStore
            {
                BeforeRead = () =>
                {
                    if (Interlocked.Increment(ref reads) == 1)
                    {
                        firstEntered.TrySetResult();
                        firstRelease.Wait(token);
                    }
                    else
                    {
                        replacementEntered.TrySetResult();
                        replacementRelease.Wait(token);
                    }
                },
            };
            store.Values[EnablementStore.FileName] = "v1:On";
            f.Main.BindCallVoiceActivationVoiceEnablementPreferences(new(store));
            var publishedChoices = new List<bool>();
            f.Main.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(f.Main.IsCallVoiceActivationVoiceEnablementOn), StringComparison.Ordinal))
                { publishedChoices.Add(f.Main.IsCallVoiceActivationVoiceEnablementOn); }
            };
            var window = new SettingsWindow(f.Main);
            window.Show();
            window.ShowSection(SettingsSection.Calls);
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            var inspection = window.View.CallVoiceActivationVoiceEnablementWork;
            try
            {
                await firstEntered.Task.WaitAsync(token);
                window.ShowSection(SettingsSection.Appearance);
                window.ShowSection(SettingsSection.Calls);
                firstRelease.Set();
                await replacementEntered.Task.WaitAsync(token);
                window.ShowSection(SettingsSection.Appearance);
                window.ShowSection(SettingsSection.Calls);
                window.ShowSection(SettingsSection.Appearance);
                window.ShowSection(SettingsSection.Calls);
                window.Close();
                f.Main.ReportHostInteractionFailure("Current feedback", "Keep this feedback.");
                replacementRelease.Set();
                await inspection;
                store.SavedReads.Should().Be(2);
                store.OverlappedReads.Should().BeFalse();
                publishedChoices.Should().BeEmpty();
                store.Writes.Should().Be(0);
                audits.Writes.Should().Be(0);
                f.Main.ResponseTitle.Should().Be("Current feedback");
                f.Main.ResponseBody.Should().Be("Keep this feedback.");
                f.Voice.StartCalls.Should().Be(0);
                f.Main.HasVoiceConsent.Should().BeFalse();
                f.Main.IsVoiceEnabled.Should().BeFalse();
            }
            finally
            {
                firstRelease.Set();
                replacementRelease.Set();
                await inspection;
                window.Close();
            }
        });
    }

    [Theory]
    [InlineData("tab")]
    [InlineData("deactivate")]
    [InlineData("hide")]
    public async Task Retired_native_voice_enablement_inspection_keeps_current_feedback_without_writing_or_listening(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            using var release = new ManualResetEventSlim();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var token = TestContext.Current.CancellationToken;
            var store = new EnablementStore
            {
                BeforeRead = () =>
                {
                    entered.TrySetResult();
                    release.Wait(token);
                },
            };
            f.Main.BindCallVoiceActivationVoiceEnablementPreferences(new(store));
            var window = new SettingsWindow(f.Main);
            window.Show();
            window.ShowSection(SettingsSection.Calls);
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            var inspection = window.View.CallVoiceActivationVoiceEnablementWork;
            try
            {
                await entered.Task.WaitAsync(token);
                switch (change)
                {
                    case "tab": window.ShowSection(SettingsSection.Appearance); break;
                    case "deactivate": HeadlessSession.SetActivation(window, false); break;
                    case "hide": window.Hide(); break;
                }
                f.Main.ReportHostInteractionFailure("Current feedback", "Keep this feedback.");
                release.Set();
                await inspection;
                f.Main.ResponseTitle.Should().Be("Current feedback");
                f.Main.ResponseBody.Should().Be("Keep this feedback.");
                store.Values.Should().BeEmpty();
                store.Writes.Should().Be(0);
                f.Voice.StartCalls.Should().Be(0);
                f.Main.HasVoiceConsent.Should().BeFalse();
                f.Main.IsVoiceEnabled.Should().BeFalse();
            }
            finally
            {
                release.Set();
                await inspection;
                window.Close();
            }
        });
    }

    [Fact]
    public async Task Current_native_voice_enablement_read_failure_does_not_claim_a_setting_change()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var store = new EnablementStore { BeforeRead = () => throw new IOException("synthetic read failure") };
            f.Main.BindCallVoiceActivationVoiceEnablementPreferences(new(store));
            var window = new SettingsWindow(f.Main);
            window.Show();
            window.ShowSection(SettingsSection.Calls);
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            try
            {
                await window.View.CallVoiceActivationVoiceEnablementWork;
                f.Main.ResponseTitle.Should().Be("The setting could not be read.");
                f.Main.ResponseBody.Should().Contain("checking does not change it")
                    .And.NotContain("No repeat or undo");
                f.Main.ResponseActions.Should().ContainSingle()
                    .Which.SettingsPath.Should().Be("settings.calls.input.voice-activation-voice-enablement");
                store.Writes.Should().Be(0);
                f.Voice.StartCalls.Should().Be(0);
                f.Main.HasVoiceConsent.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Unconfirmed_native_voice_enablement_mutation_keeps_recovery_warning_and_persistent_hold()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var store = new EnablementStore { FailSave = true };
            f.Main.BindCallVoiceActivationVoiceEnablementPreferences(new(store));
            var window = new SettingsWindow(f.Main);
            window.Show();
            window.ShowSection(SettingsSection.Calls);
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            try
            {
                await window.View.CallVoiceActivationVoiceEnablementWork;
                var toggle = window.FindControl<CheckBox>("CallVoiceActivationVoiceEnablement")!;
                toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.View.CallVoiceActivationVoiceEnablementWork;
                f.Main.ResponseTitle.Should().Be("The setting change could not be confirmed.");
                f.Main.ResponseBody.Should().Contain("saved setting and its audit")
                    .And.Contain("No repeat or undo is confirmed");
                new LocalCallVoiceActivationVoiceEnablementPreferences(store).Invoking(p => p.Load())
                    .Should().Throw<InvalidDataException>();
                f.Voice.StartCalls.Should().Be(0);
                f.Main.HasVoiceConsent.Should().BeFalse();
                f.Main.IsVoiceEnabled.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Calls_voice_activation_checkbox_turns_on_and_off_without_listening()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            await f.Main.SetAllowVoiceActivationDuringCallsAsync(false);
            var window = new SettingsWindow(f.Main);
            window.Show();
            window.ShowSection(SettingsSection.Calls);
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            try
            {
                window.UpdateLayout();
                var box = window.FindControl<CheckBox>("CallVoiceActivation")!;
                box.IsEffectivelyVisible.Should().BeTrue();
                box.IsEffectivelyEnabled.Should().BeTrue();
                box.IsChecked.Should().BeFalse();
                var turnOn = (AsyncCommand)Kora.Controls.SettingApply.GetOnCommand(box)!;
                turnOn.Should().BeSameAs(f.Main.TurnCallVoiceActivationOnCommand);
                Kora.Controls.SettingApply.GetOffCommand(box).Should().BeSameAs(f.Main.ToggleCallVoiceActivationCommand);
                await turnOn.ExecuteAsync();
                CallAwareSettings? Stored() => new LocalCallAwarePreferences(f, NullLogger<LocalCallAwarePreferences>.Instance).Load();
                Stored().Should().Be(new CallAwareSettings(true, true));
                f.Main.AllowVoiceActivationDuringCalls.Should().BeTrue();
                await f.Main.ToggleCallVoiceActivationCommand.ExecuteAsync();
                Stored().Should().Be(new CallAwareSettings(true, false));
                f.Main.IsVoiceEnabled.Should().BeFalse();
                f.Main.HasVoiceConsent.Should().BeFalse();
                f.Main.IsManualCallActive.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData("hide")]
    [InlineData("deactivate")]
    [InlineData("tab")]
    [InlineData("close")]
    [InlineData("filter")]
    public async Task Native_lifetime_changes_cannot_revive_a_review(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            await f.Main.SetAllowVoiceActivationDuringCallsAsync(false);
            var window = new SettingsWindow(f.Main);
            window.Show();
            window.ShowSection(SettingsSection.Calls);
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            try
            {
                await f.Main.ReviewCallVoiceActivationCommand.ExecuteAsync();
                switch (change)
                {
                    case "hide": window.Hide(); window.Show(); break;
                    case "deactivate": HeadlessSession.SetActivation(window, false); break;
                    case "tab": window.ShowSection(SettingsSection.Appearance); window.ShowSection(SettingsSection.Calls); break;
                    case "close": window.Close(); break;
                    case "filter":
                        var browser = window.FindControl<Kora.Controls.SettingsBrowser>("SettingsTabs")!;
                        browser.ShowFilter("settings.appearance.theme-and-reading.theme");
                        browser.ShowFilter("settings.calls.input.voice-activation");
                        break;
                }
                if (!string.Equals(change, "close", StringComparison.Ordinal))
                { HeadlessSession.SetActivation(window, true); Dispatcher.UIThread.RunJobs(); }
                await FluentActions.Awaiting(() => f.Main.ConfirmCallVoiceActivationCommand.ExecuteAsync())
                    .Should().ThrowAsync<InvalidOperationException>();
                new LocalCallAwarePreferences(f, NullLogger<LocalCallAwarePreferences>.Instance).Load()
                    .Should().Be(new CallAwareSettings(true, false));
                f.Main.IsVoiceEnabled.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    private sealed class EnablementStore : IPreferenceStore
    {
        internal const string FileName = "call-voice-activation-voice-enablement.txt";
        private int savedReads;
        private int activeReads;
        private int overlappedReads;
        internal Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
        internal Action? BeforeRead { get; init; }
        internal bool FailSave { get; init; }
        internal int Writes { get; private set; }
        internal int SavedReads => Volatile.Read(ref savedReads);
        internal bool OverlappedReads => Volatile.Read(ref overlappedReads) != 0;

        public string? ReadText(string fileName)
        {
            if (Interlocked.Increment(ref activeReads) > 1) { Interlocked.Exchange(ref overlappedReads, 1); }
            try
            {
                if (string.Equals(fileName, FileName, StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref savedReads);
                    BeforeRead?.Invoke();
                }
                return Values.GetValueOrDefault(fileName);
            }
            finally { Interlocked.Decrement(ref activeReads); }
        }

        public void WriteText(string fileName, string contents)
        {
            Writes++;
            if (FailSave && string.Equals(fileName, FileName, StringComparison.Ordinal))
            { throw new IOException("synthetic write failure"); }
            Values[fileName] = contents;
        }

        public void Delete(string fileName) => Values.Remove(fileName);
        public string[]? ReadLines(string fileName) => throw new NotSupportedException();
        public void WriteLines(string fileName, IEnumerable<string> contents) => throw new NotSupportedException();
    }

    private sealed class EnablementAuditObserver : ILoggerProvider, ILogger
    {
        private int writes;
        internal int Writes => Volatile.Read(ref writes);
        public ILogger CreateLogger(string categoryName) => this;
        public bool IsEnabled(LogLevel logLevel) => true;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (state is TrustedAuditState audit && string.Equals(audit.Event.ActionId,
                "configuration.call-voice-activation-voice-enablement", StringComparison.Ordinal))
            { Interlocked.Increment(ref writes); }
        }
        public void Dispose() { }
    }
}
