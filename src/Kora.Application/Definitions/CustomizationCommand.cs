using Kora.Core.Artifacts;
using Kora.Core.Customizations;

namespace Kora.Application.Definitions;

public sealed record CustomizationCommand(string Operation, CustomizationKind? Kind = null, string? Name = null, string? Text = null)
{
    public Func<bool> IsCurrent { get; init; } = static () => false;
    public bool HasActivation { get; init; }
    public Func<bool>? ReviewContinuation { get; init; }

    private static readonly string[] EditorReferences =
        ["this editor", "this artifact", "this instruction", "this skill", "this agent", "this MCP server", "this prompt"];

    public static IReadOnlyList<string> DecisionPhrases { get; } = Array.AsReadOnly(new[]
    {
        "Read this exact source", "Authorize this exact hosted copy",
        "Retain and submit this one request", "Cancel selected hosted request",
        "Continue deletion", "Delete exact owned file", "Delete instruction file", "Continue to separate save confirmation",
        "Save disabled and excluded", "Save new skill", "Save", "Register and enable exact original", "Withdraw and clear", "Cancel customization review",
        "Discard", "Cancel", "Save my changes", "Discard my changes", "Continue", "Confirm save", "Confirm delete",
        "Rename", "Finish rename", "Update from saved file", "Read exact shared skill", "Show selected HTTPS entry",
        "Keep draft", "Rebase complete draft", "Discard and reload",
        "Interpret editor intent", "Send for local authoring", "Use proposed draft",
    });

    private static readonly (string Phrase, string Operation)[] InstructionRoutes =
    [
        ("register this instruction original", "RegisterInstructionOriginal"),
        ("withdraw this instruction registration", "WithdrawInstructionOriginal"),
        ("save this instruction original", "SaveInstructionOriginal"),
    ];
    private static readonly (string Singular, string Plural, CustomizationKind Kind)[] Kinds =
    [
        ("skill", "skills", CustomizationKind.Skill), ("instruction", "instructions", CustomizationKind.Instruction),
        ("agent", "agents", CustomizationKind.Agent), ("MCP server", "MCP servers", CustomizationKind.McpServer),
        ("prompt", "prompts", CustomizationKind.Prompt),
    ];
    private const string SaveMcp = "save this MCP server";
    private const string SaveAdaptation = "save skill adaptation";
    private const string DeleteSelected = "delete selected owned definition";
    private static readonly string[] ListPhrases = ["customizations", "show customizations", "open customizations"];

    public static IReadOnlyList<string> FixedPhrases { get; } = Array.AsReadOnly(
        InstructionRoutes.Select(route => route.Phrase)
            .Concat([SaveMcp, SaveAdaptation, DeleteSelected])
            .Concat(ListPhrases)
            .Concat(Kinds.SelectMany(kind => new[] { "show " + kind.Plural, "show my " + kind.Plural }
                .Concat(CreatePrefixes(kind.Singular)))).ToArray());

    private static string[] CreatePrefixes(string singular) =>
        ["add a " + singular, "add an " + singular, "create a " + singular, "create an " + singular];

    public static bool ReferencesEditor(string input) =>
        EditorReferences.Any(phrase => input.Contains(phrase, StringComparison.OrdinalIgnoreCase));

    public static CustomizationCommand? Parse(string input, string assistantName)
    {
        var text = ArtifactCommandRouter.RemoveActivationPrefix(input.Trim(), assistantName);
        foreach (var choice in DecisionPhrases)
        {
            if (text.Equals(choice, StringComparison.OrdinalIgnoreCase))
            { return new("HostedDecision", Text: choice) { HasActivation = !string.Equals(text, input.Trim(), StringComparison.Ordinal) }; }
        }
        foreach (var (phrase, operation) in InstructionRoutes)
        {
            if (text.Equals(phrase, StringComparison.OrdinalIgnoreCase))
            { return new(operation, CustomizationKind.Instruction) { HasActivation = !string.Equals(text, input.Trim(), StringComparison.Ordinal) }; }
        }
        if (text.Equals(SaveMcp, StringComparison.OrdinalIgnoreCase))
        { return new("SaveMcpServer", CustomizationKind.McpServer) { HasActivation = !string.Equals(text, input.Trim(), StringComparison.Ordinal) }; }
        const string adaptation = "create kora adaptation ";
        if (text.StartsWith(adaptation, StringComparison.OrdinalIgnoreCase) && text.Length > adaptation.Length)
        { return new("Adapt", CustomizationKind.Skill, text[adaptation.Length..].Trim()); }
        if (text.Equals(SaveAdaptation, StringComparison.OrdinalIgnoreCase))
        { return new("SaveAdaptation", CustomizationKind.Skill) { HasActivation = !string.Equals(text, input.Trim(), StringComparison.Ordinal) }; }
        if (text.Equals(DeleteSelected, StringComparison.OrdinalIgnoreCase))
        { return new("Delete") { HasActivation = !string.Equals(text, input.Trim(), StringComparison.Ordinal) }; }
        if (ListPhrases.Contains(text, StringComparer.OrdinalIgnoreCase))
        { return new("List"); }
        foreach (var (singular, plural, kind) in Kinds)
        {
            if (text.Equals("show " + plural, StringComparison.OrdinalIgnoreCase)
                || text.Equals("show my " + plural, StringComparison.OrdinalIgnoreCase))
            { return new("List", kind); }
            foreach (var (prefix, operation) in new[]
            { ("show me ", "Select"), ("show ", "Select"), ("edit ", "Select"), ("disable ", "Disable"), ("enable ", "Enable") })
            {
                var suffix = " " + singular;
                if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    && text.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && text.Length > prefix.Length + suffix.Length)
                { return new(operation, kind, text[prefix.Length..^suffix.Length].Trim())
                    { HasActivation = !string.Equals(text, input.Trim(), StringComparison.Ordinal) }; }
            }

            foreach (var prefix in CreatePrefixes(singular))
            {
                if (text.Equals(prefix, StringComparison.OrdinalIgnoreCase))
                { return new("Create", kind) { HasActivation = !string.Equals(text, input.Trim(), StringComparison.Ordinal) }; }
                if (text.StartsWith(prefix + " named ", StringComparison.OrdinalIgnoreCase))
                { return new("Create", kind, text[(prefix.Length + 7)..].Trim())
                    { HasActivation = !string.Equals(text, input.Trim(), StringComparison.Ordinal) }; }
                if (text.StartsWith(prefix + " that ", StringComparison.OrdinalIgnoreCase))
                { return new("Create", kind, Text: text[(prefix.Length + 1)..])
                    { HasActivation = !string.Equals(text, input.Trim(), StringComparison.Ordinal) }; }
            }
        }
        const string refine = "refine this artifact ";
        if (text.StartsWith(refine, StringComparison.OrdinalIgnoreCase) && text.Length > refine.Length)
        { return new("Refine", Text: text[refine.Length..]); }
        return null;
    }
}
