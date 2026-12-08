namespace Kora.Core.Commands;

public sealed partial record SessionCommand
{
    public const string ConversationDispatchSyntax =
        "session dispatch status <session-id>|selected | session dispatch pause <session-id>|selected | session dispatch resume <session-id>|selected. "
        + "Targets one exact existing Active ordinary conversation, never the diagnostic queue. "
        + "Pause holds only future dispatch, not a turn already dispatching or running. Resume clears only the manual hold; "
        + "original expiry, FIFO, recovery and all authority checks remain. No action approval. Voice requires the current assistant-name prefix.";

    public bool IsConversationDispatch => Operation is SessionCommandOperation.ConversationDispatchStatus
        or SessionCommandOperation.ConversationDispatchPause or SessionCommandOperation.ConversationDispatchResume;

    private static SessionCommand? ParseConversationDispatch(string text, string input)
    {
        if (!text.StartsWith("session dispatch", StringComparison.OrdinalIgnoreCase)) { return null; }
        if (System.Text.Encoding.UTF8.GetByteCount(input) <= MaximumInputBytes && !input.Any(char.IsControl))
        {
            var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 4 && parts[1].Equals("dispatch", StringComparison.OrdinalIgnoreCase)
                && (parts[3].Equals("selected", StringComparison.OrdinalIgnoreCase) || ExactId(parts[3], out _)))
            {
                var operation = parts[2].ToLowerInvariant() switch
                {
                    "status" => SessionCommandOperation.ConversationDispatchStatus,
                    "pause" => SessionCommandOperation.ConversationDispatchPause,
                    "resume" => SessionCommandOperation.ConversationDispatchResume,
                    _ => SessionCommandOperation.Invalid,
                };
                if (operation != SessionCommandOperation.Invalid)
                {
                    var selected = parts[3].Equals("selected", StringComparison.OrdinalIgnoreCase);
                    return new(operation, selected ? null : Guid.Parse(parts[3])) { UseSelectedTarget = selected };
                }
            }
        }
        return new(SessionCommandOperation.Invalid, Error: ConversationDispatchSyntax);
    }
}
