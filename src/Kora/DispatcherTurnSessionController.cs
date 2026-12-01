using Kora.Core.Platform;

namespace Kora;

/// <summary>
/// Reuses one live session-lock observation for the rest of the current UI dispatcher turn.
/// </summary>
/// <remarks>
/// Presentation eligibility is re-evaluated by many property-change handlers for every view-model notification,
/// and each evaluation would otherwise make its own Windows session query. Within one turn no user input can be
/// processed, so a lock that happens mid-turn is observed at the next turn instead. Other threads, later turns and
/// failed queries always query live; lock and unlock events keep raising their own privacy closures.
/// </remarks>
internal sealed class DispatcherTurnSessionController(
    ISessionController live,
    Func<bool> isTurnThread,
    Action<Action> afterTurn) : ISessionController
{
    private bool? observed;

    /// <summary>Creates a controller whose turn is the current Avalonia UI-thread dispatcher job.</summary>
    internal static DispatcherTurnSessionController ForUiDispatcher(ISessionController live) =>
        new(live, static () => Avalonia.Threading.Dispatcher.UIThread.CheckAccess(),
            static endTurn => Avalonia.Threading.Dispatcher.UIThread.Post(endTurn, Avalonia.Threading.DispatcherPriority.Send));

    public bool IsCurrentSessionUnlocked()
    {
        if (!isTurnThread()) { return live.IsCurrentSessionUnlocked(); }
        if (observed is { } current) { return current; }
        var unlocked = live.IsCurrentSessionUnlocked();
        observed = unlocked;
        afterTurn(() => observed = null);
        return unlocked;
    }
}
