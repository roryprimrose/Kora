using Kora.Application.Configuration;
using Kora.Application.ViewModels;
using Kora.Core.Configuration;

namespace Kora;

internal sealed class ManualStartupPresentationController(StartupPresentationConfigurationService configuration,
    MainViewModel main, Action<bool, Func<bool>> showWorkspace)
{
    internal const string ManualLaunchArgument = "--manual-startup";
    private bool applied;

    // The choice applies whenever Kora starts normally: the Start menu shortcut, sign-in and direct launches. Any other
    // argument is a special launch (such as recovery) that keeps its own behavior.
    internal static bool AppliesToLaunch(IReadOnlyList<string> args) =>
        args.Count == 0 || args.Count == 1 && string.Equals(args[0], ManualLaunchArgument, StringComparison.Ordinal);

    internal async Task ApplyAsync(bool manualLaunch, CancellationToken token, bool showInitialResponse = false)
    {
        if (applied) { throw new InvalidOperationException("Manual startup presentation has already been consumed; no deferred replay is permitted."); }
        applied = true;
        if (!manualLaunch) { return; }
        var host = main.CaptureStartupPresentationEligibility();
        var configurationCurrent = configuration.CaptureStartupCurrent();
        bool Eligible() => host() && configurationCurrent();
        if (!Eligible()) { throw new InvalidOperationException("Manual startup presentation is unavailable on the current host; no deferred replay is permitted."); }
        var saved = await configuration.ReadStartupAsync(token);
        token.ThrowIfCancellationRequested();
        if (!Eligible()) { throw new InvalidOperationException("Manual startup presentation held: ownership, privacy, call, input, configuration or pending decision changed. Use explicit existing navigation; no unlock/call-end replay."); }
        if (saved != await configuration.ReadStartupAsync(token))
        { throw new InvalidDataException("Manual startup intent changed before native publication; review it again."); }
        token.ThrowIfCancellationRequested();
        if (!Eligible()) { throw new InvalidOperationException("Manual startup presentation admission changed before native publication."); }
        // Keep initialization notices (including first-run consent) on the same passive surface.
        if (saved is StartupPresentation.Workspace or StartupPresentation.Compact || showInitialResponse)
        { showWorkspace(saved == StartupPresentation.Workspace, Eligible); }
#if DEBUG
        else if (main.IsResponseAlwaysVisible && main.State != Core.AssistantState.Hidden)
        { main.ShowPresentation(); }
#endif
    }
}
