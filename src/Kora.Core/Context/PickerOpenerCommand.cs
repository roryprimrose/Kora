namespace Kora.Core.Context;

public sealed record PickerOpenerCommand(PickerOpenerCommand.Operation? Action)
{
    public enum Operation { AttachFile, ExportAnswer, RegisterSkillFolder = 3, RegisterKnowledgeFolder }

    public static IEnumerable<string> FixedPhrases =>
        ["attach a file", "export this answer", "register skill folder", "register knowledge folder"];

    public static PickerOpenerCommand? Parse(string normalized) => normalized switch
    {
        "attach a file" => new(Operation.AttachFile),
        "export this answer" => new(Operation.ExportAnswer),
        // Keep the retired command out of fallback routing without advertising or opening a picker.
        "export evidence page" => new(Action: null),
        _ when normalized.StartsWith("export evidence page ", StringComparison.Ordinal) => new(Action: null),
        "register skill folder" => new(Operation.RegisterSkillFolder),
        "register knowledge folder" => new(Operation.RegisterKnowledgeFolder),
        _ when FixedPhrases.Any(phrase => normalized.StartsWith(phrase + " ", StringComparison.Ordinal)) => new(Action: null),
        _ => null,
    };
}
