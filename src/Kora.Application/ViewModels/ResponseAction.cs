namespace Kora.Application.ViewModels;

public sealed record ResponseAction
{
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
}
