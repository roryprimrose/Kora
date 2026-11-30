using AwesomeAssertions;
using Kora.Core.Screen;
using static Kora.Core.UnitTests.Screen.ScreenTestData;

namespace Kora.Core.UnitTests.Screen;

public sealed class MonitorSelectionTests
{
    private static readonly DisplayMonitor[] Row = [Monitor(1, 0), Monitor(2, 1920, primary: true), Monitor(3, 3840)];
    private static readonly DisplayMonitor[] Stack = [Monitor(4, 0, 0), Monitor(5, 0, 1080, primary: true)];

    [Fact]
    public void Display_numbers_resolve_exactly()
    {
        MonitorSelection.Resolve(Row, MonitorSelector.ForNumber(3)).Should().Be((MonitorResolution.Resolved, Row[2]));
        MonitorSelection.Resolve(Row, MonitorSelector.ForNumber(4)).Should().Be((MonitorResolution.NotFound, (DisplayMonitor?)null));
    }

    [Fact]
    public void Primary_requires_exactly_one_primary_display()
    {
        MonitorSelection.Resolve(Row, MonitorSelector.ForPrimary()).Should().Be((MonitorResolution.Resolved, Row[1]));
        MonitorSelection.Resolve([Monitor(1, 0)], MonitorSelector.ForPrimary())
            .Should().Be((MonitorResolution.NotFound, (DisplayMonitor?)null));
        MonitorSelection.Resolve([Monitor(1, 0, primary: true), Monitor(2, 1920, primary: true)], MonitorSelector.ForPrimary())
            .Should().Be((MonitorResolution.NotFound, (DisplayMonitor?)null));
    }

    [Fact]
    public void Spatial_positions_use_display_centres()
    {
        MonitorSelection.Resolve(Row, MonitorSelector.ForPosition(MonitorPosition.Left)).Monitor.Should().BeSameAs(Row[0]);
        MonitorSelection.Resolve(Row, MonitorSelector.ForPosition(MonitorPosition.Middle)).Monitor.Should().BeSameAs(Row[1]);
        MonitorSelection.Resolve(Row, MonitorSelector.ForPosition(MonitorPosition.Right)).Monitor.Should().BeSameAs(Row[2]);
        MonitorSelection.Resolve(Stack, MonitorSelector.ForPosition(MonitorPosition.Top)).Monitor.Should().BeSameAs(Stack[0]);
        MonitorSelection.Resolve(Stack, MonitorSelector.ForPosition(MonitorPosition.Bottom)).Monitor.Should().BeSameAs(Stack[1]);
    }

    [Theory]
    [InlineData(MonitorPosition.Left)]
    [InlineData(MonitorPosition.Right)]
    public void Equally_placed_stacked_displays_are_ambiguous_horizontally(MonitorPosition position) =>
        MonitorSelection.Resolve(Stack, MonitorSelector.ForPosition(position))
            .Should().Be((MonitorResolution.Ambiguous, (DisplayMonitor?)null));

    [Theory]
    [InlineData(MonitorPosition.Top)]
    [InlineData(MonitorPosition.Bottom)]
    public void Equally_placed_side_by_side_displays_are_ambiguous_vertically(MonitorPosition position) =>
        MonitorSelection.Resolve(Row, MonitorSelector.ForPosition(position))
            .Should().Be((MonitorResolution.Ambiguous, (DisplayMonitor?)null));

    [Theory]
    [InlineData(1, MonitorResolution.Ambiguous)]
    [InlineData(2, MonitorResolution.Ambiguous)]
    [InlineData(3, MonitorResolution.Resolved)]
    [InlineData(4, MonitorResolution.Ambiguous)]
    public void Middle_needs_an_odd_row_of_at_least_three(int count, MonitorResolution expected)
    {
        DisplayMonitor[] monitors = [.. Enumerable.Range(0, count).Select(index => Monitor(index + 1, (count - index) * 1920))];

        var (outcome, monitor) = MonitorSelection.Resolve(monitors, MonitorSelector.ForPosition(MonitorPosition.Middle));

        outcome.Should().Be(expected);
        if (expected == MonitorResolution.Resolved) { monitor.Should().BeSameAs(monitors[1]); }
        else { monitor.Should().BeNull(); }
    }

    [Fact]
    public void No_monitors_resolve_nothing()
    {
        foreach (var selector in new[]
        {
            MonitorSelector.ForNumber(1), MonitorSelector.ForPrimary(), MonitorSelector.ForPosition(MonitorPosition.Left),
            MonitorSelector.ForPosition(MonitorPosition.Middle),
        })
        {
            MonitorSelection.Resolve([], selector).Should().Be((MonitorResolution.NotFound, (DisplayMonitor?)null));
        }
    }

    [Fact]
    public void Descriptions_name_the_display_number_primary_and_unique_horizontal_position()
    {
        MonitorSelection.Describe(Row[0], Row).Should().Be("Display 1 (left)");
        MonitorSelection.Describe(Row[1], Row).Should().Be("Display 2 (primary, middle)");
        MonitorSelection.Describe(Row[2], Row).Should().Be("Display 3 (right)");
        MonitorSelection.Describe(Stack[0], Stack).Should().Be("Display 4");
        MonitorSelection.Describe(Stack[1], Stack).Should().Be("Display 5 (primary)");
        MonitorSelection.Describe(Row[1], [Row[1]]).Should().Be("Display 2 (primary)");
        MonitorSelection.Describe(Row[0], [Row[0]]).Should().Be("Display 1");
        MonitorSelection.Describe(Row[0], [Row[0], Row[1]]).Should().Be("Display 1 (left)");
    }

    [Fact]
    public void Null_arguments_are_rejected()
    {
        FluentActions.Invoking(() => MonitorSelection.Resolve(null!, MonitorSelector.ForPrimary())).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => MonitorSelection.Resolve(Row, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => MonitorSelection.Describe(null!, Row)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => MonitorSelection.Describe(Row[0], null!)).Should().Throw<ArgumentNullException>();
    }
}
