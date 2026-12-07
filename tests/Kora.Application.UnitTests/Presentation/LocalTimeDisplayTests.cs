using AwesomeAssertions;

using Kora.Application.Presentation;

namespace Kora.Application.UnitTests.Presentation;

public sealed class LocalTimeDisplayTests
{
    [Fact]
    public void RecordedUtcInstantIsShownInTheGivenLocalZoneAndCulture()
    {
        var sydney = TimeZoneInfo.CreateCustomTimeZone("Test Sydney", TimeSpan.FromHours(11), "Test Sydney", "Test Sydney");
        var recorded = new DateTimeOffset(2026, 11, 30, 11, 3, 33, TimeSpan.Zero);

        LocalTimeDisplay.Format(recorded, sydney, System.Globalization.CultureInfo.InvariantCulture)
            .Should().Be("11/30/2026 22:03:33");
        LocalTimeDisplay.Format(recorded, TimeZoneInfo.Utc, System.Globalization.CultureInfo.InvariantCulture)
            .Should().Be("11/30/2026 11:03:33");
    }

    [Fact]
    public void TheSameInstantShowsTheSameTimeWhateverOffsetItWasRecordedWith()
    {
        var utc = new DateTimeOffset(2026, 11, 30, 11, 3, 33, TimeSpan.Zero);

        LocalTimeDisplay.Format(utc.ToOffset(TimeSpan.FromHours(-5))).Should().Be(LocalTimeDisplay.Format(utc));
        LocalTimeDisplay.Format((DateTimeOffset?)utc).Should().Be(LocalTimeDisplay.Format(utc));
        LocalTimeDisplay.Format((DateTimeOffset?)null).Should().BeEmpty();
    }

    [Fact]
    public void ACalendarDateUsesTheCulturesLongDateWithoutAnyTimeZoneShift()
    {
        LocalTimeDisplay.FormatDate(new(2026, 12, 18), System.Globalization.CultureInfo.InvariantCulture)
            .Should().Be("Friday, 18 December 2026");
    }
}
