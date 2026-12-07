using System.Globalization;

namespace Kora.Core.Voice;

/// <summary>Device-local timing for the next eligible capture, never listening authority.</summary>
public sealed record VoiceCaptureTiming(decimal CommandStartSeconds, decimal ReplyStartSeconds, decimal TrailingSilenceSeconds,
    decimal MaximumCaptureSeconds = 60)
{
    public const string CommandStartId = "settings.speech-audio.input.command-start-wait";
    public const string ReplyStartId = "settings.speech-audio.input.reply-start-wait";
    public const string TrailingSilenceId = "settings.speech-audio.input.trailing-silence";
    public const string MaximumCaptureId = "settings.speech-audio.input.maximum-capture";
    public static VoiceCaptureTiming Default { get; } = new(5, 15, 1);
    public TimeSpan CommandStart => ToDuration(CommandStartSeconds);
    public TimeSpan ReplyStart => ToDuration(ReplyStartSeconds);
    public TimeSpan TrailingSilence => ToDuration(TrailingSilenceSeconds);
    public TimeSpan MaximumCapture => ToDuration(MaximumCaptureSeconds);

    public void Validate()
    {
        RequireRange(CommandStartSeconds, 2, 10, nameof(CommandStartSeconds));
        RequireRange(ReplyStartSeconds, 5, 60, nameof(ReplyStartSeconds));
        RequireRange(TrailingSilenceSeconds, 0.5m, 3, nameof(TrailingSilenceSeconds));
        RequireRange(MaximumCaptureSeconds, 10, 60, nameof(MaximumCaptureSeconds));
    }

    public VoiceCaptureTiming With(string id, string? seconds)
    {
        var defaults = Default;
        var value = seconds is null ? id switch
        {
            CommandStartId => defaults.CommandStartSeconds,
            ReplyStartId => defaults.ReplyStartSeconds,
            TrailingSilenceId => defaults.TrailingSilenceSeconds,
            MaximumCaptureId => defaults.MaximumCaptureSeconds,
            _ => throw new ArgumentOutOfRangeException(nameof(id)),
        } : ParseSeconds(seconds);
        var next = id switch
        {
            CommandStartId => this with { CommandStartSeconds = value },
            ReplyStartId => this with { ReplyStartSeconds = value },
            TrailingSilenceId => this with { TrailingSilenceSeconds = value },
            MaximumCaptureId => this with { MaximumCaptureSeconds = value },
            _ => throw new ArgumentOutOfRangeException(nameof(id)),
        };
        next.Validate();
        return next;
    }

    public string Serialize()
    {
        Validate();
        return string.Join('\n', "2", Format(CommandStartSeconds), Format(ReplyStartSeconds), Format(TrailingSilenceSeconds),
            Format(MaximumCaptureSeconds));
    }

    public static VoiceCaptureTiming Parse(string contents)
    {
        var lines = contents.Split('\n');
        var legacy = lines.Length == 4 && string.Equals(lines[0], "1", StringComparison.Ordinal);
        if (!legacy && !(lines.Length == 5 && string.Equals(lines[0], "2", StringComparison.Ordinal)))
        { throw new InvalidDataException("The saved capture timing format is unknown or malformed."); }
        try
        {
            var value = new VoiceCaptureTiming(ParseSeconds(lines[1]), ParseSeconds(lines[2]), ParseSeconds(lines[3]),
                legacy ? Default.MaximumCaptureSeconds : ParseSeconds(lines[4]));
            value.Validate();
            return value;
        }
        catch (ArgumentException exception)
        { throw new InvalidDataException("Saved capture timing must contain supported seconds within the exact bounds.", exception); }
    }

    public string Describe() => $"command start {Format(CommandStartSeconds)} s; reply start {Format(ReplyStartSeconds)} s; trailing silence {Format(TrailingSilenceSeconds)} s; maximum capture {Format(MaximumCaptureSeconds)} s";

    public static string Format(decimal value) => value.ToString("0.#######", CultureInfo.InvariantCulture);
    private static TimeSpan ToDuration(decimal seconds) => TimeSpan.FromTicks(decimal.ToInt64(seconds * TimeSpan.TicksPerSecond));
    private static decimal ParseSeconds(string value)
    {
        // Decimal.TryParse can round excess precision before range/tick validation sees it.
        var point = value.IndexOf('.');
        if (point >= 0 && value.AsSpan(Math.Min(point + 8, value.Length)).ContainsAnyExcept('0'))
        { throw new ArgumentException("Capture timing cannot round fractional seconds.", nameof(value)); }
        return decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds)
            ? seconds : throw new ArgumentException("Use an exact decimal number of seconds with a dot, without a suffix.", nameof(value));
    }
    private static void RequireRange(decimal value, decimal minimum, decimal maximum, string name)
    {
        if (value < minimum || value > maximum || decimal.Truncate(value * TimeSpan.TicksPerSecond) != value * TimeSpan.TicksPerSecond)
        { throw new ArgumentOutOfRangeException(name, $"Use {minimum} to {maximum} seconds, at most seven fractional digits; values are never clamped."); }
    }
}
