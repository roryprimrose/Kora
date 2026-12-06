using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;

using AwesomeAssertions;

using Xunit;

namespace Kora.Windows.IntegrationTests;

/// <summary>
/// Dispatches headless-window construction and interaction onto the single Avalonia UI thread created
/// for this test assembly, reused across the in-scope accessibility measurement tests below.
/// </summary>
internal static class HeadlessSession
{
    private static readonly HeadlessUnitTestSession Session =
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(HeadlessSession).Assembly);

    internal static Task RunAsync(Action action) => RunAsync(() => { action(); return Task.CompletedTask; });

    /// <summary>
    /// Shows and activates a native question window, then joins its activation-triggered target refresh.
    /// Headless Show and Activate post their activation callbacks, so <see cref="QuestionWindow.ActivationOperation"/>
    /// read immediately afterwards has not started; a spoken target captured then is invalidated by the refresh.
    /// </summary>
    internal static async Task ShowActivatedAsync(QuestionWindow window, Window? owner = null)
    {
        if (owner is null) { window.Show(); }
        else { window.Show(owner); }
        window.Activate();
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Input);
        window.IsActive.Should().BeTrue();
        await window.ActivationOperation;
    }

    internal static void SetActivation(Window window, bool active)
    {
        // Drive the native callback; headless activation has no OS focus acknowledgement.
        var callback = typeof(Avalonia.Platform.IWindowBaseImpl).GetProperty(active ? "Activated" : "Deactivated",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        callback.Should().NotBeNull();
        callback!.GetValue(window.PlatformImpl).Should().BeOfType<Action>().Which.Invoke();
        window.IsActive.Should().Be(active);
    }

    internal static Task RunAsync(Func<Task> action)
    {
        var timing = NativeFixturePhaseTimings.Capture(TestContext.Current);
        return Session.Dispatch<bool>(() => timing.RunAsync(async () =>
        {
            await action();
            return true;
        }), CancellationToken.None);
    }

    internal static Task<T> RunAsync<T>(Func<T> action)
    {
        var timing = NativeFixturePhaseTimings.Capture(TestContext.Current);
        return Session.Dispatch<T>(() => timing.RunAsync(() => Task.FromResult(action())), CancellationToken.None);
    }
}
