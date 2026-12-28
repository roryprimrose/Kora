namespace Kora.Core.Automations;

public sealed record AutomationSchedule(AutomationFrequency Frequency, string TimeZoneId,
    DateTimeOffset? OnceUtc = null, TimeOnly? LocalTime = null)
{
    public void Validate()
    {
        if (Frequency == AutomationFrequency.Once
            ? OnceUtc is not { Offset.Ticks: 0 } || LocalTime is not null
            : Frequency is not (AutomationFrequency.Daily or AutomationFrequency.Weekdays)
                || OnceUtc is not null || LocalTime is null)
        { throw new InvalidDataException("Choose one future time or a recurring local time."); }
        _ = Zone(TimeZoneId);
    }

    public static DateTimeOffset? ResolveLocal(DateOnly date, TimeOnly time, string timeZoneId) =>
        Resolve(date, time, Zone(timeZoneId));

    public DateTimeOffset? NextAfter(DateTimeOffset nowUtc)
    {
        Validate();
        if (OnceUtc is { } once) { return once > nowUtc ? once : null; }
        var zone = Zone(TimeZoneId);
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(nowUtc, zone).DateTime);
        while (true)
        {
            if ((Frequency != AutomationFrequency.Weekdays || date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                && Resolve(date, LocalTime!.Value, zone) is { } next && next > nowUtc)
            { return next; }
            if (date == DateOnly.MaxValue) { return null; }
            date = date.AddDays(1);
        }
    }

    private static TimeZoneInfo Zone(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || !TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
        { throw new InvalidDataException("Choose an available time zone."); }
        return zone;
    }

    private static DateTimeOffset? Resolve(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time);
        if (zone.IsInvalidTime(local)) { return null; }
        // A larger offset maps the same wall time to the earlier instant.
        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
}
