using System.ComponentModel;

using Avalonia.Threading;

using Kora.Application.Configuration;
using Kora.Application.ViewModels;
using Kora.Core.Voice;
using Kora.Windows.Input;

namespace Kora;

internal sealed class GlobalPushToTalkBinding : IDisposable
{
    private readonly MainViewModel main;
    private readonly GlobalPushToTalkHotkey hotkey;
    private readonly PushToTalkButtonBinding.Gesture gesture;
    private long held;
    private long registrationRevision;
    private bool disposed;
    private Task shutdown = Task.CompletedTask;

#pragma warning disable VSTHRD003 // Exposes this binding's exact input/capture teardown for the desktop shutdown join.
    internal Task Quiescence => shutdown;
#pragma warning restore VSTHRD003

    internal GlobalPushToTalkBinding(MainViewModel main, GlobalPttConfigurationService configuration,
        GlobalPushToTalkHotkey hotkey, TimeProvider? time = null)
    {
        this.main = main;
        this.hotkey = hotkey;
        gesture = new(main, tapToTalk: true, static () => { }, time,
            "The push-to-talk shortcut couldn't start listening. Try again.",
            $"{AssistantNameDisplay.Current.Name} couldn't confirm it stopped listening when the push-to-talk shortcut finished.");
        hotkey.HoldChanged += OnHoldChanged;
        hotkey.Failed += OnNativeFailure;
        main.PropertyChanged += OnMainChanged;
        main.PrivacyClosureRequested += OnPrivacyClosure;
        main.BindGlobalPtt(configuration, ConfigureAsync);
    }

    internal async Task InitializeAsync()
    {
        try { await ConfigureAsync(main.EffectiveGlobalPttShortcut); }
        catch (InvalidOperationException exception)
        {
            main.ReportHostInteractionFailure(exception, "Global push-to-talk",
                "The push-to-talk shortcut could not be registered. Another app may be using it. Choose a different shortcut; no fallback shortcut was selected.",
                [new(ResponseActionKind.OpenSettings, "Open Global push-to-talk", "settings.speech-audio.input.global-ptt")]);
        }
    }

    private async Task ConfigureAsync(GlobalPttShortcut? shortcut)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Interlocked.Increment(ref registrationRevision);
        RequestRelease();
#pragma warning disable VSTHRD003 // Changing the registration joins this binding's old hold before admitting a new chord.
        await gesture.Quiescence;
#pragma warning restore VSTHRD003
        try
        {
            await hotkey.ConfigureAsync(shortcut);
            main.ReportGlobalPttRegistration(shortcut is null || shortcut == GlobalPttShortcut.Unassigned
                ? "Global shortcut is not registered."
                : "Registered. Tap to talk; tap again to finish, or hold and release any chord key to finish.");
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or ObjectDisposedException)
        {
            const string failed = "The push-to-talk shortcut could not be registered. The cause is unknown. No fallback shortcut was selected. Check the shortcut setting before another registration.";
            main.ReportGlobalPttRegistration(failed);
            throw new InvalidOperationException(failed, exception);
        }
    }

    private void OnHoldChanged(long generation, bool pressed)
    {
        var timestamp = gesture.Timestamp;
        var revision = Interlocked.Read(ref registrationRevision);
        Dispatcher.UIThread.Post(() =>
        {
            if (disposed || revision != Interlocked.Read(ref registrationRevision)) { return; }
            if (!pressed)
            {
                if (held == generation) { held = 0; gesture.Release(timestamp); }
                return;
            }
            if (held != 0 || !main.IsGlobalPttHostEligible || !gesture.CanPress) { return; }
            held = generation;
            gesture.Press(timestamp);
        });
    }

    private void RequestRelease()
    {
        held = 0;
        gesture.Cancel();
    }

    private void OnMainChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        { Dispatcher.UIThread.Post(() => OnMainChanged(sender, args)); return; }
        if (!main.IsGlobalPttHostEligible) { RequestRelease(); }
    }

    private void OnPrivacyClosure(object? sender, EventArgs args) => RequestRelease();
    private void OnNativeFailure(Exception exception) => Dispatcher.UIThread.Post(() =>
    {
        RequestRelease();
        main.ReportGlobalPttRegistration("Windows input for the push-to-talk shortcut is unavailable. No fallback shortcut was selected. Check the shortcut setting; no working registration is confirmed.");
        main.ReportHostInteractionFailure(exception, "Global push-to-talk",
            "The push-to-talk shortcut stopped working. Set it again in Global push-to-talk.",
            [new(ResponseActionKind.OpenSettings, "Open Global push-to-talk", "settings.speech-audio.input.global-ptt")]);
    });

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        main.PropertyChanged -= OnMainChanged;
        main.PrivacyClosureRequested -= OnPrivacyClosure;
        hotkey.HoldChanged -= OnHoldChanged;
        hotkey.Failed -= OnNativeFailure;
        RequestRelease();
        shutdown = ShutdownAsync();
    }

    private async Task ShutdownAsync()
    {
        try { await hotkey.DisposeAsync().ConfigureAwait(false); }
        finally
        {
#pragma warning disable VSTHRD003 // Native thread is stopped; join the exact capture release before service disposal.
            await gesture.Quiescence.ConfigureAwait(false);
#pragma warning restore VSTHRD003
        }
    }
}
