using Kora.Core.Configuration;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    // Screen readers announce a dropdown item by its text, so each choice reads as its plain label.
    public sealed record ResponseVisibilityChoice(string Name, bool AlwaysShow)
    {
        public override string ToString() => Name;
    }

    public sealed record ResponseTopmostChoice(string Name, ResponseWindowTopmostMode Mode)
    {
        public override string ToString() => Name;
    }

    public sealed record EscapeHidesChoice(string Name, EscapeHidesKoraMode Mode)
    {
        public override string ToString() => Name;
    }

    private static readonly IReadOnlyList<EscapeHidesChoice> EscapeChoices =
        Array.AsReadOnly<EscapeHidesChoice>(
        [
            new("Never", EscapeHidesKoraMode.Never),
            new("Chat window", EscapeHidesKoraMode.ChatWindow),
            new("Workbench", EscapeHidesKoraMode.Workbench),
            new("Both", EscapeHidesKoraMode.Both),
        ]);

    public IReadOnlyList<EscapeHidesChoice> EscapeHidesOptions => EscapeChoices;

    public EscapeHidesChoice SelectedEscapeHides
    {
        get => EscapeChoices.Single(choice => choice.Mode == EscapeHidesKora);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            EscapeHidesKora = value.Mode;
        }
    }

    public EscapeHidesKoraMode EscapeHidesKora
    {
        get => responseWindowSettings.EscapeHides;
        set => QueuePreference(nameof(EscapeHidesKora), () => SetEscapeHidesKoraAsync(value));
    }

    public bool ShouldHideOnEscape(bool expanded) => responseWindowSettings.ShouldHideOnEscape(expanded);

    public Task<bool> SetEscapeHidesKoraAsync(EscapeHidesKoraMode value,
        Kora.Core.Auditing.SecurityAuditInitiator initiator = Kora.Core.Auditing.SecurityAuditInitiator.LocalUser,
        Action<string, string>? reportFailure = null)
    {
        ResponseWindowSettings.ValidateEscapeHides(value);
        return SetResponseWindowSettingsAsync(responseWindowSettings with { EscapeHides = value }, initiator, reportFailure);
    }

    private static readonly IReadOnlyList<ResponseVisibilityChoice> VisibilityChoices =
        Array.AsReadOnly<ResponseVisibilityChoice>([new("Always show", true), new("Hide when idle", false)]);
    private static readonly IReadOnlyList<ResponseTopmostChoice> TopmostChoices =
        Array.AsReadOnly<ResponseTopmostChoice>(
        [
            new("Never", ResponseWindowTopmostMode.Never),
            new("Chat window only", ResponseWindowTopmostMode.CompactOnly),
            new("Workbench only", ResponseWindowTopmostMode.ExpandedOnly),
            new("Always", ResponseWindowTopmostMode.Always),
        ]);

    public IReadOnlyList<ResponseVisibilityChoice> ResponseVisibilityOptions => VisibilityChoices;
    public IReadOnlyList<ResponseTopmostChoice> ResponseTopmostOptions => TopmostChoices;

    public ResponseVisibilityChoice SelectedResponseVisibility
    {
        get => VisibilityChoices.Single(choice => choice.AlwaysShow == IsResponseAlwaysVisible);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            IsResponseAlwaysVisible = value.AlwaysShow;
        }
    }

    public ResponseTopmostChoice SelectedResponseTopmost
    {
        get => TopmostChoices.Single(choice => choice.Mode == ResponseWindowTopmostMode);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ResponseWindowTopmostMode = value.Mode;
        }
    }

    public ResponseWindowTopmostMode ResponseWindowTopmostMode
    {
        get => responseWindowSettings.TopmostMode;
        set => QueuePreference(nameof(ResponseWindowTopmostMode), () => SetResponseWindowTopmostModeAsync(value));
    }

    public bool IsResponseTopmost(bool expanded) => responseWindowSettings.IsTopmost(expanded);

    public Task<bool> SetResponseWindowTopmostModeAsync(ResponseWindowTopmostMode value,
        Kora.Core.Auditing.SecurityAuditInitiator initiator = Kora.Core.Auditing.SecurityAuditInitiator.LocalUser,
        Action<string, string>? reportFailure = null)
    {
        ResponseWindowSettings.ValidateTopmostMode(value);
        return SetResponseWindowSettingsAsync(responseWindowSettings with { TopmostMode = value }, initiator, reportFailure);
    }

    private void NotifyResponseWindowOptions()
    {
        OnPropertyChanged(nameof(SelectedResponseVisibility));
        OnPropertyChanged(nameof(SelectedResponseTopmost));
        OnPropertyChanged(nameof(ResponseWindowTopmostMode));
        OnPropertyChanged(nameof(SelectedEscapeHides));
        OnPropertyChanged(nameof(EscapeHidesKora));
    }
}
