using System.Globalization;
using System.Text;
using Kora.Core.Configuration;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Memory;

namespace Kora.Core.Commands;

/// <summary>Exact session/identity/revision selectors; quoted values are content, never authority.</summary>
public sealed record MemoryCommand(MemoryCommandOperation Operation, Guid? SessionId = null,
    Guid? MemoryId = null, long Revision = 0, bool Accept = false,
    MemoryCandidate? Candidate = null, string? Error = null)
{
    public bool UseSelectedTarget { get; init; }
    public int? RowNumber { get; init; }
    public IReadOnlyList<int> BatchRows { get; init; } = [];
    public bool ConfirmChoice { get; init; }
    public bool CancelChoice { get; init; }
    public bool ProfileCopy { get; init; }
    public bool CancelProfileCopy { get; init; }
    public MemoryContentClass? CopyClassification { get; init; }
    public bool ActivationPrefixed { get; init; }
    public IReadOnlyList<int> AnswerRows { get; init; } = [];
    public string? Question { get; init; }
    public bool IsSelectedChoice => UseSelectedTarget || RowNumber is not null || BatchRows.Count > 0
        || ConfirmChoice || CancelChoice || ProfileCopy || Question is not null;

    public const int MaximumInputBytes = ConversationText.MaximumUtf8Bytes + 512;
    public static IReadOnlyList<string> DiscoveryPhrases { get; } = ["memory help", "list memories"];
    public const string Syntax = "memory help | memory list <session-id> | memory inspect/get <session-id> <memory-id> <revision>"
        + " | memory propose <session-id> ExplicitFact|ResponsePreference|WorkflowPreference|Decision \"<exact value>\""
        + " | memory review <session-id> <memory-id> <revision> accept|reject"
        + " | memory admit/disable/forget <session-id> <memory-id> <revision>"
        + " | memory edit/set <session-id> <memory-id> <revision> ExplicitFact|ResponsePreference|WorkflowPreference|Decision \"<exact value>\"."
        + " Selected conversation: memory list selected | memory propose selected <class> \"<value>\""
        + " | memory inspect/admit/disable/forget <number> | memory review <number> accept|reject"
        + " | memory disable/forget <number>,<number>... (sequential; stops at first failure; earlier changes stay applied)"
        + " | memory edit <number> <class> \"<value>\" | confirm memory choice | cancel memory choice."
        + " | memory keep <number> for device profile <class> | memory copy accept|admit|cancel."
        + " | memory answer <number,...> question <body> (activated voice only; Session memories, local-only tool-free answer)."
        + " Keep requires inspection of that exact numbered Session memory; each copy stage needs separate confirmation."
        + " Numbers refer only to the last unchanged selected-conversation list. Mutations need separate confirmation after content-free readback."
        + " Canonical nonempty D GUIDs and positive decimal revisions only. Double a quote inside the final quoted value."
        + " Session only; list is content-free. Inspect before review; review does not admit."
        + " Propose creates a volatile Proposed/Pending user candidate; it does not review or admit."
        + " Edit clears review and returns to Proposed/Pending. No conversational Remember trigger, recall, model tool or hosted disclosure.";

    public static MemoryCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        var prefixed = text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ',');
        if (prefixed)
        {
            text = text[name.Length..].TrimStart(' ', ',', '\t');
        }
        var result = ParseBody(input, text);
        return result is null ? null : result with { ActivationPrefixed = prefixed };
    }

    private static MemoryCommand? ParseBody(string input, string text)
    {
        var confirm = text.Equals("confirm memory choice", StringComparison.OrdinalIgnoreCase);
        var cancel = text.Equals("cancel memory choice", StringComparison.OrdinalIgnoreCase);
        if ((confirm || cancel) && !input.Any(char.IsControl))
        {
            return new(MemoryCommandOperation.Help) { ConfirmChoice = confirm, CancelChoice = cancel };
        }
        if (text.Equals("list memories", StringComparison.OrdinalIgnoreCase)) { return new(MemoryCommandOperation.Help); }
        if (!text.Equals("memory", StringComparison.OrdinalIgnoreCase)
            && !(text.StartsWith("memory", StringComparison.OrdinalIgnoreCase) && char.IsWhiteSpace(text[6]))
            && !text.StartsWith("confirm memory choice", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("cancel memory choice", StringComparison.OrdinalIgnoreCase)) { return null; }
        static MemoryCommand Invalid() => new(MemoryCommandOperation.Invalid, Error: Syntax);
        if (input.Any(char.IsControl)) { return Invalid(); }
        try
        {
            if (new UTF8Encoding(false, true).GetByteCount(input) > MaximumInputBytes) { return Invalid(); }
        }
        catch (EncoderFallbackException) { return Invalid(); }
        if (text.StartsWith("memory answer ", StringComparison.OrdinalIgnoreCase))
        {
            var separator = text.IndexOf(" question ", "memory answer ".Length, StringComparison.OrdinalIgnoreCase);
            if (separator < 0) { return Invalid(); }
            var selectors = text["memory answer ".Length..separator].Split(',');
            if (selectors.Length > ModelContextEnvelope.MaximumEvidenceItems) { return Invalid(); }
            var rows = new List<int>(selectors.Length);
            foreach (var selector in selectors)
            {
                if (!int.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out var row)
                    || row <= 0 || rows.Contains(row))
                { return Invalid(); }
                rows.Add(row);
            }
            var question = text[(separator + " question ".Length)..];
            try { ConversationText.Validate(question, submission: true); }
            catch (InvalidDataException) { return Invalid(); }
            return new(MemoryCommandOperation.Help) { AnswerRows = rows, Question = question };
        }
        string? value = null;
        var quote = text.IndexOf('"', StringComparison.Ordinal);
        if (quote >= 0)
        {
            if (text[quote - 1] != ' ') { return Invalid(); }
            var builder = new StringBuilder();
            var closed = false;
            for (var index = quote + 1; index < text.Length; index++)
            {
                if (text[index] != '"') { builder.Append(text[index]); continue; }
                if (index + 1 < text.Length && text[index + 1] == '"') { builder.Append('"'); index++; continue; }
                closed = index == text.Length - 1;
                break;
            }
            if (!closed) { return Invalid(); }
            value = builder.ToString();
            text = text[..quote].TrimEnd();
        }
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 2 && words[1].Equals("help", StringComparison.OrdinalIgnoreCase) && value is null)
        {
            return new(MemoryCommandOperation.Help);
        }
        if (words.Length < 3) { return Invalid(); }
        var verb = words[1].ToLowerInvariant();
        if (verb is "disable" or "forget" && words[2].Contains(',', StringComparison.Ordinal))
        {
            if (words.Length != 3 || value is not null) { return Invalid(); }
            var selectors = words[2].Split(',');
            if (selectors.Length > MemoryPolicy.MaximumEntries) { return Invalid(); }
            var rows = new List<int>(selectors.Length);
            foreach (var selector in selectors)
            {
                if (!int.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out var row)
                    || row <= 0 || rows.Contains(row))
                { return Invalid(); }
                rows.Add(row);
            }
            return new(verb is "disable" ? MemoryCommandOperation.Disable : MemoryCommandOperation.Forget)
            { BatchRows = rows.ToArray() };
        }
        if (verb is "copy" && words.Length == 3 && value is null)
        {
            return words[2].ToLowerInvariant() switch
            {
                "accept" => new(MemoryCommandOperation.Review, Accept: true) { ProfileCopy = true },
                "admit" => new(MemoryCommandOperation.Admit) { ProfileCopy = true },
                "cancel" => new(MemoryCommandOperation.Help) { ProfileCopy = true, CancelProfileCopy = true },
                _ => Invalid(),
            };
        }
        if (verb is "keep")
        {
            if (words.Length != 7 || value is not null
                || !int.TryParse(words[2], NumberStyles.None, CultureInfo.InvariantCulture, out var copyNumber) || copyNumber <= 0
                || !words[3].Equals("for", StringComparison.OrdinalIgnoreCase)
                || !words[4].Equals("device", StringComparison.OrdinalIgnoreCase)
                || !words[5].Equals("profile", StringComparison.OrdinalIgnoreCase))
            { return Invalid(); }
            var classification = CandidateFor(words[6], string.Empty).ContentClass;
            return classification == MemoryContentClass.Unknown ? Invalid()
                : new(MemoryCommandOperation.Propose)
                { ProfileCopy = true, RowNumber = copyNumber, CopyClassification = classification };
        }
        if (words[2].Equals("selected", StringComparison.OrdinalIgnoreCase))
        {
            if (verb is "list" && words.Length == 3 && value is null)
            { return new(MemoryCommandOperation.List) { UseSelectedTarget = true }; }
            if (verb is "propose" && words.Length == 4 && value is not null)
            {
                var candidate = CandidateFor(words[3], value);
                return MemoryPolicy.ValidateCandidate(candidate) == MemoryReason.None
                    ? new(MemoryCommandOperation.Propose, Candidate: candidate) { UseSelectedTarget = true } : Invalid();
            }
            return Invalid();
        }
        if (int.TryParse(words[2], NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0)
        {
            var operation = verb switch
            {
                "inspect" => MemoryCommandOperation.Inspect,
                "review" => MemoryCommandOperation.Review,
                "admit" => MemoryCommandOperation.Admit,
                "edit" => MemoryCommandOperation.Edit,
                "disable" => MemoryCommandOperation.Disable,
                "forget" => MemoryCommandOperation.Forget,
                _ => MemoryCommandOperation.Invalid,
            };
            if (operation is MemoryCommandOperation.Inspect or MemoryCommandOperation.Admit
                or MemoryCommandOperation.Disable or MemoryCommandOperation.Forget && words.Length == 3 && value is null)
            { return new(operation) { RowNumber = number }; }
            if (operation == MemoryCommandOperation.Review && words.Length == 4 && value is null
                && words[3].ToLowerInvariant() is "accept" or "reject")
            { return new(operation, Accept: words[3].Equals("accept", StringComparison.OrdinalIgnoreCase)) { RowNumber = number }; }
            if (operation == MemoryCommandOperation.Edit && words.Length == 4 && value is not null)
            {
                var candidate = CandidateFor(words[3], value);
                if (MemoryPolicy.ValidateCandidate(candidate) == MemoryReason.None)
                { return new(operation, Candidate: candidate) { RowNumber = number }; }
            }
            return Invalid();
        }
        if (!ExactId(words[2], out var session)) { return Invalid(); }
        if (verb is "list" && words.Length == 3 && value is null) { return new(MemoryCommandOperation.List, session); }
        if (verb is "propose" && words.Length == 4 && value is not null)
        {
            var candidate = CandidateFor(words[3], value);
            return MemoryPolicy.ValidateCandidate(candidate) == MemoryReason.None
                ? new(MemoryCommandOperation.Propose, session, Candidate: candidate) : Invalid();
        }
        if (words.Length < 5 || !ExactId(words[3], out var memory)
            || !long.TryParse(words[4], NumberStyles.None, CultureInfo.InvariantCulture, out var revision) || revision <= 0)
        {
            return Invalid();
        }
        if (words.Length == 5 && value is null)
        {
            var operation = verb switch
            {
                "inspect" or "get" => MemoryCommandOperation.Inspect,
                "admit" => MemoryCommandOperation.Admit,
                "disable" => MemoryCommandOperation.Disable,
                "forget" => MemoryCommandOperation.Forget,
                _ => MemoryCommandOperation.Invalid,
            };
            return operation == MemoryCommandOperation.Invalid ? Invalid() : new(operation, session, memory, revision);
        }
        if (verb is "review" && words.Length == 6 && value is null
            && words[5].ToLowerInvariant() is "accept" or "reject")
        {
            return new(MemoryCommandOperation.Review, session, memory, revision,
                words[5].Equals("accept", StringComparison.OrdinalIgnoreCase));
        }
        if (verb is "edit" or "set" && words.Length == 6 && value is not null)
        {
            var candidate = CandidateFor(words[5], value);
            if (MemoryPolicy.ValidateCandidate(candidate) == MemoryReason.None)
            {
                return new(MemoryCommandOperation.Edit, session, memory, revision, Candidate: candidate);
            }
        }
        return Invalid();
    }

    private static MemoryCandidate CandidateFor(string name, string value) => new(name.ToLowerInvariant() switch
    {
        "explicitfact" => MemoryContentClass.ExplicitFact,
        "responsepreference" => MemoryContentClass.ResponsePreference,
        "workflowpreference" => MemoryContentClass.WorkflowPreference,
        "decision" => MemoryContentClass.Decision,
        _ => MemoryContentClass.Unknown,
    }, value);

    private static bool ExactId(string value, out Guid id) =>
        Guid.TryParseExact(value, "D", out id) && id != Guid.Empty
        && value.Equals(id.ToString("D"), StringComparison.OrdinalIgnoreCase);
}
