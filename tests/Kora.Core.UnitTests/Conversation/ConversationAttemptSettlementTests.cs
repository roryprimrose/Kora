using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora.Core.UnitTests.Conversation;

public sealed class ConversationAttemptSettlementTests
{
    private static ModelTurnProvenance Execution() =>
        new(new(Guid.NewGuid()), HostRequest.Create(RequestOrigin.LocalUi), ModelProviderSelection.OllamaCandidate);

    [Theory]
    [InlineData("execution")]
    [InlineData("request")]
    [InlineData("generation")]
    [InlineData("revision")]
    [InlineData("run")]
    [InlineData("effects")]
    [InlineData("turn")]
    public void MalformedSettlementCannotSupplyHistoricalCleanupEvidence(string fault)
    {
        var execution = Execution();
        var valid = new ConversationAttemptSettlement(execution, new(1), new(3), Guid.NewGuid(),
            ConversationAttemptEffects.NoConsequentialDispatch);
        valid.Validate();
        var invalid = fault switch
        {
            "execution" => valid with { Execution = null! },
            "request" => valid with { Execution = execution with { Request = null! } },
            "generation" => valid with { Generation = default },
            "revision" => valid with { TerminalRevision = new(2) },
            "run" => valid with { Run = Guid.Empty },
            "effects" => valid with { Effects = (ConversationAttemptEffects)99 },
            _ => valid with { Execution = execution with { Turn = default } },
        };
        invalid.Invoking(value => value.Validate()).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("execution")]
    [InlineData("generation")]
    [InlineData("different-revision")]
    [InlineData("nondispatch-revision")]
    [InlineData("effects")]
    [InlineData("retired")]
    public void JoinProofCannotBeMovedToAnotherAttemptOrUsedAfterItsOwnerRetires(string fault)
    {
        var execution = Execution();
        var revision = fault is "nondispatch-revision" ? new HostRevision(3) : new(2);
        var proof = new ConversationAttemptJoinProof(execution, new(1), revision,
            fault is "effects" ? (ConversationAttemptEffects)99 : ConversationAttemptEffects.NoConsequentialDispatch,
            () => fault is not "retired");
        var require = () => proof.Require(fault is "execution" ? Execution() : execution,
            fault is "generation" ? new(2) : new(1), fault is "different-revision" ? new(3) : revision);
        require.Should().Throw<InvalidOperationException>();
        new ConversationAttemptJoinProof(execution, new(1), new(2), ConversationAttemptEffects.NoConsequentialDispatch, static () => true)
            .Require(execution, new(1), new(2));
    }
}
