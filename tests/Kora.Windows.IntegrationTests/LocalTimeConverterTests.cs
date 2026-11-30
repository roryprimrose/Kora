using System.Globalization;

using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Controls;

namespace Kora.Windows.IntegrationTests;

public sealed class LocalTimeConverterTests
{
    [Fact]
    public void BoundUtcTimesAreShownLocallyAndOtherValuesAreRejected()
    {
        var recorded = new DateTimeOffset(2026, 11, 30, 11, 3, 33, TimeSpan.Zero);
        var converter = LocalTimeConverter.Instance;

        converter.Convert(recorded, typeof(string), null, CultureInfo.InvariantCulture)
            .Should().Be(LocalTimeDisplay.Format(recorded));
        converter.Convert(null, typeof(string), null, CultureInfo.InvariantCulture).Should().BeNull();
        var text = () => converter.Convert("2026-11-30T11:03:33Z", typeof(string), null, CultureInfo.InvariantCulture);
        text.Should().Throw<InvalidOperationException>();
        var back = () => converter.ConvertBack("x", typeof(DateTimeOffset), null, CultureInfo.InvariantCulture);
        back.Should().Throw<NotSupportedException>();
    }
}
