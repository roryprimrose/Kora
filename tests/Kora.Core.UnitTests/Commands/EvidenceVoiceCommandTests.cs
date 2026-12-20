using AwesomeAssertions;
using Kora.Core.Commands;
using EvidenceVoiceOperation = Kora.Core.Commands.EvidenceVoiceCommand.OperationKind;

namespace Kora.Core.UnitTests.Commands;

public sealed class EvidenceVoiceCommandTests
{
    [Theory]
    [InlineData("search evidence log", EvidenceVoiceOperation.Search)]
    [InlineData("next evidence page", EvidenceVoiceOperation.Next)]
    [InlineData("read request audit", EvidenceVoiceOperation.RequestAudit)]
    [InlineData("next request audit page", EvidenceVoiceOperation.RequestAuditNext)]
    public void CurrentNameAndLiteralArePreserved(string phrase, EvidenceVoiceOperation operation)
    {
        EvidenceVoiceCommand.FixedPhrases.Should().Contain(alias => phrase.StartsWith(alias, StringComparison.Ordinal));
        var command = EvidenceVoiceCommand.Parse("Nova, " + phrase, "Nova")!;
        command.Operation.Should().Be(operation);
        command.IsActivated.Should().BeTrue();
        command.Question.Should().BeNull();
        command.ToString().Should().Be(nameof(EvidenceVoiceCommand));
        EvidenceVoiceCommand.Parse(phrase, "Nova")!.IsActivated.Should().BeFalse();
    }

    [Theory]
    [InlineData("evidence question")]
    [InlineData("evidence question !!!")]
    [InlineData("evidence question \ufffe")]
    [InlineData("evidence question \ud800")]
    [InlineData("evidence question question\nnext")]
    [InlineData("confirm evidence answer now")]
    [InlineData("next evidence page ")]
    [InlineData("search evidence")]
    [InlineData("read request audit now")]
    [InlineData("next request audit")]
    [InlineData("next request audit page ")]
    [InlineData("read request audit\n")]
    public void ReservedMalformedInputNeverFallsThrough(string phrase) =>
        EvidenceVoiceCommand.Parse("Nova, " + phrase, "Nova")!.Operation.Should().Be(EvidenceVoiceOperation.Invalid);

    [Theory]
    [InlineData("evidence question private question")]
    [InlineData("confirm evidence answer")]
    [InlineData("cancel evidence answer")]
    public void RetiredAnswersAreReservedButNeverAdmittedOrAdvertised(string phrase)
    {
        var command = EvidenceVoiceCommand.Parse("Nova, " + phrase, "Nova")!;
        command.Operation.Should().Be(EvidenceVoiceOperation.Invalid);
        command.Question.Should().BeNull();
        EvidenceVoiceCommand.FixedPhrases.Should().NotContain(alias => phrase.StartsWith(alias, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("Echo, search evidence log")]
    public void UnrelatedOrOldNameInputIsNotActivated(string text) =>
        EvidenceVoiceCommand.Parse(text, "Nova").Should().BeNull();
}
