using AwesomeAssertions;
using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class ProviderHandoffVoiceCommandTests
{
    [Theory]
    [InlineData("Nova, review provider handoff", ProviderHandoffVoiceCommand.OperationKind.Review, true)]
    [InlineData("confirm provider handoff", ProviderHandoffVoiceCommand.OperationKind.Confirm, false)]
    [InlineData("NOVA, DECLINE PROVIDER HANDOFF", ProviderHandoffVoiceCommand.OperationKind.Decline, true)]
    [InlineData("Nova, remove handoff evidence 1, 3", ProviderHandoffVoiceCommand.OperationKind.Remove, true)]
    public void ParseRetainsExactOperationAndActivation(string input, ProviderHandoffVoiceCommand.OperationKind operation, bool activated)
    {
        var result = ProviderHandoffVoiceCommand.Parse(input, "Nova")!;
        result.Operation.Should().Be(operation);
        result.IsActivated.Should().Be(activated);
        result.ToString().Should().Be(nameof(ProviderHandoffVoiceCommand));
        if (operation == ProviderHandoffVoiceCommand.OperationKind.Remove) { result.Evidence.Should().Equal(1, 3); }
        else { result.Evidence.Should().BeEmpty(); }
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("yes")]
    [InlineData("approve all")]
    [InlineData("review memory suggestion")]
    public void ParseDoesNotClaimOtherCommands(string input) =>
        ProviderHandoffVoiceCommand.Parse(input, "Kora").Should().BeNull();

    [Theory]
    [InlineData("confirm provider handoff now")]
    [InlineData("review provider handoff\n")]
    [InlineData("remove handoff evidence")]
    [InlineData("remove handoff evidence 0")]
    [InlineData("remove handoff evidence 999999999999999999999999")]
    [InlineData("remove handoff evidence 33")]
    [InlineData("remove handoff evidence 1,1")]
    [InlineData("remove handoff evidence 1,")]
    [InlineData("remove handoff evidence +1")]
    [InlineData("remove handoff evidence one")]
    public void ParseReservesMalformedCommandsWithoutDecision(string input) =>
        ProviderHandoffVoiceCommand.Parse("Kora, " + input, "Kora")!.Operation.Should().Be(ProviderHandoffVoiceCommand.OperationKind.Invalid);

    [Fact]
    public void ParseRejectsMoreEvidenceNumbersThanTheCurrentEnvelopeCanContain()
    {
        var numbers = string.Join(",", Enumerable.Range(1, Kora.Core.Dependencies.ModelContextEnvelope.MaximumEvidenceItems + 1));
        ProviderHandoffVoiceCommand.Parse("Kora, remove handoff evidence " + numbers, "Kora")!
            .Operation.Should().Be(ProviderHandoffVoiceCommand.OperationKind.Invalid);
    }
}
