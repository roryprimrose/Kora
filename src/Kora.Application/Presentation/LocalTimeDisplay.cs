using System.Globalization;

namespace Kora.Application.Presentation;

/// <summary>
/// Shows a recorded UTC instant in the user's local time. Timestamps are recorded and compared in UTC;
/// only text shown to the user is converted.
/// </summary>
public static class LocalTimeDisplay
{
    public static string Format(DateTimeOffset value) => Format(value, TimeZoneInfo.Local, CultureInfo.CurrentCulture);

    /// <summary>An unrecorded time shows as empty text.</summary>
    public static string Format(DateTimeOffset? value) => value is { } recorded ? Format(recorded) : string.Empty;

    public static string Format(DateTimeOffset value, TimeZoneInfo zone, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(culture);
        return TimeZoneInfo.ConvertTime(value, zone).ToString("G", culture);
    }

    /// <summary>A calendar date, such as a published retirement date, in the culture's long date format; no time zone applies.</summary>
    public static string FormatDate(DateOnly value, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return value.ToString("D", culture);
    }
}
