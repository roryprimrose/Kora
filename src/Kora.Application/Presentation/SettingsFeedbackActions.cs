using Kora.Application.ViewModels;

namespace Kora.Application.Presentation;

public sealed class SettingsFeedbackActions
{
    private readonly Func<bool> sourceCurrent;

    public SettingsFeedbackActions(IReadOnlyList<ResponseAction> actions, Func<bool> sourceCurrent)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(sourceCurrent);
        Actions = CopyValidatedActions(actions);
        this.sourceCurrent = sourceCurrent;
    }

    internal static IReadOnlyList<ResponseAction> CopyValidatedActions(IReadOnlyList<ResponseAction> actions)
    {
        var copy = actions.ToArray();
        if (copy.Any(action => action is null || action.Kind != ResponseActionKind.OpenSettings
            && !(action.Kind == ResponseActionKind.OpenDiagnostics && action.IsDiagnosticNavigation)))
        { throw new ArgumentException("Feedback links must be host-owned navigation actions.", nameof(actions)); }
        return Array.AsReadOnly(copy);
    }

    public IReadOnlyList<ResponseAction> Actions { get; }
    public bool IsCurrent => sourceCurrent();

    public Task ExecuteAsync(MainViewModel model, ResponseAction action, CancellationToken token = default) =>
        ExecuteAsync(model, action, static () => true, token);

    public Task ExecuteAsync(MainViewModel model, ResponseAction action, Func<bool> nativeCurrent,
        CancellationToken token = default) => ExecuteAsync(model, action, nativeCurrent, null, token);

    public Task ExecuteAsync(MainViewModel model, ResponseAction action, Func<bool> nativeCurrent,
        Action? navigating, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(nativeCurrent);
        return model.ExecuteSettingsFeedbackActionAsync(action,
            () => sourceCurrent() && nativeCurrent()
                && Actions.Any(candidate => ReferenceEquals(candidate, action)), navigating, token);
    }
}
