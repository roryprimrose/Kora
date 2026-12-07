using AwesomeAssertions;
using Kora.Core.Context;

namespace Kora.Core.UnitTests.Context;

public sealed class LocalFileCommandTests
{
    [Theory]
    [InlineData("confirm folder answer", LocalFileOperation.ConfirmFolderAnswer)]
    [InlineData("cancel folder answer", LocalFileOperation.CancelFolderAnswer)]
    [InlineData("confirm folder answer now", LocalFileOperation.Invalid)]
    [InlineData("cancel folder answer please", LocalFileOperation.Invalid)]
    [InlineData("answer folder question private", LocalFileOperation.Invalid)]
    [InlineData("choose folder excerpts 1", LocalFileOperation.Invalid)]
    public void FolderAnswerReservesExactConfirmationAndLiteralDispatch(string text, LocalFileOperation operation) =>
        LocalFileCommand.Parse(text)!.Operation.Should().Be(operation);

    [Theory]
    [InlineData("answer folder question ")]
    [InlineData("Kora, ANSWER FOLDER QUESTION ")]
    public void FolderAnswerPreservesExactLiteralQuestion(string prefix)
    {
        const string literal = "  PrIvAtE e\u0301界 + \"quoted\" -- path\\text?  ";
        var command = LocalFileCommand.ParseSearch(prefix + literal, "Kora")!;
        command.Operation.Should().Be(LocalFileOperation.FolderAnswerQuestion);
        command.Query.Should().Be(literal);
        command.ToString().Should().NotContain(literal);
    }

    [Theory]
    [InlineData("answer folder question")]
    [InlineData("answer folder question ")]
    [InlineData("answer folder question !!!")]
    [InlineData("answer folder question private\ntext")]
    [InlineData("answer folder question\tprivate")]
    public void InvalidFolderQuestionNeverFallsThroughToNormalizedDispatch(string text)
    {
        var command = LocalFileCommand.ParseSearch(text, "Kora")!;
        command.Operation.Should().Be(LocalFileOperation.FolderAnswerQuestion);
        command.Query.Should().BeNull();
    }

    [Theory]
    [InlineData(256, true)]
    [InlineData(257, false)]
    public void FolderQuestionUsesSharedLiteralLimits(int length, bool valid) =>
        (LocalFileCommand.ParseSearch("answer folder question " + "a".PadRight(length), "Kora")!.Query is not null)
            .Should().Be(valid);

    [Theory]
    [InlineData("choose folder excerpts 1,3,8", true)]
    [InlineData("Kora, CHOOSE FOLDER EXCERPTS 8,1", true)]
    [InlineData("choose folder excerpts", false)]
    [InlineData("choose folder excerpts ", false)]
    [InlineData("choose folder excerpts\t1", false)]
    [InlineData("choose folder excerpts 0", false)]
    [InlineData("choose folder excerpts 9", false)]
    [InlineData("choose folder excerpts -1", false)]
    [InlineData("choose folder excerpts 1,1", false)]
    [InlineData("choose folder excerpts 1, 2", false)]
    [InlineData("choose folder excerpts 1,", false)]
    [InlineData("choose folder excerpts 1,2,3,4,5,6,7,8,1", false)]
    public void FolderChoiceAdmitsOnlyDistinctBoundedDisplayedNumbers(string text, bool valid)
    {
        var command = LocalFileCommand.ParseSearch(text, "Kora")!;
        command.Operation.Should().Be(LocalFileOperation.ChooseFolderExcerpts);
        (command.ExcerptNumbers is not null).Should().Be(valid);
        if (valid) { command.ExcerptNumbers!.Should().OnlyHaveUniqueItems(); }
    }

    [Theory]
    [InlineData("confirm file answer", LocalFileOperation.ConfirmAnswer)]
    [InlineData("cancel file answer", LocalFileOperation.CancelAnswer)]
    [InlineData("confirm file answer now", LocalFileOperation.Invalid)]
    [InlineData("cancel file answer please", LocalFileOperation.Invalid)]
    [InlineData("answer file question private", LocalFileOperation.Invalid)]
    public void AnswerConfirmationNeverAcceptsNormalizedQuestionOrExtraWords(string text, LocalFileOperation operation) =>
        LocalFileCommand.Parse(text)!.Operation.Should().Be(operation);

    [Theory]
    [InlineData("answer file question ")]
    [InlineData("Kora, ANSWER FILE QUESTION ")]
    public void AnswerPreservesLiteralQuestionWithoutNormalization(string prefix)
    {
        const string literal = "  PrIvAtE e\u0301界 + \"quoted\" -- path\\text?  ";
        var command = LocalFileCommand.ParseSearch(prefix + literal, "Kora")!;
        command.Operation.Should().Be(LocalFileOperation.AnswerQuestion);
        command.Query.Should().Be(literal);
        command.ToString().Should().NotContain(literal);
    }

    [Theory]
    [InlineData("answer file question")]
    [InlineData("answer file question ")]
    [InlineData("answer file question !!!")]
    [InlineData("answer file question private\ntext")]
    [InlineData("answer file question private\u202etext")]
    [InlineData("answer file question\tprivate")]
    public void InvalidLiteralAnswerCannotFallThroughToNormalizedDispatch(string text)
    {
        var command = LocalFileCommand.ParseSearch(text, "Kora")!;
        command.Operation.Should().Be(LocalFileOperation.AnswerQuestion);
        command.Query.Should().BeNull();
    }

    [Theory]
    [InlineData(256, true)]
    [InlineData(257, false)]
    public void LiteralAnswerEnforcesCharacterLimit(int length, bool valid) =>
        (LocalFileCommand.ParseSearch("answer file question " + "a".PadRight(length), "Kora")!.Query is not null)
            .Should().Be(valid);

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void LiteralAnswerEnforcesUtf8Limit(int extraBytes, bool valid) =>
        (LocalFileCommand.ParseSearch("answer file question "
            + new string('界', 56) + " " + new string('界', 56) + " " + new string('界', 58)
            + new string(' ', extraBytes), "Kora")!.Query is not null)
            .Should().Be(valid);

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
