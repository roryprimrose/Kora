using Kora.Core.Configuration;
using Kora.Core.Conversation;

namespace Kora.Core.Context;

public sealed record ClipboardQuestionVoiceCommand(ClipboardQuestionVoiceCommand.Operation? Action, string? Question = null)
{
    public enum Operation { Question, Review, Confirm, Cancel }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["clipboard question", "clipboard question review", "clipboard question confirm", "clipboard question cancel"];

    public static ClipboardQuestionVoiceCommand? Parse(string input, string assistantName)
    {
        var text = input.TrimStart();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ','); }
        if (!text.StartsWith("clipboard question", StringComparison.OrdinalIgnoreCase)) { return null; }
        var command = text.TrimEnd().TrimEnd('.', '?', '!').TrimEnd().ToLowerInvariant();
        if (input.Any(char.IsControl)) { return new(Action: null); }
        if (string.Equals(command, "clipboard question review", StringComparison.Ordinal)) { return new(Operation.Review); }
        if (string.Equals(command, "clipboard question confirm", StringComparison.Ordinal)) { return new(Operation.Confirm); }
        if (string.Equals(command, "clipboard question cancel", StringComparison.Ordinal)) { return new(Operation.Cancel); }
        const string prefix = "clipboard question ";
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { return new(Action: null); }
        var question = text[prefix.Length..];
        try { ConversationText.Validate(question, submission: true); }
        catch (InvalidDataException) { return new(Action: null); }
        catch (ConversationCredentialException) { return new(Action: null); }
        return new(Operation.Question, question);
    }
}
