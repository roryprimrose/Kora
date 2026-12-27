using System.Globalization;

namespace Kora.Core.Storage;

/// <summary>Content-free, one category per affected session, with live decisions first.</summary>
public sealed class SessionAttentionDigest
{
    private SessionAttentionDigest(string text, string? compact = null)
    {
        Text = text;
        Compact = compact ?? text;
    }

    public string Text { get; }
    private string Compact { get; }

    public string? Speech(Configuration.SpokenSummaryLimits limits) =>
        Voice.SpokenSummaryMeasure.Count(Text).Fits(limits) ? Text
        : Voice.SpokenSummaryMeasure.Count(Compact).Fits(limits) ? Compact : null;

    public static SessionAttentionDigest? Create(IEnumerable<SessionAttentionItem> items)
    {
        var sessions = items.GroupBy(item => item.Target.Authority.SessionId).ToArray();
        if (sessions.Length == 0) { return null; }
        var decisions = sessions.Count(group => group.Any(item => item.Kind == SessionAttentionKind.Question));
        if (sessions.Length == 1)
        {
            return new(decisions == 1 ? "One conversation needs an answer." : sessions[0].First().Kind switch
            {
                SessionAttentionKind.Notice => "You have a reminder.",
                SessionAttentionKind.BlockedRun => "One scheduled task didn't finish.",
                SessionAttentionKind.ScheduledResult => "You have a scheduled result.",
                _ => "You may have missed a reply.",
            }, decisions == 1 ? "One question." : "One notification.");
        }
        var text = $"You have {Number(sessions.Length)} notifications.";
        return new(text + (decisions switch
        {
            0 => string.Empty,
            1 => " One needs an answer.",
            _ => $" {Number(decisions, capitalize: true)} need an answer.",
        }), $"{Number(sessions.Length, capitalize: true)} notifications.");
    }

    private static string Number(int count, bool capitalize = false)
    {
        string[] words = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];
        var number = count < words.Length ? words[count] : count.ToString(CultureInfo.InvariantCulture);
        return capitalize ? char.ToUpperInvariant(number[0]) + number[1..] : number;
    }
}
