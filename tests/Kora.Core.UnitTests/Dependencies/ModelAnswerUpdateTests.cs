using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora.Core.UnitTests.Dependencies;

public sealed class ModelAnswerUpdateTests
{
    [Theory]
    [InlineData(" ")]
    [InlineData("answer\r\n\t\U0001F642")]
    public void ProvisionalAnswerAcceptsDecodedTextWithoutClaimingFinalCompleteness(string text)
    {
        var update = new ModelAnswerUpdate(Provenance(), text);
        update.Invoking(value => value.Validate()).Should().NotThrow();
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("text\0")]
    public void ProvisionalAnswerRejectsInvalidDecodedText(string? text)
    {
        new ModelAnswerUpdate(Provenance(), text!).Invoking(value => value.Validate())
            .Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void ProvisionalAnswerRejectsUnpairedSurrogateWithoutTestDataSerialization()
    {
        new ModelAnswerUpdate(Provenance(), new string('\uD800', 1)).Invoking(value => value.Validate())
            .Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ProvisionalAnswerEnforcesExactInclusiveUtf8Limit(int extra)
    {
        var update = new ModelAnswerUpdate(Provenance(), new string('x', ConversationResponse.MaximumAnswerUtf8Bytes + extra));
        var validate = () => update.Validate();
        if (extra == 0) { validate.Should().NotThrow(); }
        else { validate.Should().Throw<InvalidDataException>(); }
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(0, true, true)]
    [InlineData(1, false, true)]
    public void ProvisionalAnswerSegmentIsBoundedByTheToolRoundLimit(int offset, bool valid, bool fromMaximum = false)
    {
        var segment = (fromMaximum ? ModelToolProtocol.MaximumRounds : 0) + offset;
        var validate = () => new ModelAnswerUpdate(Provenance(), "answer") { Segment = segment }.Validate();
        if (valid) { validate.Should().NotThrow(); }
        else { validate.Should().Throw<InvalidDataException>().WithMessage("Invalid provisional answer segment."); }
    }

    [Theory]
    [InlineData(0, "first", true)]
    [InlineData(0, "first answer", true)]
    [InlineData(0, "replacement", false)]
    [InlineData(1, "replacement", true)]
    [InlineData(2, "f", true)]
    public void ProvisionalAnswerExtendsItsSegmentOrExplicitlyResetsInALaterSegment(int segment, string answer, bool follows)
    {
        var provenance = Provenance();
        var previous = new ModelAnswerUpdate(provenance, "first") { Segment = 0 };
        new ModelAnswerUpdate(provenance, answer) { Segment = segment }.Follows(previous).Should().Be(follows);
    }

    [Fact]
    public void ProvisionalAnswerSegmentsNeverDecreaseAndTheFirstSnapshotFollowsNothing()
    {
        var provenance = Provenance();
        var later = new ModelAnswerUpdate(provenance, "reset answer") { Segment = 2 };
        new ModelAnswerUpdate(provenance, "reset answer and more") { Segment = 1 }.Follows(later).Should().BeFalse();
        new ModelAnswerUpdate(provenance, "any") { Segment = 3 }.Follows(null).Should().BeTrue();
    }

    private static ModelTurnProvenance Provenance() =>
        new(new(Guid.NewGuid()), HostRequest.Create(RequestOrigin.LocalUi), ModelProviderSelection.OllamaCandidate);
}
