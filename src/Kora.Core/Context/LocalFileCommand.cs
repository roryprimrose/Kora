using Kora.Core.Configuration;
using System.Globalization;

namespace Kora.Core.Context;

public sealed record LocalFileCommand(LocalFileOperation Operation)
{
    public string? Query { get; private init; }
    public bool IsFolder { get; private init; }
    public IReadOnlyList<int>? ExcerptNumbers { get; private init; }
    public override string ToString() => nameof(LocalFileCommand);

    public static IEnumerable<string> FixedPhrases => ["preview file", "clear file preview", "search file", "inspect file",
        "preview folder", "clear folder preview", "search folder", "inspect folder", "refresh file", "refresh folder", "answer file",
        "confirm file read", "confirm folder read", "cancel file read", "confirm file answer", "cancel file answer",
        "confirm folder answer", "cancel folder answer"];

    public static LocalFileCommand? Parse(string normalized) => normalized switch
    {
        "preview file" => new(LocalFileOperation.Select),
        "preview folder" => new(LocalFileOperation.SelectFolder),
        "answer file" => new(LocalFileOperation.Answer),
        "confirm file answer" => new(LocalFileOperation.ConfirmAnswer),
        "cancel file answer" => new(LocalFileOperation.CancelAnswer),
        "confirm folder answer" => new(LocalFileOperation.ConfirmFolderAnswer),
        "cancel folder answer" => new(LocalFileOperation.CancelFolderAnswer),
        "refresh file" => new(LocalFileOperation.Refresh),
        "refresh folder" => new(LocalFileOperation.RefreshFolder),
        "confirm file read" => new(LocalFileOperation.ConfirmRead),
        "confirm folder read" => new(LocalFileOperation.ConfirmFolderRead),
        "cancel file read" => new(LocalFileOperation.CancelRead),
        "clear file preview" or "clear folder preview" => new(LocalFileOperation.Clear),
        "search file" or "inspect file" or "search folder" or "inspect folder" => new(LocalFileOperation.Inspect),
        _ when normalized.StartsWith("search file ", StringComparison.Ordinal)
            || normalized.StartsWith("search folder ", StringComparison.Ordinal)
            || normalized.StartsWith("inspect file ", StringComparison.Ordinal)
            || normalized.StartsWith("inspect folder ", StringComparison.Ordinal)
            || normalized.StartsWith("preview folder ", StringComparison.Ordinal)
            || normalized.StartsWith("refresh file", StringComparison.Ordinal)
            || normalized.StartsWith("answer file ", StringComparison.Ordinal)
            || normalized.StartsWith("confirm file answer", StringComparison.Ordinal)
            || normalized.StartsWith("cancel file answer", StringComparison.Ordinal)
            || normalized.StartsWith("answer folder question", StringComparison.Ordinal)
            || normalized.StartsWith("choose folder excerpts", StringComparison.Ordinal)
            || normalized.StartsWith("confirm folder answer", StringComparison.Ordinal)
            || normalized.StartsWith("cancel folder answer", StringComparison.Ordinal)
            || normalized.StartsWith("confirm file read", StringComparison.Ordinal)
            || normalized.StartsWith("confirm folder read", StringComparison.Ordinal)
            || normalized.StartsWith("cancel file read", StringComparison.Ordinal)
            || normalized.StartsWith("refresh folder", StringComparison.Ordinal) => new(LocalFileOperation.Invalid),
        _ => null,
    };

    public static LocalFileCommand? ParseSearch(string input, string assistantName)
    {
        var text = input.TrimStart();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (text[name.Length] == ',' || char.IsWhiteSpace(text[name.Length])))
        { text = text[name.Length..].TrimStart(' ', ',', '\t'); }
        const string folderAnswerPrefix = "answer folder question";
        if (text.StartsWith(folderAnswerPrefix, StringComparison.OrdinalIgnoreCase)
            && (text.Length == folderAnswerPrefix.Length || char.IsWhiteSpace(text[folderAnswerPrefix.Length])))
        {
            var question = text.Length > folderAnswerPrefix.Length && text[folderAnswerPrefix.Length] == ' '
                ? text[(folderAnswerPrefix.Length + 1)..] : string.Empty;
            return new(LocalFileOperation.FolderAnswerQuestion) { Query = ParseQuery(question, true).Query };
        }
        const string choosePrefix = "choose folder excerpts";
        if (text.StartsWith(choosePrefix, StringComparison.OrdinalIgnoreCase)
            && (text.Length == choosePrefix.Length || char.IsWhiteSpace(text[choosePrefix.Length])))
        {
            var numbers = text.Length > choosePrefix.Length && text[choosePrefix.Length] == ' '
                ? text[(choosePrefix.Length + 1)..] : string.Empty;
            var parts = numbers.Split(',');
            var chosen = new List<int>();
            if (parts.Length <= LocalFileRetrievalPolicy.MaximumCitations)
            {
                foreach (var part in parts)
                {
                    if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                        || number < 1 || number > LocalFileRetrievalPolicy.MaximumCitations || chosen.Contains(number))
                    { return new(LocalFileOperation.ChooseFolderExcerpts); }
                    chosen.Add(number);
                }
                return new(LocalFileOperation.ChooseFolderExcerpts) { ExcerptNumbers = chosen.AsReadOnly() };
            }
            return new(LocalFileOperation.ChooseFolderExcerpts);
        }
        const string answerPrefix = "answer file question";
        if (text.StartsWith(answerPrefix, StringComparison.OrdinalIgnoreCase)
            && (text.Length == answerPrefix.Length || char.IsWhiteSpace(text[answerPrefix.Length])))
        {
            var question = text.Length > answerPrefix.Length && text[answerPrefix.Length] == ' '
                ? text[(answerPrefix.Length + 1)..] : string.Empty;
            var parsed = ParseQuery(question, false);
            return new(LocalFileOperation.AnswerQuestion) { Query = parsed.Query };
        }
        var folder = text.StartsWith("search folder", StringComparison.OrdinalIgnoreCase);
        var prefix = folder ? "search folder" : "search file";
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || text.Length == prefix.Length
            || !char.IsWhiteSpace(text[prefix.Length])) { return null; }
        return text[prefix.Length] == ' ' ? ParseQuery(text[(prefix.Length + 1)..], folder)
            : new(LocalFileOperation.Invalid);
    }

    private static LocalFileCommand ParseQuery(string query, bool folder)
    {
        try { LiteralMetadataQuery.Validate(query); }
        catch (InvalidDataException) { return new(LocalFileOperation.Invalid); }
        return LocalFileRetrievalPolicy.TryQuery(query, out _)
            ? new(LocalFileOperation.Inspect) { Query = query, IsFolder = folder }
            : new(LocalFileOperation.Invalid);
    }
}
