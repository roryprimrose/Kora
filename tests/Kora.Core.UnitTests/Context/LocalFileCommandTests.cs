using AwesomeAssertions;
using Kora.Core.Context;

namespace Kora.Core.UnitTests.Context;

public sealed class LocalFileCommandTests
{
    [Theory]
    [InlineData("confirm file read", LocalFileOperation.ConfirmRead)]
    [InlineData("confirm folder read", LocalFileOperation.ConfirmFolderRead)]
    [InlineData("cancel file read", LocalFileOperation.CancelRead)]
    [InlineData("confirm file read now", LocalFileOperation.Invalid)]
    [InlineData("confirm folder read 123", LocalFileOperation.Invalid)]
    [InlineData("cancel file read C:\\private.txt", LocalFileOperation.Invalid)]
    public void ReadConfirmationReservesOnlyExactPhrases(string input, LocalFileOperation operation) =>
        LocalFileCommand.Parse(input)!.Operation.Should().Be(operation);

    [Theory]
    [InlineData("search file ", false)]
    [InlineData("Kora, SEARCH FILE ", false)]
    [InlineData("Nova search folder ", true)]
    public void SearchPreservesExactOriginalQuery(string prefix, bool folder)
    {
        const string query = " PrIvAtE e\u0301界🙂 + \"Quoted\" -- path\\no-action  ";
        var command = LocalFileCommand.ParseSearch(prefix + query, "Nova")!;
        command.Operation.Should().Be(LocalFileOperation.Inspect);
        command.Query.Should().Be(query);
        command.IsFolder.Should().Be(folder);
        command.ToString().Should().NotContain(query);
    }

    [Theory]
    [InlineData("")]
    [InlineData("search file")]
    [InlineData("search folder")]
    [InlineData("inspect file private")]
    [InlineData("search filename private")]
    [InlineData("search folders private")]
    [InlineData("find text private")]
    public void SearchDoesNotCaptureOtherGrammar(string input) =>
        LocalFileCommand.ParseSearch(input, "Kora").Should().BeNull();

    [Theory]
    [InlineData("search file ")]
    [InlineData("search file !!!")]
    [InlineData("search file private\ntext")]
    [InlineData("search file private\u202etext")]
    [InlineData("search file \ud800")]
    [InlineData("search file\tprivate")]
    public void MalformedReservedSearchRefusesWithoutNormalizedFallback(string input) =>
        LocalFileCommand.ParseSearch(input, "Kora")!.Operation.Should().Be(LocalFileOperation.Invalid);

    [Theory]
    [InlineData(256, 512, true)]
    [InlineData(257, 512, false)]
    [InlineData(256, 513, false)]
    public void SearchEnforcesBothExactEncodedLimits(int characters, int bytes, bool admitted)
    {
        var query = bytes == 513 ? new string('界', 171) : string.Join(' ', Enumerable.Repeat("界", 128));
        query = bytes == 513 ? query : query.PadRight(characters);
        var command = LocalFileCommand.ParseSearch("search folder " + query, "Kora")!;
        command.Operation.Should().Be(admitted ? LocalFileOperation.Inspect : LocalFileOperation.Invalid);
    }
}
