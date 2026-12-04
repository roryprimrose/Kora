using Kora.Core.Configuration;
using System.Globalization;

namespace Kora.Core.Maintenance;

public static class MaintenanceCommandParser
{
    public sealed record Request(MaintenanceCommand Command, int? IntervalHours = null);
    public const int MaximumLength = 128;
    public const int MaximumOutputLength = 8192;
    public const string Syntax = "Use maintenance status, review, snooze, open, refresh, checks on, checks off, channel production, channel preview, or interval <1-168> hours. "
        + "New actions require complete voice readback then a separate maintenance confirm (or maintenance cancel). No download or installer approval.";
    public static IReadOnlyList<string> FixedPhrases { get; } =
        new[] { "maintenance status", "maintenance review", "maintenance snooze", "maintenance open",
            "maintenance refresh", "maintenance checks on", "maintenance checks off",
            "maintenance channel production", "maintenance channel preview", "maintenance confirm", "maintenance cancel" }
        .Concat(Enumerable.Range(MaintenanceSettings.MinimumIntervalHours,
            MaintenanceSettings.MaximumIntervalHours).Select(hours =>
                "maintenance interval " + hours.ToString(CultureInfo.InvariantCulture) + " hours")).ToArray();

    public static Request? Parse(string transcript, string assistantName)
    {
        var text = transcript.Trim();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase)
            && text.Length > name.Length && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        {
            text = text[name.Length..].TrimStart(' ', ',', '\t');
        }
        if (!text.StartsWith("maintenance", StringComparison.OrdinalIgnoreCase)) { return null; }
        if (transcript.Length > MaximumLength) { return new(MaintenanceCommand.Invalid); }
        var normalized = text.ToLowerInvariant();
        const string prefix = "maintenance interval ";
        const string suffix = " hours";
        if (normalized.StartsWith(prefix, StringComparison.Ordinal) && normalized.EndsWith(suffix, StringComparison.Ordinal))
        {
            var value = normalized[prefix.Length..^suffix.Length];
            if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var hours)
                && hours is >= MaintenanceSettings.MinimumIntervalHours and <= MaintenanceSettings.MaximumIntervalHours
                && string.Equals(value, hours.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
            { return new(MaintenanceCommand.Interval, hours); }
        }
        return new(normalized switch
        {
            "maintenance status" => MaintenanceCommand.Status,
            "maintenance review" => MaintenanceCommand.Review,
            "maintenance snooze" => MaintenanceCommand.Snooze,
            "maintenance open" => MaintenanceCommand.Open,
            "maintenance refresh" => MaintenanceCommand.CheckNow,
            "maintenance checks on" => MaintenanceCommand.NetworkOn,
            "maintenance checks off" => MaintenanceCommand.NetworkOff,
            "maintenance channel production" => MaintenanceCommand.Production,
            "maintenance channel preview" => MaintenanceCommand.Preview,
            "maintenance confirm" => MaintenanceCommand.Confirm,
            "maintenance cancel" => MaintenanceCommand.Cancel,
            _ => MaintenanceCommand.Invalid,
        });
    }

    public static string BoundOutput(string output)
    {
        if (output.Length > MaximumOutputLength) { throw new InvalidDataException("Cached maintenance output exceeds its complete-response bound."); }
        return output;
    }
}
