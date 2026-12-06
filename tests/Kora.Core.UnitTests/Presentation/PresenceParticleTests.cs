using AwesomeAssertions;

using Kora.Core.Presentation;

namespace Kora.Core.UnitTests.Presentation;

public sealed class PresenceParticleTests
{
    [Theory]
    [InlineData(0, 1, 70)]
    [InlineData(PresenceParticle.MaximumDepth, 1, 210)]
    [InlineData(PresenceParticle.MaximumDepth, 0.5, 105)]
    [InlineData(PresenceParticle.MaximumDepth, 0, 0)]
    public void AlphaSpansTheFarthestToNearestRangeAtTheCurrentOpacity(int depth, double opacity, byte expected) =>
        PresenceParticle.GetAlpha(depth, opacity).Should().Be(expected);

    [Fact]
    public void EveryNearerLevelIsBrighterInSmallStepsSoMovingDotsFadeSmoothly()
    {
        var alphas = Enumerable.Range(0, PresenceParticle.DepthLevels)
            .Select(depth => (int)PresenceParticle.GetAlpha(depth, 1)).ToArray();

        alphas.Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
        alphas.Zip(alphas.Skip(1), (farther, nearer) => nearer - farther).Should().OnlyContain(step => step <= 5);
    }

    [Theory]
    [InlineData(-1, 1, "depth")]
    [InlineData(PresenceParticle.DepthLevels, 1, "depth")]
    [InlineData(0, -0.01, "opacity")]
    [InlineData(0, 1.01, "opacity")]
    [InlineData(0, double.NaN, "opacity")]
    [InlineData(0, double.PositiveInfinity, "opacity")]
    public void OutOfRangeDepthOrOpacityIsRejected(int depth, double opacity, string parameter)
    {
        var alpha = () => PresenceParticle.GetAlpha(depth, opacity);

        alpha.Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be(parameter);
    }
}
