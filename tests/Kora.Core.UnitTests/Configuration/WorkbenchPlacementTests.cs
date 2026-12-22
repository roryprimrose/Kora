using AwesomeAssertions;
using Kora.Core.Configuration;

namespace Kora.Core.UnitTests.Configuration;

public sealed class WorkbenchPlacementTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Two_mode_geometry_round_trips_without_private_content(bool maximized, bool expanded)
    {
        var placement = new WorkbenchPlacement(new(-800, -500, 480.5, 360, 1.25),
            new(120, 30, 1280, 820.5, 2), maximized, expanded);
        WorkbenchPlacement.Parse(placement.Serialize()).Should().Be(placement);
    }

    [Theory]
    [InlineData("1\n-\n-\nNormal")]
    [InlineData("1\n0|0|480|360|1\n-\nNormal")]
    [InlineData("1\n-\n0|0|1280|820|1\nMaximized")]
    public void Partial_legacy_placement_keeps_unobserved_modes_absent_and_defaults_groups_open(string text)
    {
        var saved = WorkbenchPlacement.Parse(text);
        saved.IsExpanded.Should().BeFalse();
        saved.Serialize().Should().Be("3" + text[1..] + "\nCompact\nExpanded\nExpanded");
        saved.ActiveSessionsExpanded.Should().BeTrue();
        saved.DoneSessionsExpanded.Should().BeTrue();
        WorkbenchPlacement.Parse(saved.Serialize()).Should().Be(saved);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Independent_group_choices_round_trip(bool active, bool done)
    {
        var saved = new WorkbenchPlacement(null, null, false, IsExpanded: true, active, done);
        WorkbenchPlacement.Parse(saved.Serialize()).Should().Be(saved);
    }

    [Theory]
    [InlineData("Compact", false, true, true)]
    [InlineData("Expanded", true, true, true)]
    [InlineData("Expanded\nCollapsed", false, true, false)]
    [InlineData("Collapsed\nExpanded", false, false, true)]
    public void Version_two_preserves_saved_choices_and_absent_bounds(string choices, bool expanded, bool active, bool done)
    {
        WorkbenchPlacement.Parse("2\n-\n-\nNormal\n" + choices).Should().Be(new WorkbenchPlacement(null, null, false, expanded, active, done));
    }

    [Theory]
    [InlineData("")]
    [InlineData("2\n-\n-\nNormal")]
    [InlineData("2\n-\n-\nNormal\nUnknown")]
    [InlineData("2\n-\n-\nMinimized\nExpanded")]
    [InlineData("3\n-\n-\nNormal\nCompact")]
    [InlineData("2\n-\n-\nNormal\nCompact\nextra")]
    [InlineData("1\n-\n-\nMinimized")]
    [InlineData("1\n-\n-\nNormal\nextra")]
    [InlineData("1\nbad\n-\nNormal")]
    [InlineData("2\n-\n-\nNormal\ntrue\nExpanded")]
    [InlineData("2\n-\n-\nNormal\nExpanded\nfalse")]
    [InlineData("2\n-\n-\nNormal\nExpanded\nCollapsed\nextra")]
    [InlineData("3\n-\n-\nNormal\nExpanded\nCollapsed")]
    [InlineData("3\n-\n-\nNormal\nCollapsed\nExpanded\nCollapsed")]
    [InlineData("3\n-\n-\nNormal\nCompact\nUnknown\nExpanded")]
    [InlineData("3\n-\n-\nNormal\nExpanded\nCollapsed\nUnknown")]
    [InlineData("1\nx|0|480|360|1\n-\nNormal")]
    [InlineData("1\n0|y|480|360|1\n-\nNormal")]
    [InlineData("1\n0|0|wide|360|1\n-\nNormal")]
    [InlineData("1\n0|0|480|high|1\n-\nNormal")]
    [InlineData("1\n0|0|480|360|scale\n-\nNormal")]
    [InlineData("1\n0|0|0|360|1\n-\nNormal")]
    [InlineData("1\n0|0|480|0|1\n-\nNormal")]
    [InlineData("1\n0|0|480|360|0\n-\nNormal")]
    [InlineData("1\n0|0|1e999|360|1\n-\nNormal")]
    public void Malformed_saved_placement_is_not_defaulted(string text) =>
        FluentActions.Invoking(() => WorkbenchPlacement.Parse(text)).Should().Throw<InvalidDataException>();

    [Theory]
    [InlineData(double.NaN, 360, 1)]
    [InlineData(double.PositiveInfinity, 360, 1)]
    [InlineData(0, 360, 1)]
    [InlineData(32769, 360, 1)]
    [InlineData(480, double.NaN, 1)]
    [InlineData(480, 0, 1)]
    [InlineData(480, 32769, 1)]
    [InlineData(480, 360, double.NaN)]
    [InlineData(480, 360, 0)]
    [InlineData(480, 360, 17)]
    public void Invalid_dimensions_are_rejected(double width, double height, double scale) =>
        FluentActions.Invoking(() => new WorkbenchBounds(0, 0, width, height, scale))
            .Should().Throw<ArgumentOutOfRangeException>();

    [Fact]
    public void Null_input_is_rejected() =>
        FluentActions.Invoking(() => WorkbenchPlacement.Parse(null!)).Should().Throw<ArgumentNullException>();
}
