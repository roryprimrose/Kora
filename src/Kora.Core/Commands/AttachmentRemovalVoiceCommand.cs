using Kora.Core.Configuration;

namespace Kora.Core.Commands;

public sealed record AttachmentRemovalVoiceCommand(AttachmentRemovalVoiceCommand.Operation? Action, Guid SessionId)
{
    private const string Family = "attachment removal";
    private const string Review = "review";
    private const string Confirm = "confirm";
    private const string Cancel = "cancel";
    private const string Selected = "selected";

    public static IReadOnlyList<string> FixedPhrases { get; } =
        Array.AsReadOnly(new[] { $"{Family} {Review} {Selected}", $"{Family} {Review}", $"{Family} {Confirm}", $"{Family} {Cancel}" });

    public bool UseSelectedTarget { get; init; }
    public enum Operation { Review, Confirm, Cancel }

    public static AttachmentRemovalVoiceCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim().TrimEnd('.', '?', '!').TrimEnd();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ','); }
        if (!text.StartsWith(Family, StringComparison.OrdinalIgnoreCase)) { return null; }
        if (input.Length > 1024 || input.Any(char.IsControl)) { return new(null, Guid.Empty); }
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 4 && string.Equals(parts[1], "removal", StringComparison.OrdinalIgnoreCase)
            && string.Equals(parts[2], Review, StringComparison.OrdinalIgnoreCase)
            && string.Equals(parts[3], Selected, StringComparison.OrdinalIgnoreCase))
        { return new(Operation.Review, Guid.Empty) { UseSelectedTarget = true }; }
        if (parts.Length != 4 || !string.Equals(parts[1], "removal", StringComparison.OrdinalIgnoreCase)
            || !Guid.TryParseExact(parts[3], "D", out var session) || session == Guid.Empty)
        { return new(null, Guid.Empty); }
        return new(parts[2].ToLowerInvariant() switch
        {
            Review => Operation.Review,
            Confirm => Operation.Confirm,
            Cancel => Operation.Cancel,
            _ => null,
        }, session);
    }
}
