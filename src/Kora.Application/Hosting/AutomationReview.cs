using System.Globalization;

using Kora.Application.Presentation;
using Kora.Core.Automations;
using Kora.Core.Providers;

namespace Kora.Application.Hosting;

public static class AutomationReview
{
    public static string Format(AutomationDraft draft, DateTimeOffset? nextUtc)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var schedule = draft.Schedule;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(schedule.TimeZoneId);
        var model = draft.Model;
        var when = schedule.Frequency switch
        {
            AutomationFrequency.Once => "Once on " + LocalTimeDisplay.Format(
                schedule.OnceUtc!.Value, zone, CultureInfo.CurrentCulture),
            AutomationFrequency.Daily => $"Every day at {schedule.LocalTime:t}",
            AutomationFrequency.Weekdays => $"Monday to Friday at {schedule.LocalTime:t}",
            _ => throw new InvalidDataException("Unknown automation schedule."),
        };
        var next = nextUtc is { } instant ? LocalTimeDisplay.Format(instant) + " (local time)" : "No future run";
        var destination = model.Service == ProviderService.Local ? "Processing stays on this device."
            : $"The prompt will go online to {SettingsText.Service(model.Service)} if allowed.";
        return $"{draft.Name}\nSchedule: {when} ({zone.Id}).\nNext run: {next}.\n"
            + $"Each run starts a new session and may run unattended while the computer is locked. {destination}\n"
            + $"Model: {SettingsText.Service(model.Service)} / {model.Model.Value}, "
            + $"effort: {model.Reasoning.Value}, context: {model.Context.Value}.\n"
            + "Exact prompt:\n" + draft.Prompt;
    }
}
