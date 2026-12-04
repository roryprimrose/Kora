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
        gesture = new(main, tapToTalk: true, static () => { }, time);
        hotkey.HoldChanged += OnHoldChanged;
        hotkey.Failed += OnNativeFailure;
        main.PropertyChanged += OnMainChanged;
        main.PrivacyClosureRequested += OnPrivacyClosure;
        main.BindGlobalPtt(configuration, ConfigureAsync);
    }

    internal async Task InitializeAsync()
    {
        try { await ConfigureAsync(main.EffectiveGlobalPttShortcut); }
        catch (InvalidOperationException exception) { main.ReportHostInteractionFailure(exception.Message); }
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
            main.ReportGlobalPttRegistration("Registration unavailable. " + exception.Message + ". No fallback shortcut.");
            throw new InvalidOperationException("Global push-to-talk registration unavailable. " + exception.Message, exception);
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
        main.ReportGlobalPttRegistration("Native input unavailable. No fallback shortcut.");
        main.ReportHostInteractionFailure("Global push-to-talk input failed. " + exception.Message);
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
