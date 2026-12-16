using AwesomeAssertions;

using Kora.Core.Diagnostics;

namespace Kora.Core.UnitTests.Diagnostics;

public sealed class EvidencePositionComparerTests
{
    [Fact]
    public void Stable_order_composes_timestamp_source_identity_and_link_ordinal()
    {
        EvidencePosition[] ordered =
        [
            new(1, EvidenceSource.Log, "a", -1),
            new(1, EvidenceSource.Log, "b", -1),
            new(1, EvidenceSource.Link, "a", 0),
            new(1, EvidenceSource.Link, "a", 1),
            new(2, EvidenceSource.Log, "a", -1),
        ];
        ordered.Reverse().Order(EvidencePositionComparer.Instance).Should().Equal(ordered);
        ordered.OrderDescending(EvidencePositionComparer.Instance).Should().Equal(ordered.Reverse());
        EvidencePositionComparer.Instance.Compare(ordered[0], ordered[0] with { CommitDigest = "not an ordering key" })
            .Should().Be(0);
        FluentActions.Invoking(() => EvidencePositionComparer.Instance.Compare(null, ordered[0]))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => EvidencePositionComparer.Instance.Compare(ordered[0], null))
            .Should().Throw<ArgumentNullException>();
    }
}
