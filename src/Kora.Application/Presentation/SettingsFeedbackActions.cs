using Kora.Application.ViewModels;

namespace Kora.Application.Presentation;

public sealed class SettingsFeedbackActions
{
    private readonly Func<bool> sourceCurrent;
    private readonly ResponseAction? decline;

    internal static SettingsFeedbackActions FirstLaunch(Func<bool> sourceCurrent) => new(sourceCurrent);

    private SettingsFeedbackActions(Func<bool> sourceCurrent)
    {
        this.sourceCurrent = sourceCurrent;
        decline = new(ResponseActionKind.ContinueWithoutVoice, "Continue without voice");
        Actions = [decline, new(ResponseActionKind.OpenSettings, "Review listening permission",
            "settings.speech-audio.input.listening-permission")];
    }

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

    internal Task ExecuteNativeAsync(MainViewModel model, ResponseAction action, Func<bool> nativeCurrent,
        Action navigating, CancellationToken token) =>
        decline is not null && ReferenceEquals(decline, action) && ReferenceEquals(this, model.ResponseFeedback)
            ? model.ContinueWithoutVoiceAsync(this, action, nativeCurrent, token)
            : ExecuteAsync(model, action, nativeCurrent, navigating, token);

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
