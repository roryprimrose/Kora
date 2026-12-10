using AwesomeAssertions;
using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class GrantVoiceCommandTests
{
    [Theory]
    [InlineData("Kora, grant revocation review", GrantVoiceCommand.Operation.Review)]
    [InlineData("Nova grant revocation confirm.", GrantVoiceCommand.Operation.Confirm)]
    [InlineData(" grant revocation cancel! ", GrantVoiceCommand.Operation.Cancel)]
    [InlineData("Kora, grant history read", GrantVoiceCommand.Operation.HistoryRead)]
    [InlineData("Nova grant history next.", GrantVoiceCommand.Operation.HistoryNext)]
    [InlineData("Kora, grant batch revocation review", GrantVoiceCommand.Operation.BatchReview)]
    [InlineData("Nova grant batch revocation confirm.", GrantVoiceCommand.Operation.BatchConfirm)]
    [InlineData(" grant batch revocation cancel! ", GrantVoiceCommand.Operation.BatchCancel)]
    [InlineData("Kora, file access rule removal review", GrantVoiceCommand.Operation.FileReview)]
    [InlineData("Nova file access rule removal confirm.", GrantVoiceCommand.Operation.FileConfirm)]
    [InlineData(" file access rule removal cancel! ", GrantVoiceCommand.Operation.FileCancel)]
    [InlineData("Kora, file access rule batch removal review", GrantVoiceCommand.Operation.FileBatchReview)]
    [InlineData("Nova file access rule batch removal confirm.", GrantVoiceCommand.Operation.FileBatchConfirm)]
    [InlineData(" file access rule batch removal cancel! ", GrantVoiceCommand.Operation.FileBatchCancel)]
    public void ExactGrantPhrasesParseWithoutModelChangePrefixes(string text, GrantVoiceCommand.Operation operation) =>
        GrantVoiceCommand.Parse(text, "Nova")!.Action.Should().Be(operation);

    [Theory]
    [InlineData("")]
    [InlineData("Kora")]
    [InlineData("use this chat to grant revocation review")]
    [InlineData("make this chat grant revocation confirm")]
    [InlineData("switch this chat to grant revocation cancel")]
    [InlineData("session source open 00000000-0000-0000-0000-000000000001")]
    public void OtherGrammarIsNotCaptured(string text) =>
        GrantVoiceCommand.Parse(text, "Kora").Should().BeNull();

    [Theory]
    [InlineData("grant revocation")]
    [InlineData("grant revocation confirm all")]
    [InlineData("grant revocation review\t")]
    [InlineData("grant history")]
    [InlineData("grant history read all")]
    [InlineData("grant history next\t")]
    [InlineData("grant batch revocation")]
    [InlineData("grant batch revocation confirm all")]
    [InlineData("grant batch revocation review\t")]
    [InlineData("file access rule removal confirm all")]
    [InlineData("file access rule batch removal confirm all")]
    [InlineData("file access rule removal review\t")]
    public void MalformedFamilyIsReservedButCannotConfirm(string text) =>
        GrantVoiceCommand.Parse(text, "Kora")!.Action.Should().BeNull();

    [Fact]
    public void OversizedFamilyIsRefused() =>
        GrantVoiceCommand.Parse("grant revocation " + new string('x', 1024), "Kora")!.Action.Should().BeNull();
}
