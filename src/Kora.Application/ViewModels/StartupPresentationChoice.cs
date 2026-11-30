using Kora.Core.Configuration;

namespace Kora.Application.ViewModels;

/// <summary>One plain-language option for what Kora shows when opened from the Start menu.</summary>
public sealed record StartupPresentationChoice(StartupPresentation Value, string Label)
{
    public static IReadOnlyList<StartupPresentationChoice> All { get; } =
    [
        new(StartupPresentation.Tray, "Nothing (tray icon only)"),
        new(StartupPresentation.Compact, "Compact window"),
        new(StartupPresentation.Workspace, "Expanded window"),
    ];

    /// <summary>No saved choice keeps the tray-only default.</summary>
    public static StartupPresentationChoice For(StartupPresentation? value) =>
        All.Single(choice => choice.Value == (value ?? StartupPresentation.Tray));

    /// <summary>Assistive technology reads the selected item's text, so it must be the plain label.</summary>
    public override string ToString() => Label;
}
