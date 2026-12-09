using System.Globalization;
using Kora.Core.Artifacts;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;

namespace Kora.Core.Commands;

public sealed record MixedContextVoiceCommand(MixedContextVoiceCommand.OperationKind Operation,
    IReadOnlyList<int> Positions, string? Body, bool IsActivated)
{
    private const string OpenPhrase = "context answer open";
    private const string AdvisoryPhrase = "context advisory open";
    private const string FollowUpPhrase = "context follow-up open";
    private const string ReviewPhrase = "review context answer";
    private const string ConfirmPhrase = "confirm context answer";
    private const string CancelPhrase = "cancel context answer";
    private static readonly string[] Reserved =
        ["context answer", "context advisory", "context follow-up", ReviewPhrase, ConfirmPhrase, CancelPhrase];
    private static readonly (string Text, OperationKind Operation)[] Prefixes =
    [
        ("context history", OperationKind.History), ("context memories", OperationKind.Memories),
        ("context instruction", OperationKind.Instruction), ("context question", OperationKind.Question),
        ("omit context item", OperationKind.Omit),
    ];

    public static IReadOnlyList<string> FixedPhrases { get; } = Array.AsReadOnly(
        new[] { OpenPhrase, AdvisoryPhrase, FollowUpPhrase, ReviewPhrase, ConfirmPhrase, CancelPhrase }
            .Concat(Prefixes.Select(item => item.Text)).ToArray());

    /// <summary>An explicit operation on the displayed mixed-context selection.</summary>
    public enum OperationKind
    {
        /// <summary>Malformed reserved input.</summary>
        Invalid,
        /// <summary>Open the selected conversation's private selection.</summary>
        Open,
        /// <summary>Open the latest retained advisory on the selected conversation's displayed page.</summary>
        AdvisoryOpen,
        /// <summary>Open a new question using selected earlier whole messages.</summary>
        FollowUpOpen,
        /// <summary>Select numbered whole history messages.</summary>
        History,
        /// <summary>Select numbered session memories.</summary>
        Memories,
        /// <summary>Select one numbered instruction.</summary>
        Instruction,
        /// <summary>Set the memory-only question.</summary>
        Question,
        /// <summary>Review all selected sources and the question.</summary>
        Review,
        /// <summary>Omit one optional whole contribution and review again.</summary>
        Omit,
        /// <summary>Confirm the voice-reviewed input once.</summary>
        Confirm,
        /// <summary>Cancel the private voice selection.</summary>
        Cancel,
    }

    public override string ToString() => nameof(MixedContextVoiceCommand);

    public static MixedContextVoiceCommand? Parse(string input, string assistantName)
    {
        if (string.IsNullOrWhiteSpace(input)) { return null; }
        var text = ArtifactCommandRouter.RemoveActivationPrefix(input, assistantName);
        var activated = !string.Equals(text, input, StringComparison.Ordinal);
        var exact = text.ToLowerInvariant() switch
        {
            OpenPhrase => OperationKind.Open,
            AdvisoryPhrase => OperationKind.AdvisoryOpen,
            FollowUpPhrase => OperationKind.FollowUpOpen,
            ReviewPhrase => OperationKind.Review,
            ConfirmPhrase => OperationKind.Confirm,
            CancelPhrase => OperationKind.Cancel,
            _ => OperationKind.Invalid,
        };
        var prefix = Prefixes.FirstOrDefault(item => text.StartsWith(item.Text, StringComparison.OrdinalIgnoreCase));
        if (exact == OperationKind.Invalid && prefix.Text is null
            && !Reserved.Any(value => text.StartsWith(value, StringComparison.OrdinalIgnoreCase)))
        { return null; }
        MixedContextVoiceCommand Invalid() => new(OperationKind.Invalid, [], null, activated);
        if (input.Any(char.IsControl)) { return Invalid(); }
        if (exact != OperationKind.Invalid) { return new(exact, [], null, activated); }
        if (prefix.Text is null || !text.StartsWith(prefix.Text + " ", StringComparison.OrdinalIgnoreCase))
        { return Invalid(); }
        var value = text[(prefix.Text.Length + 1)..];
        if (prefix.Operation == OperationKind.Question)
        {
            try { ConversationText.Validate(value, submission: true); }
            catch (InvalidDataException) { return Invalid(); }
            return new(prefix.Operation, [], value, activated);
        }
        var parts = value.Split(',');
        if (parts.Length > ModelContextEnvelope.MaximumEvidenceItems
            || prefix.Operation is OperationKind.Instruction or OperationKind.Omit && parts.Length != 1)
        { return Invalid(); }
        var positions = new List<int>();
        foreach (var part in parts)
        {
            if (!int.TryParse(part.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var position)
                || position <= 0 || positions.Contains(position))
            { return Invalid(); }
            positions.Add(position);
        }
        return new(prefix.Operation, positions.AsReadOnly(), null, activated);
    }
}
