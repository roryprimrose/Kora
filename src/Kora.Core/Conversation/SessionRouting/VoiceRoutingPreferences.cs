using System.Globalization;

using Kora.Core.Hosting;

namespace Kora.Core.Conversation.SessionRouting;

/// <summary>Device-local voice destination proposal preferences. They shape a reviewed proposal only, never submission authority.</summary>
public sealed record VoiceRoutingPreferences
{
    public const int DefaultContinuationMinutes = 30;
    public const int DefaultFreshStartMinutes = 60;
    public const int MinimumMinutes = 1;
    public const int MaximumMinutes = 7 * 24 * 60;
    private const string ContinuationKey = "continue-minutes=";
    private const string FreshStartKey = "new-after-minutes=";
    private const string OneOffKey = "one-off=";

    public static SessionName QuickQuestionsName { get; } = new("Quick questions");
    public static VoiceRoutingPreferences Default { get; } =
        new(DefaultContinuationMinutes, DefaultFreshStartMinutes, OneOffDestination.NewChat);

    public VoiceRoutingPreferences(int continuationMinutes, int freshStartMinutes, OneOffDestination oneOff)
    {
        if (continuationMinutes is < MinimumMinutes or > MaximumMinutes)
        { throw new ArgumentOutOfRangeException(nameof(continuationMinutes), "Choose 1 minute to 7 days for continuing the last chat."); }
        if (freshStartMinutes is < MinimumMinutes or > MaximumMinutes)
        { throw new ArgumentOutOfRangeException(nameof(freshStartMinutes), "Choose 1 minute to 7 days before suggesting a new chat."); }
        if (continuationMinutes > freshStartMinutes)
        { throw new ArgumentOutOfRangeException(nameof(continuationMinutes), "Continuing the last chat cannot last longer than the new-chat suggestion time."); }
        if (!Enum.IsDefined(oneOff))
        { throw new ArgumentOutOfRangeException(nameof(oneOff), "Choose a defined one-off question destination."); }
        ContinuationMinutes = continuationMinutes;
        FreshStartMinutes = freshStartMinutes;
        OneOff = oneOff;
    }

    public int ContinuationMinutes { get; }
    public int FreshStartMinutes { get; }
    public OneOffDestination OneOff { get; }
    public TimeSpan Continuation => TimeSpan.FromMinutes(ContinuationMinutes);
    public TimeSpan FreshStart => TimeSpan.FromMinutes(FreshStartMinutes);

    public string Format() => string.Join('\n',
        ContinuationKey + ContinuationMinutes.ToString(CultureInfo.InvariantCulture),
        FreshStartKey + FreshStartMinutes.ToString(CultureInfo.InvariantCulture),
        OneOffKey + FormatOneOff(OneOff));

    public static VoiceRoutingPreferences Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lines = text.Split('\n');
        if (lines.Length != 3 || !lines[0].StartsWith(ContinuationKey, StringComparison.Ordinal)
            || !lines[1].StartsWith(FreshStartKey, StringComparison.Ordinal)
            || !lines[2].StartsWith(OneOffKey, StringComparison.Ordinal))
        { throw new InvalidDataException("Voice routing preferences must contain exactly the three canonical fields."); }
        var oneOff = lines[2][OneOffKey.Length..] switch
        {
            "new" => OneOffDestination.NewChat,
            "quick-questions" => OneOffDestination.QuickQuestions,
            "last" => OneOffDestination.LastChat,
            _ => throw new InvalidDataException("The saved one-off question destination is unknown."),
        };
        try
        {
            return new(ParseMinutes(lines[0][ContinuationKey.Length..]), ParseMinutes(lines[1][FreshStartKey.Length..]), oneOff);
        }
        catch (ArgumentOutOfRangeException exception)
        { throw new InvalidDataException("The saved voice routing durations are out of range.", exception); }
    }

    private static int ParseMinutes(string text)
    {
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
            || !string.Equals(text, minutes.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        { throw new InvalidDataException("Voice routing durations must be canonical integer minutes."); }
        return minutes;
    }

    private static string FormatOneOff(OneOffDestination value) => value switch
    {
        OneOffDestination.QuickQuestions => "quick-questions",
        OneOffDestination.LastChat => "last",
        _ => "new",
    };
}
