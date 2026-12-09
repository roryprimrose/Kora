using Kora.Core.Artifacts;
using Kora.Core.Conversation;

namespace Kora.Core.Commands;

public sealed record AssistantReplyVoiceCommand(AssistantReplyVoiceCommand.OperationKind Operation, string? Body, bool IsActivated)
{
    private const string ReplyPrefix = "reply to latest answer";
    private const string ConfirmPhrase = "confirm answer reply";
    private const string CancelPhrase = "cancel answer reply";

    public static IReadOnlyList<string> FixedPhrases { get; } =
        Array.AsReadOnly(new[] { ReplyPrefix, ConfirmPhrase, CancelPhrase });

    /// <summary>The exact answer-reply operation requested by the user.</summary>
    public enum OperationKind
    {
        /// <summary>Malformed reserved input.</summary>
        Invalid,
        /// <summary>Review a new reply to the latest displayed answer.</summary>
        Review,
        /// <summary>Confirm the current reviewed reply once.</summary>
        Confirm,
        /// <summary>Cancel the current voice reply.</summary>
        Cancel,
    }

    public override string ToString() => nameof(AssistantReplyVoiceCommand);

    public static AssistantReplyVoiceCommand? Parse(string input, string assistantName)
    {
        if (string.IsNullOrWhiteSpace(input)) { return null; }
        var text = ArtifactCommandRouter.RemoveActivationPrefix(input, assistantName);
        var activated = !string.Equals(text, input, StringComparison.Ordinal);
        const string prefix = ReplyPrefix;
        var operation = text.ToLowerInvariant() switch
        {
            ConfirmPhrase => OperationKind.Confirm,
            CancelPhrase => OperationKind.Cancel,
            _ => OperationKind.Invalid,
        };
        if (text.StartsWith(prefix + " ", StringComparison.OrdinalIgnoreCase))
        {
            var body = text[(prefix.Length + 1)..];
            try
            {
                ConversationText.Validate(body, submission: true);
                return new(input.Any(char.IsControl) ? OperationKind.Invalid : OperationKind.Review,
                    input.Any(char.IsControl) ? null : body, activated);
            }
            catch (InvalidDataException) { return new(OperationKind.Invalid, null, activated); }
        }
        if (operation == OperationKind.Invalid
            && !FixedPhrases.Any(reserved => text.StartsWith(reserved, StringComparison.OrdinalIgnoreCase)))
        { return null; }
        return new(input.Any(char.IsControl) ? OperationKind.Invalid : operation, null, activated);
    }
}
