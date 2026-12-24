using System.Text;

using Kora.Core.Configuration;
using Kora.Core.Hosting;

namespace Kora.Core.Commands;

public sealed partial record SessionCommand
{
    public const string RetentionSyntax =
        "session retention status <session-id> | session retention review <session-id> keep|ordinary | "
        + "session retention confirm <session-id> <review-id> | session retention cancel <session-id> <review-id> | "
        + "session retention status|confirm|cancel selected | session retention review keep|ordinary selected | "
        + "session retention preview archive <days> delete <days> | "
        + "session retention policy review archive <days> delete <days> | session retention policy review default | "
        + "session retention policy confirm | session retention policy cancel. "
        + "Preview days must be canonical positive integers: 1 <= archive < delete <= 365. "
        + "Preview only estimates the proposed policy's impact; nothing is saved or changed. "
        + "Exact immutable canonical lowercase D GUIDs only. Review expires after 60 seconds and is consumed once. "
        + "Typed confirmation opens the same exact native review. Voice confirmation of an original voice review "
        + "changes the hold after complete policy-admitted readback and current-state revalidation. "
        + "Policy review saves future-only limits after a separate exact confirmation within 60 seconds. "
        + "Existing deadlines change only after activity. "
        + "Voice requires the current assistant-name prefix. No apply-now cleanup, date renewal, "
        + "grants, memory or provider permission. Model retention control is unavailable.";

    public bool KeepRetention { get; init; }
    public Guid? RetentionReviewId { get; init; }
    public SessionRetentionSettings? RetentionProposal { get; init; }
    public bool RetentionPolicyDefault { get; init; }

    public bool IsRetentionCommand => Operation is SessionCommandOperation.RetentionStatus
        or SessionCommandOperation.RetentionReview or SessionCommandOperation.RetentionConfirm or SessionCommandOperation.RetentionCancel
        or SessionCommandOperation.RetentionPreview or SessionCommandOperation.RetentionPolicyReview
        or SessionCommandOperation.RetentionPolicyConfirm or SessionCommandOperation.RetentionPolicyCancel;

    private static SessionCommand? ParseRetention(string text, string input)
    {
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || !parts[0].Equals("session", StringComparison.OrdinalIgnoreCase)
            || !parts[1].Equals("retention", StringComparison.OrdinalIgnoreCase))
        { return null; }
        static SessionCommand Invalid() => new(SessionCommandOperation.Invalid, Error: RetentionSyntax);
        if (Encoding.UTF8.GetByteCount(input) > MaximumInputBytes || input.Any(char.IsControl)) { return Invalid(); }
        if (parts.Length == 3 && parts[2].Equals("help", StringComparison.OrdinalIgnoreCase))
        { return new(SessionCommandOperation.Help) { HelpText = "Choose a conversation in Sessions and use session retention status selected to check its dates. "
            + "Use session retention review keep selected to review keeping it from automatic archiving and deletion." }; }
        if (parts.Length < 4) { return Invalid(); }
        if (parts[2].Equals("policy", StringComparison.OrdinalIgnoreCase))
        {
            if (parts.Length == 4 && parts[3].Equals("confirm", StringComparison.OrdinalIgnoreCase))
            { return new(SessionCommandOperation.RetentionPolicyConfirm); }
            if (parts.Length == 4 && parts[3].Equals("cancel", StringComparison.OrdinalIgnoreCase))
            { return new(SessionCommandOperation.RetentionPolicyCancel); }
            if (!parts[3].Equals("review", StringComparison.OrdinalIgnoreCase)) { return Invalid(); }
            if (parts.Length == 5 && parts[4].Equals("default", StringComparison.OrdinalIgnoreCase))
            { return new(SessionCommandOperation.RetentionPolicyReview) { RetentionPolicyDefault = true }; }
            if (parts.Length != 8 || !parts[4].Equals("archive", StringComparison.OrdinalIgnoreCase)
                || !parts[6].Equals("delete", StringComparison.OrdinalIgnoreCase)) { return Invalid(); }
            try
            {
                return new(SessionCommandOperation.RetentionPolicyReview)
                { RetentionProposal = SessionRetentionSettings.Parse(parts[5], parts[7]) };
            }
            catch (ArgumentOutOfRangeException) { return Invalid(); }
        }
        if (parts[2].Equals("preview", StringComparison.OrdinalIgnoreCase))
        {
            if (parts.Length != 7 || !parts[3].Equals("archive", StringComparison.OrdinalIgnoreCase)
                || !parts[5].Equals("delete", StringComparison.OrdinalIgnoreCase)) { return Invalid(); }
            try
            {
                return new(SessionCommandOperation.RetentionPreview)
                { RetentionProposal = SessionRetentionSettings.Parse(parts[4], parts[6]) };
            }
            catch (ArgumentOutOfRangeException) { return Invalid(); }
        }
        try
        {
            if (parts[^1].Equals("selected", StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length == 4)
                {
                    return parts[2].ToLowerInvariant() switch
                    {
                        "status" => new(SessionCommandOperation.RetentionStatus) { UseSelectedTarget = true },
                        "confirm" => new(SessionCommandOperation.RetentionConfirm) { UseSelectedTarget = true },
                        "cancel" => new(SessionCommandOperation.RetentionCancel) { UseSelectedTarget = true },
                        _ => Invalid(),
                    };
                }
                return parts.Length == 5 && parts[2].Equals("review", StringComparison.OrdinalIgnoreCase)
                    && parts[3].ToLowerInvariant() is "keep" or "ordinary"
                    ? new(SessionCommandOperation.RetentionReview)
                    { UseSelectedTarget = true, KeepRetention = parts[3].Equals("keep", StringComparison.OrdinalIgnoreCase) }
                    : Invalid();
            }
            var session = OptionalCanonicalGuid.Parse(parts[3]);
            if (parts.Length == 4 && parts[2].Equals("status", StringComparison.OrdinalIgnoreCase))
            { return new(SessionCommandOperation.RetentionStatus, session); }
            if (parts.Length != 5) { return Invalid(); }
            if (parts[2].Equals("review", StringComparison.OrdinalIgnoreCase))
            {
                if (!parts[4].Equals("keep", StringComparison.OrdinalIgnoreCase)
                    && !parts[4].Equals("ordinary", StringComparison.OrdinalIgnoreCase)) { return Invalid(); }
                return new(SessionCommandOperation.RetentionReview, session)
                { KeepRetention = parts[4].Equals("keep", StringComparison.OrdinalIgnoreCase) };
            }
            var review = OptionalCanonicalGuid.Parse(parts[4]);
            if (parts[2].Equals("confirm", StringComparison.OrdinalIgnoreCase))
            { return new(SessionCommandOperation.RetentionConfirm, session) { RetentionReviewId = review }; }
            if (parts[2].Equals("cancel", StringComparison.OrdinalIgnoreCase))
            { return new(SessionCommandOperation.RetentionCancel, session) { RetentionReviewId = review }; }
            return Invalid();
        }
        catch (InvalidDataException) { return Invalid(); }
    }
}
