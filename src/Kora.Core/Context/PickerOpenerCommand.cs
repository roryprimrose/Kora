namespace Kora.Core.Context;

public sealed record PickerOpenerCommand(PickerOpenerCommand.Operation? Action)
{
    public enum Operation { AttachFile, ExportAnswer, ExportEvidence, RegisterSkillFolder, RegisterKnowledgeFolder }

    public static IEnumerable<string> FixedPhrases =>
        ["attach a file", "export this answer", "export evidence page", "register skill folder", "register knowledge folder"];

    public static PickerOpenerCommand? Parse(string normalized) => normalized switch
    {
        "attach a file" => new(Operation.AttachFile),
        "export this answer" => new(Operation.ExportAnswer),
        "export evidence page" => new(Operation.ExportEvidence),
        "register skill folder" => new(Operation.RegisterSkillFolder),
        "register knowledge folder" => new(Operation.RegisterKnowledgeFolder),
        _ when FixedPhrases.Any(phrase => normalized.StartsWith(phrase + " ", StringComparison.Ordinal)) => new(Action: null),
        _ => null,
    };
}
