using AwesomeAssertions;

using Kora.Application.Visuals;
using Kora.Core;
using Kora.Core.Configuration;
using Kora.Core.Presentation;

namespace Kora.Application.UnitTests.Visuals;

public sealed class PresenceParticleFieldTests
{
    [Theory]
    [InlineData(25, 38)]
    [InlineData(100, 150)]
    [InlineData(200, 300)]
    public void DensitySelectsTheSeededPrefix(int density, int expected)
    {
        var field = new PresenceParticleField();
        field.Advance(AssistantState.Executing, PresenceParticleField.QuietFrameInterval, density, 200, false);

        var selected = Project(field, density);

        selected.Should().HaveCount(expected);
        selected.Should().Equal(Project(field, 200).Take(expected));
    }

    [Theory]
    [InlineData(AssistantState.Executing, 200)]
    [InlineData(AssistantState.Information, 25)]
    public void DotsStayInsideTheDrawingBoundsThroughoutLongMotion(AssistantState state, int speed)
    {
        const double size = 360;
        var field = new PresenceParticleField();
        var dots = new PresenceParticle[300];
        var furthestExtent = 0d;
        for (var frame = 0; frame < 6000; frame++)
        {
            field.Advance(state, PresenceParticleField.QuietFrameInterval, 200, speed, false);
            field.Project(dots, 200, PresenceSettings.MaximumDotSizePercent, size, size, 1);
            foreach (var dot in dots)
            {
                furthestExtent = Math.Max(furthestExtent,
                    Math.Sqrt(Math.Pow(dot.X - size / 2, 2) + Math.Pow(dot.Y - size / 2, 2)) + dot.Radius);
            }
        }

        furthestExtent.Should().BeLessThanOrEqualTo(size / 2, "no dot may drift outside the window and be lost");
    }

    [Fact]
    public void EachDotMovesThroughDepthGraduallyWithSizeFollowingDepth()
    {
        var field = new PresenceParticleField();
        var previous = Project(field, 200);
        var depths = previous.Select(dot => new SortedDictionary<int, (double Smallest, double Largest)>()).ToArray();
        var largestDepthStep = 0;
        for (var frame = 0; frame < 900; frame++)
        {
            field.Advance(AssistantState.Executing, PresenceAnimation.FrameInterval, 200,
                PresenceSettings.MaximumMovementSpeedPercent, false);
            var current = Project(field, 200);
            for (var index = 0; index < current.Length; index++)
            {
                largestDepthStep = Math.Max(largestDepthStep, Math.Abs(current[index].Depth - previous[index].Depth));
                var radius = current[index].Radius;
                depths[index][current[index].Depth] = depths[index].TryGetValue(current[index].Depth, out var range)
                    ? (Math.Min(range.Smallest, radius), Math.Max(range.Largest, radius))
                    : (radius, radius);
            }
            previous = current;
        }

        largestDepthStep.Should().Be(1, "depth must change, but only one opacity level per frame");
        depths.Should().OnlyContain(observed => observed.Keys.Last() - observed.Keys.First() >= 10,
            "every dot travels nearer and farther instead of keeping one apparent depth");
        foreach (var observed in depths)
        {
            var ranges = observed.Values.ToArray();
            for (var level = 1; level < ranges.Length; level++)
            {
                ranges[level].Smallest.Should().BeGreaterThan(ranges[level - 1].Largest);
            }
        }
    }

    [Fact]
    public void AdvancingAndProjectingDoNotAllocate()
    {
        var field = new PresenceParticleField();
        var dots = new PresenceParticle[300];
        field.Advance(AssistantState.Executing, PresenceParticleField.QuietFrameInterval, 200, 200, false);
        field.Project(dots, 200, 100, 360, 360, 1);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 100; frame++)
        {
            field.Advance(AssistantState.Executing, PresenceAnimation.FrameInterval, 200, 200, false);
            field.Project(dots, 200, 100, 360, 360, 1);
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReducedMotionAndHiddenPreserveCurrentArrangement(bool reducedMotion)
    {
        var field = new PresenceParticleField();
        field.Advance(AssistantState.Calculating, TimeSpan.FromMilliseconds(33), 100, 100, false);
        var before = Project(field, 100);
        field.Advance(reducedMotion ? AssistantState.Executing : AssistantState.Hidden,
            TimeSpan.FromSeconds(2), 100, 200, reducedMotion).Should().BeFalse();
        Project(field, 100).Should().Equal(before);
    }

    [Theory]
    [InlineData(AssistantState.Listening)]
    [InlineData(AssistantState.Calculating)]
    [InlineData(AssistantState.Waiting)]
    [InlineData(AssistantState.Executing)]
    [InlineData(AssistantState.Success)]
    [InlineData(AssistantState.Failure)]
    [InlineData(AssistantState.Information)]
    public void EveryVisibleStateMovesAtMinimumSpeedAndRespectsReducedMotion(AssistantState state)
    {
        var field = new PresenceParticleField();
        var before = Project(field, 100);

        field.Advance(state, PresenceAnimation.FrameInterval, 100,
            PresenceSettings.MinimumMovementSpeedPercent, false).Should().BeTrue();
        var moving = Project(field, 100);
        moving.Should().NotEqual(before);

        field.Advance(state, TimeSpan.FromHours(1), 100,
            PresenceSettings.MinimumMovementSpeedPercent, true).Should().BeFalse();
        Project(field, 100).Should().Equal(moving);
    }

    [Theory]
    [InlineData(0.8)]
    [InlineData(1.24)]
    public void SpeechScalesSpreadNotRadius(double scale)
    {
        var field = new PresenceParticleField();
        var resting = Project(field, 100);
        var scaled = new PresenceParticle[resting.Length];
        field.Project(scaled, 100, 100, 360, 360, scale);
        for (var index = 0; index < resting.Length; index++)
        {
            scaled[index].Radius.Should().Be(resting[index].Radius);
            scaled[index].X.Should().BeApproximately(180 + (resting[index].X - 180) * scale, 0.000001);
            scaled[index].Y.Should().BeApproximately(180 + (resting[index].Y - 180) * scale, 0.000001);
        }
    }

    [Fact]
    public void ElapsedTimeScalesMovementAndBoundsLargeDelays()
    {
        var regular = new PresenceParticleField();
        var delayed = new PresenceParticleField();
        regular.Advance(AssistantState.Waiting, PresenceParticleField.QuietFrameInterval, 100, 200, false);
        delayed.Advance(AssistantState.Waiting, TimeSpan.FromHours(1), 100, 200, false);
        Project(regular, 100).Should().Equal(Project(delayed, 100));
    }

    [Theory]
    [InlineData(25)]
    [InlineData(100)]
    [InlineData(178)]
    [InlineData(179)]
    [InlineData(200)]
    public void SmootherFrameCadencePreservesElapsedTimeMovement(int speed)
    {
        var smooth = new PresenceParticleField();
        var stepped = new PresenceParticleField();
        for (var index = 0; index < 6; index++)
        {
            smooth.Advance(AssistantState.Information, PresenceAnimation.FrameInterval, 100, speed, false);
        }
        stepped.Advance(AssistantState.Information, PresenceParticleField.QuietFrameInterval, 100, speed, false);
        Project(smooth, 100).Should().Equal(Project(stepped, 100));
    }

    [Theory]
    [InlineData(double.NaN, 360, 1)]
    [InlineData(double.PositiveInfinity, 360, 1)]
    [InlineData(double.NegativeInfinity, 360, 1)]
    [InlineData(-1, 360, 1)]
    [InlineData(360, double.NaN, 1)]
    [InlineData(360, double.PositiveInfinity, 1)]
    [InlineData(360, double.NegativeInfinity, 1)]
    [InlineData(360, -1, 1)]
    [InlineData(360, 0, 1)]
    [InlineData(0, 360, 1)]
    [InlineData(360, 360, double.NaN)]
    [InlineData(360, 360, double.PositiveInfinity)]
    [InlineData(360, 360, double.NegativeInfinity)]
    [InlineData(360, 360, -1)]
    [InlineData(360, 360, 0)]
    public void InvalidGeometryIsRejected(double width, double height, double scale)
    {
        var field = new PresenceParticleField();
        var project = () => field.Project(new PresenceParticle[300], 100, 100, width, height, scale);
        project.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(25)]
    [InlineData(100)]
    [InlineData(200)]
    public void UndersizedDestinationIsRejectedBeforeWritingParticles(int density)
    {
        var field = new PresenceParticleField();
        var sentinel = new PresenceParticle(-1, -2, -3, 4);
        var destination = Enumerable.Repeat(sentinel, PresenceSettings.GetParticleCount(density) - 1).ToArray();

        var project = () => field.Project(destination, density, 100, 360, 360, 1);

        project.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("destination");
        destination.Should().OnlyContain(particle => particle == sentinel);
    }

    private static PresenceParticle[] Project(PresenceParticleField field, int density)
    {
        var dots = new PresenceParticle[PresenceSettings.GetParticleCount(density)];
        field.Project(dots, density, 100, 360, 360, 1);
        return dots;
    }
}