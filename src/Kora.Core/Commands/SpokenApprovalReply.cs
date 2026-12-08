using Kora.Core.Configuration;

namespace Kora.Core.Commands;

public sealed record SpokenApprovalReply(SpokenApprovalReply.Operation? Decision)
{
    public enum Operation
    {
        Once,
        Session,
        Always,
        Deny,
        Explain,
        Return,
    }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["approve once", "approve for session", "approve always", "deny"];

    public static IReadOnlyList<string> ExplanationPhrases { get; } =
        ["why does it need approval", "why is this allowed", "return to same approval"];

    public static SpokenApprovalReply? Parse(string input, string assistantName)
    {
        var text = input.Trim().TrimEnd('.', '?', '!').TrimEnd();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        var activated = text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ',');
        if (activated)
        { text = text[name.Length..].TrimStart(' ', ','); }
        if (activated && ExplanationPhrases.Contains(text, StringComparer.OrdinalIgnoreCase)
            && input.Length <= 1024 && !input.Any(char.IsControl))
        { return new(text.Equals("return to same approval", StringComparison.OrdinalIgnoreCase) ? Operation.Return : Operation.Explain); }
        if (!text.StartsWith("approve", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(text, "deny", StringComparison.OrdinalIgnoreCase))
        { return null; }
        if (input.Length > 1024 || input.Any(char.IsControl)) { return new(Decision: null); }
        return text.ToLowerInvariant() switch
        {
            "approve once" => new(Operation.Once),
            "approve for session" => new(Operation.Session),
            "approve always" => new(Operation.Always),
            "deny" => new(Operation.Deny),
            _ => new(Decision: null),
        };
    }
}
