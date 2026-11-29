using AwesomeAssertions;
using Kora.Core.Screen;

namespace Kora.Core.UnitTests.Screen;

public sealed class MonitorSelectorTests
{
    [Theory]
    [InlineData("1", 1)]
    [InlineData("64", 64)]
    [InlineData(" 2 ", 2)]
    [InlineData("02", 2)]
    [InlineData("display 2", 2)]
    [InlineData("Display  3", 3)]
    [InlineData("monitor 4", 4)]
    [InlineData("SCREEN 5", 5)]
    public void Display_numbers_parse_with_optional_prefixes(string text, int expected)
    {
        var selector = MonitorSelector.Parse(text);

        selector.Should().NotBeNull();
        selector!.Number.Should().Be(expected);
        selector.Primary.Should().BeFalse();
        selector.Position.Should().BeNull();
        selector.Should().Be(MonitorSelector.ForNumber(expected));
    }

    [Theory]
    [InlineData("primary")]
    [InlineData("Main")]
    [InlineData("display primary")]
    public void Primary_keywords_select_the_primary_display(string text)
    {
        var selector = MonitorSelector.Parse(text)!;

        selector.Primary.Should().BeTrue();
        selector.Number.Should().BeNull();
        selector.Position.Should().BeNull();
    }

    [Theory]
    [InlineData("left", MonitorPosition.Left)]
    [InlineData("leftmost", MonitorPosition.Left)]
    [InlineData("middle", MonitorPosition.Middle)]
    [InlineData("center", MonitorPosition.Middle)]
    [InlineData("centre", MonitorPosition.Middle)]
    [InlineData("right", MonitorPosition.Right)]
    [InlineData("Rightmost", MonitorPosition.Right)]
    [InlineData("top", MonitorPosition.Top)]
    [InlineData("upper", MonitorPosition.Top)]
    [InlineData("bottom", MonitorPosition.Bottom)]
    [InlineData("lower", MonitorPosition.Bottom)]
    [InlineData("screen left", MonitorPosition.Left)]
    public void Spatial_keywords_select_a_position(string text, MonitorPosition expected)
    {
        var selector = MonitorSelector.Parse(text)!;

        selector.Position.Should().Be(expected);
        selector.Number.Should().BeNull();
        selector.Primary.Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0")]
    [InlineData("65")]
    [InlineData("display 0")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData("99999999999")]
    [InlineData("second")]
    [InlineData("display")]
    [InlineData("left monitor")]
    [InlineData("123456789012345678901234567890123")]
    public void Unrecognised_or_out_of_range_text_is_rejected(string? text) =>
        MonitorSelector.Parse(text).Should().BeNull();

    [Fact]
    public void Factories_reject_out_of_range_values()
    {
        FluentActions.Invoking(() => MonitorSelector.ForNumber(0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => MonitorSelector.ForNumber(65)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => MonitorSelector.ForPosition((MonitorPosition)99)).Should().Throw<ArgumentOutOfRangeException>();
        MonitorSelector.ForPrimary().Should().Be(MonitorSelector.Parse("primary"));
    }
}
