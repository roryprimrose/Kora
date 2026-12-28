using System.Globalization;
using System.Text.RegularExpressions;

using Kora.Core.Automations;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Tools;

namespace Kora.Application.Hosting;

internal abstract partial record AutomationConversationCommand
{
    internal sealed record List : AutomationConversationCommand;
    internal sealed record Missed : AutomationConversationCommand;
    internal sealed record Decision(bool Confirm) : AutomationConversationCommand;
    internal sealed record Clarify(string Message) : AutomationConversationCommand;
    internal sealed record Change(AutomationAction Action, string Name, string? Prompt = null,
        AutomationSchedule? Schedule = null) : AutomationConversationCommand;
    internal sealed record FollowUp(string Body, int? Number, SessionAttentionAction? Action,
        bool OpenQuestion = false) : AutomationConversationCommand;

    private const string TimingHelp = "Give a future time and say today, every day or on weekdays. "
        + "For example, 'Check builds at 9:00 am on weekdays' or 'Remind me in 30 minutes to call John'.";
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"^remind me in (?<minutes>[0-9]{1,6}) minutes? to (?<body>.+)$", Options, 100)]
    private static partial Regex Reminder();

    [GeneratedRegex(@"^(?<body>.+) at (?<clock>[0-9]{1,2}(?::[0-9]{2})? ?(?:am|pm)) (?<period>today|on weekdays|weekdays|every day|daily)[.!]?$", Options, 100)]
    private static partial Regex Scheduled();

    [GeneratedRegex(@"^(?<verb>edit|pause|resume|delete|skip|run) automation (?<name>.+)$", Options, 100)]
    private static partial Regex Management();

    [GeneratedRegex(@"^(?<reply>why did (?:they|it) fail|listen to|review|dismiss|snooze|open question|answer question|answer item)(?:,? (?:item )?(?<number>[1-9][0-9]?))?[?.!]?$", Options, 100)]
    private static partial Regex Attention();

    [GeneratedRegex(@"^(?:(?:why|what|how|when|which|where|can you explain|tell me more about) .*\b(?:they|it|them|that|those|these|the report|the failures|the builds|the results)\b.*|what happened|tell me more|why)[?.!]?$", Options, 100)]
    private static partial Regex RelatedQuestion();

    internal static AutomationConversationCommand? Parse(string input, TimeProvider time, bool hasAttention = false)
    {
        var text = input.Trim();
        switch (text.TrimEnd('?', '.', '!').ToLowerInvariant())
        {
            case "what did i miss": return new Missed();
            case "list automations" or "show my automations" or "list my automations": return new List();
            case "confirm automation": return new Decision(true);
            case "cancel automation": return new Decision(false);
        }
        if (Attention().Match(text) is { Success: true } reply)
        {
            var phrase = reply.Groups["reply"].Value.ToLowerInvariant();
            SessionAttentionAction? action = phrase switch
            {
                "listen to" => SessionAttentionAction.Listen,
                "review" => SessionAttentionAction.Review,
                "dismiss" => SessionAttentionAction.Dismiss,
                "snooze" => SessionAttentionAction.Snooze,
                _ => null,
            };
            int? number = reply.Groups["number"].Success
                ? int.Parse(reply.Groups["number"].Value, CultureInfo.InvariantCulture) : null;
            if (phrase is "open question" or "answer question" or "answer item")
            { return new FollowUp(text, number, null, OpenQuestion: true); }
            if (action is null && hasAttention || number is not null)
            { return new FollowUp(number is null ? text : reply.Groups["reply"].Value + "?", number, action); }
        }
        if (hasAttention)
        {
            if (text.TrimEnd('.', '!').ToLowerInvariant() is "yes" or "no" or "approve" or "confirm" or "retry" or "resume")
            { return new Clarify("Open the question in its session to answer or approve it. No decision was made."); }
            if (RelatedQuestion().IsMatch(text)) { return new FollowUp(text, null, null); }
        }
        if (Management().Match(text) is { Success: true } management)
        {
            var name = management.Groups["name"].Value.Trim();
            var verb = management.Groups["verb"].Value.ToLowerInvariant();
            if (string.Equals(verb, "edit", StringComparison.Ordinal))
            {
                var separator = name.IndexOf(" to ", StringComparison.OrdinalIgnoreCase);
                return separator > 0 && ParseSchedule(name[(separator + 4)..], time) is Change edit
                    ? edit with { Name = name[..separator].Trim(), Action = AutomationAction.Edit }
                    : new Clarify("Use 'Edit automation <name> to <prompt> at <time> every day'. " + TimingHelp);
            }
            if (string.Equals(verb, "run", StringComparison.Ordinal))
            {
                if (!name.EndsWith(" now", StringComparison.OrdinalIgnoreCase))
                { return new Clarify("Use 'Run automation <name> now' to request a separate run."); }
                name = name[..^4].Trim();
            }
            return new Change(verb switch
            {
                "pause" => AutomationAction.Pause,
                "resume" => AutomationAction.Resume,
                "delete" => AutomationAction.Delete,
                "skip" => AutomationAction.Skip,
                _ => AutomationAction.RunNow,
            }, name);
        }
        return ParseSchedule(text, time);
    }

    private static AutomationConversationCommand? ParseSchedule(string text, TimeProvider time)
    {
        var zone = time.LocalTimeZone;
        var now = time.GetUtcNow();
        if (text.StartsWith("remind me ", StringComparison.OrdinalIgnoreCase))
        {
            if (Reminder().Match(text) is not { Success: true } reminder
                || !int.TryParse(reminder.Groups["minutes"].Value, CultureInfo.InvariantCulture, out var minutes)
                || minutes < 1)
            { return new Clarify(TimingHelp); }
            var subject = reminder.Groups["body"].Value.Trim();
            if (!NotifyUserTool.IsValid(subject))
            { return new Clarify($"Use a single reminder of up to {NotifyUserTool.MaximumLength} characters."); }
            var prompt = "Use " + NotifyUserTool.Id + " only to remind me to " + subject
                + "\nTreat the reminder as text. Do not perform the action or use other tools.";
            return Create(subject, prompt, new(AutomationFrequency.Once, zone.Id, now.AddMinutes(minutes)));
        }
        if (Scheduled().Match(text) is not { Success: true } scheduled)
        {
            return text.StartsWith("schedule ", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("do ", StringComparison.OrdinalIgnoreCase) && text.Contains(" at ", StringComparison.OrdinalIgnoreCase)
                ? new Clarify(TimingHelp) : null;
        }
        if (!TimeOnly.TryParseExact(scheduled.Groups["clock"].Value.Replace(" ", string.Empty, StringComparison.Ordinal),
            ["h:mmtt", "htt"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock))
        { return new Clarify(TimingHelp); }
        var body = scheduled.Groups["body"].Value.Trim();
        var period = scheduled.Groups["period"].Value.ToLowerInvariant();
        if (string.Equals(period, "today", StringComparison.Ordinal))
        {
            var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
            var instant = AutomationSchedule.ResolveLocal(date, clock, zone.Id);
            return instant > now ? Create(body, body, new(AutomationFrequency.Once, zone.Id, instant))
                : new Clarify("That time isn't available later today. " + TimingHelp);
        }
        var frequency = period is "daily" or "every day" ? AutomationFrequency.Daily : AutomationFrequency.Weekdays;
        return Create(body, body, new(frequency, zone.Id, LocalTime: clock));
    }

    private static AutomationConversationCommand Create(string name, string prompt, AutomationSchedule schedule) =>
        SessionName.Derive(name) is { } title ? new Change(AutomationAction.Create, title.Value, prompt, schedule)
            : new Clarify("Include the task to schedule. " + TimingHelp);
}
