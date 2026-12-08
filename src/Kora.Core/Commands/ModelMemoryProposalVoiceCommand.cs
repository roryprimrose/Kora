using Kora.Core.Artifacts;

namespace Kora.Core.Commands;

public sealed record ModelMemoryProposalVoiceCommand(
    ModelMemoryProposalVoiceCommand.OperationKind Operation, bool IsActivated)
{
    /// <summary>An exact operation on one displayed session-memory suggestion.</summary>
    public enum OperationKind
    {
        /// <summary>Malformed reserved input.</summary>
        Invalid,
        /// <summary>Review the latest retained assistant answer on the displayed page.</summary>
        Review,
        /// <summary>Accept the reviewed suggestion without saving it.</summary>
        Accept,
        /// <summary>Reject the reviewed suggestion without saving its body.</summary>
        Reject,
        /// <summary>Save the separately accepted session-only suggestion.</summary>
        Save,
        /// <summary>Withdraw the unadmitted suggestion.</summary>
        Cancel,
    }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["review memory suggestion", "accept memory suggestion", "reject memory suggestion",
            "save memory suggestion", "cancel memory suggestion"];

    public override string ToString() => nameof(ModelMemoryProposalVoiceCommand);

    public static ModelMemoryProposalVoiceCommand? Parse(string input, string assistantName)
    {
        if (string.IsNullOrWhiteSpace(input)) { return null; }
        var text = ArtifactCommandRouter.RemoveActivationPrefix(input, assistantName);
        if (!FixedPhrases.Any(phrase => text.StartsWith(phrase, StringComparison.OrdinalIgnoreCase))) { return null; }
        var operation = text.ToLowerInvariant() switch
        {
            "review memory suggestion" => OperationKind.Review,
            "accept memory suggestion" => OperationKind.Accept,
            "reject memory suggestion" => OperationKind.Reject,
            "save memory suggestion" => OperationKind.Save,
            "cancel memory suggestion" => OperationKind.Cancel,
            _ => OperationKind.Invalid,
        };
        return new(input.Any(char.IsControl) ? OperationKind.Invalid : operation,
            !string.Equals(text, input, StringComparison.Ordinal));
    }
}
