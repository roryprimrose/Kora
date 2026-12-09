using Kora.Core.Artifacts;
using Kora.Core.Context;
using Kora.Core.Conversation;

namespace Kora.Core.Commands;

public sealed record EvidenceVoiceCommand(EvidenceVoiceCommand.OperationKind Operation, string? Question, bool IsActivated)
{
    public enum OperationKind { Invalid, Search, Next, Question, Confirm, Cancel, RequestAudit, RequestAuditNext }
    public override string ToString() => nameof(EvidenceVoiceCommand);

    public static EvidenceVoiceCommand? Parse(string input, string assistantName)
    {
        if (string.IsNullOrWhiteSpace(input)) { return null; }
        var text = ArtifactCommandRouter.RemoveActivationPrefix(input, assistantName);
        var activated = !string.Equals(text, input, StringComparison.Ordinal);
        const string prefix = "evidence question";
        var operation = text.ToLowerInvariant() switch
        {
            "search evidence log" => OperationKind.Search,
            "next evidence page" => OperationKind.Next,
            "read request audit" => OperationKind.RequestAudit,
            "next request audit page" => OperationKind.RequestAuditNext,
            "confirm evidence answer" => OperationKind.Confirm,
            "cancel evidence answer" => OperationKind.Cancel,
            _ => OperationKind.Invalid,
        };
        string? question = null;
        if (text.StartsWith(prefix + " ", StringComparison.OrdinalIgnoreCase))
        {
            question = text[(prefix.Length + 1)..];
            try
            {
                ConversationText.Validate(question, submission: true);
                if (LocalFileRetrievalPolicy.TryQuery(question, out _)) { operation = OperationKind.Question; }
            }
            catch (InvalidDataException) { return new(OperationKind.Invalid, null, activated); }
        }
        if (operation == OperationKind.Invalid
            && !new[] { "search evidence", "next evidence", "read request audit", "next request audit", prefix, "confirm evidence answer", "cancel evidence answer" }
                .Any(reserved => text.StartsWith(reserved, StringComparison.OrdinalIgnoreCase)))
        { return null; }
        return new(input.Any(char.IsControl) ? OperationKind.Invalid : operation,
            operation == OperationKind.Question ? question : null, activated);
    }
}
