using Kora.Core.Authorization.FileAccess;
using Kora.Core.Configuration;

namespace Kora.Core.Commands;

/// <summary>
/// A spoken or typed answer to the one current file-access card. A recognized command with a malformed
/// suffix yields no decision, so it is refused rather than reinterpreted.
/// </summary>
public sealed record FileAccessSpokenReply(FileAccessDecision? Decision, FileAccessSpokenScope Scope = FileAccessSpokenScope.Target,
    bool ChooseAnotherFolder = false)
{
    public static IReadOnlyList<string> FixedPhrases { get; } =
    [
        "allow once", "allow for this session", "allow always", "never allow", "deny",
        "for the parent folder", "for the selected folder", "choose another folder",
    ];

    public static FileAccessSpokenReply? Parse(string input, string assistantName)
    {
        ArgumentNullException.ThrowIfNull(input);
        var text = input.Trim().TrimEnd('.', '?', '!').TrimEnd();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ','); }
        var lower = text.ToLowerInvariant();
        var deny = string.Equals(lower, "deny", StringComparison.Ordinal);
        var choose = string.Equals(lower, "choose another folder", StringComparison.Ordinal);
        if (!lower.StartsWith("allow", StringComparison.Ordinal) && !lower.StartsWith("never allow", StringComparison.Ordinal)
            && !lower.StartsWith("deny ", StringComparison.Ordinal) && !deny && !choose)
        { return null; }
        if (input.Length > 1024 || input.Any(char.IsControl)) { return new(Decision: null); }
        if (choose) { return new(Decision: null, ChooseAnotherFolder: true); }
        if (deny) { return new(FileAccessDecision.Deny); }
        var scope = FileAccessSpokenScope.Target;
        foreach (var (suffix, value) in Suffixes)
        {
            if (lower.EndsWith(suffix, StringComparison.Ordinal))
            {
                lower = lower[..^suffix.Length];
                scope = value;
                break;
            }
        }
        FileAccessDecision? decision = lower switch
        {
            "allow once" => FileAccessDecision.AllowOnce,
            "allow for this session" => FileAccessDecision.AllowSession,
            "allow always" => FileAccessDecision.AllowAlways,
            "never allow" => FileAccessDecision.NeverAllow,
            _ => null,
        };
        return decision is null ? new(Decision: null) : new(decision, scope);
    }

    private static readonly (string Suffix, FileAccessSpokenScope Scope)[] Suffixes =
    [
        (" for the parent folder", FileAccessSpokenScope.ParentFolder),
        (" for the selected folder", FileAccessSpokenScope.SelectedFolder),
    ];
}
