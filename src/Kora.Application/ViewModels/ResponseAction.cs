using Kora.Application.Presentation;

namespace Kora.Application.ViewModels;

public sealed record ResponseAction
{
    internal static ResponseAction Diagnostics(DiagnosticIssueContext? issue = null, bool offerRecovery = false) =>
        new(ResponseActionKind.OpenDiagnostics, "Open diagnostics")
        { DiagnosticIssue = issue, IsDiagnosticNavigation = true, OfferDiagnosticRecovery = offerRecovery };

    public ResponseAction(ResponseActionKind kind, string label, string? settingsPath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        if (kind == ResponseActionKind.OpenSettings)
        {
            if (!Kora.Core.Tools.SettingsNavigationTool.IsValidNamespace(settingsPath))
            {
                throw new ArgumentException("A full setting ID or leading settings namespace is required.", nameof(settingsPath));
            }
        }
        else if (settingsPath is not null)
        {
            throw new ArgumentException("Only Settings navigation can carry a settings path.", nameof(settingsPath));
        }
        Kind = kind;
        Label = label;
        SettingsPath = settingsPath;
    }

    public ResponseActionKind Kind { get; }
    public string Label { get; }
    public string? SettingsPath { get; }
    internal Kora.Application.Presentation.DiagnosticIssueContext? DiagnosticIssue { get; private init; }
    internal bool IsDiagnosticNavigation { get; private init; }
    internal bool OfferDiagnosticRecovery { get; private init; }
}
