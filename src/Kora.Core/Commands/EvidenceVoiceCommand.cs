using Kora.Core.Artifacts;
using Kora.Core.Context;
using Kora.Core.Conversation;

namespace Kora.Core.Commands;

public sealed record EvidenceVoiceCommand(EvidenceVoiceCommand.OperationKind Operation, string? Question, bool IsActivated)
{
    private const string QuestionPrefix = "evidence question";
    private const string SearchPhrase = "search evidence log";
    private const string NextPhrase = "next evidence page";
    private const string AuditPhrase = "read request audit";
    private const string AuditNextPhrase = "next request audit page";
    private const string ConfirmPhrase = "confirm evidence answer";
    private const string CancelPhrase = "cancel evidence answer";
    private static readonly string[] Reserved =
        ["search evidence", "next evidence", AuditPhrase, "next request audit", QuestionPrefix, ConfirmPhrase, CancelPhrase];

    public static IReadOnlyList<string> FixedPhrases { get; } = Array.AsReadOnly(
        new[] { SearchPhrase, NextPhrase, AuditPhrase, AuditNextPhrase, ConfirmPhrase, CancelPhrase, QuestionPrefix });

    public enum OperationKind { Invalid, Search, Next, Question, Confirm, Cancel, RequestAudit, RequestAuditNext }
    public override string ToString() => nameof(EvidenceVoiceCommand);

    public static EvidenceVoiceCommand? Parse(string input, string assistantName)
    {
        if (string.IsNullOrWhiteSpace(input)) { return null; }
        var text = ArtifactCommandRouter.RemoveActivationPrefix(input, assistantName);
        var activated = !string.Equals(text, input, StringComparison.Ordinal);
        const string prefix = QuestionPrefix;
        var operation = text.ToLowerInvariant() switch
        {
            SearchPhrase => OperationKind.Search,
            NextPhrase => OperationKind.Next,
            AuditPhrase => OperationKind.RequestAudit,
            AuditNextPhrase => OperationKind.RequestAuditNext,
            ConfirmPhrase => OperationKind.Confirm,
            CancelPhrase => OperationKind.Cancel,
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
            && !Reserved.Any(reserved => text.StartsWith(reserved, StringComparison.OrdinalIgnoreCase)))
        { return null; }
        return new(input.Any(char.IsControl) ? OperationKind.Invalid : operation,
            operation == OperationKind.Question ? question : null, activated);
    }
}
