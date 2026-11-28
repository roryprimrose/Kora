using System.Globalization;

namespace Kora.Core.Screen;

/// <summary>Exactly one of display number, primary or spatial position.</summary>
public sealed record MonitorSelector
{
    private MonitorSelector(int? number, bool primary, MonitorPosition? position)
    {
        Number = number;
        Primary = primary;
        Position = position;
    }

    public int? Number { get; }
    public bool Primary { get; }
    public MonitorPosition? Position { get; }

    public static MonitorSelector ForNumber(int number) => number is >= 1 and <= DisplayMonitor.MaximumNumber
        ? new(number, false, null) : throw new ArgumentOutOfRangeException(nameof(number));
    public static MonitorSelector ForPrimary() => new(null, true, null);
    public static MonitorSelector ForPosition(MonitorPosition position) => Enum.IsDefined(position)
        ? new(null, false, position) : throw new ArgumentOutOfRangeException(nameof(position));

    /// <summary>Parses display numbers, <c>primary</c> and spatial words; returns null when unrecognised.</summary>
    public static MonitorSelector? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 32) { return null; }
        var value = text.Trim().ToLowerInvariant();
        foreach (var prefix in new[] { "display ", "monitor ", "screen " })
        {
            if (value.StartsWith(prefix, StringComparison.Ordinal)) { value = value[prefix.Length..].Trim(); }
        }
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        { return number is >= 1 and <= DisplayMonitor.MaximumNumber ? ForNumber(number) : null; }
        return value switch
        {
            "primary" or "main" => ForPrimary(),
            "left" or "leftmost" => ForPosition(MonitorPosition.Left),
            "middle" or "center" or "centre" => ForPosition(MonitorPosition.Middle),
            "right" or "rightmost" => ForPosition(MonitorPosition.Right),
            "top" or "upper" => ForPosition(MonitorPosition.Top),
            "bottom" or "lower" => ForPosition(MonitorPosition.Bottom),
            _ => null,
        };
    }
}
