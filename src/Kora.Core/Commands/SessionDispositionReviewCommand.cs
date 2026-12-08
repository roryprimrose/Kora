using System.Globalization;
using System.Text;

using Kora.Core.Configuration;

namespace Kora.Core.Commands;

/// <summary>Exact identity-bound preview and confirmation grammar.</summary>
public sealed record SessionDispositionReviewCommand(Guid SessionId, long Generation, long MetadataRevision, string? Error = null)
{
    public bool StopRunningWork { get; init; }
    public bool Confirm { get; init; }
    public bool ApplyRetention { get; init; }
    public bool UseSelectedTarget { get; init; }
    public const string SelectedSyntax = "review session disposition selected | confirm session disposition selected | "
        + "review session stop-and-delete selected | confirm session stop-and-delete selected | "
        + "review session retention-apply selected | confirm session retention-apply selected";
    public const string RetentionApplySyntax = "review session retention-apply <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>";
    public const string ConfirmRetentionApplySyntax = "confirm session retention-apply <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>";
    public const string ConfirmSyntax = "confirm session disposition <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>";
    public const string ConfirmStopAndDeleteSyntax = "confirm session stop-and-delete <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>";
    public const string StopAndDeleteSyntax = "review session stop-and-delete <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>";
    public const string Syntax = "review session disposition <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>";
    public const string Boundary = "Preview only in the private native Sessions window. Nothing is removed. "
        + "Confirmation requires a separate deliberate native action or an exact confirm command matching the open preview. "
        + "Activated voice requires complete spoken readback under the speech/privacy policy and is refused during protected calls.";

    public static SessionDispositionReviewCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim();
        var prefix = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && text.Length > prefix.Length
            && (text[prefix.Length] == ',' || char.IsWhiteSpace(text[prefix.Length])))
        {
            text = text[prefix.Length..].TrimStart(' ', ',', '\t');
        }
        var head = text.Split((char[]?)null, 4, StringSplitOptions.RemoveEmptyEntries);
        if (head.Length < 2 || !(head[0].Equals("review", StringComparison.OrdinalIgnoreCase)
                || head[0].Equals("confirm", StringComparison.OrdinalIgnoreCase))
            || !head[1].Equals("session", StringComparison.OrdinalIgnoreCase)
            || head.Length > 2 && !head[2].Equals("disposition", StringComparison.OrdinalIgnoreCase)
                && !head[2].Equals("stop-and-delete", StringComparison.OrdinalIgnoreCase)
                && !head[2].Equals("retention-apply", StringComparison.OrdinalIgnoreCase))
        { return null; }

        SessionDispositionReviewCommand Invalid() => new(Guid.Empty, 0, 0,
            (head.Length > 2 && head[2].Equals("retention-apply", StringComparison.OrdinalIgnoreCase)
                ? RetentionApplySyntax + ". " + ConfirmRetentionApplySyntax : Syntax) + ". " + SelectedSyntax + ". " + Boundary);
        if (Encoding.UTF8.GetByteCount(input) > SessionCommand.MaximumInputBytes || input.Any(char.IsControl))
        { return Invalid(); }
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 4 && words[3].Equals("selected", StringComparison.OrdinalIgnoreCase))
        {
            return new(Guid.Empty, 0, 0)
            {
                UseSelectedTarget = true,
                StopRunningWork = head[2].Equals("stop-and-delete", StringComparison.OrdinalIgnoreCase),
                Confirm = head[0].Equals("confirm", StringComparison.OrdinalIgnoreCase),
                ApplyRetention = head[2].Equals("retention-apply", StringComparison.OrdinalIgnoreCase),
            };
        }
        if (words.Length != 6 || !SessionCommand.ExactId(words[3], out var id)
            || !string.Equals(words[3], id.ToString("D"), StringComparison.Ordinal)
            || !long.TryParse(words[4], NumberStyles.None, CultureInfo.InvariantCulture, out var generation) || generation < 1
            || !long.TryParse(words[5], NumberStyles.None, CultureInfo.InvariantCulture, out var revision) || revision < 0)
        { return Invalid(); }
        return new(id, generation, revision)
        {
            StopRunningWork = head[2].Equals("stop-and-delete", StringComparison.OrdinalIgnoreCase),
            Confirm = head[0].Equals("confirm", StringComparison.OrdinalIgnoreCase),
            ApplyRetention = head[2].Equals("retention-apply", StringComparison.OrdinalIgnoreCase),
        };
    }
}
