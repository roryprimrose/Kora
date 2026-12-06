using System.Globalization;

using Kora.Core.Configuration;

namespace Kora.Application.Diagnostics;

public sealed record ExceptionReportVoiceCommand(ExceptionReportVoiceCommand.Operation? Action, int? IssueNumber = null)
{
    public enum Operation { Check, OpenNew, OpenExisting, Confirm, Cancel }

    public static IReadOnlyList<string> FixedPhrases { get; } =
        ["exception report check", "exception report open new issue", "exception report open issue",
            "exception report confirm", "exception report cancel"];

    public static ExceptionReportVoiceCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim().TrimEnd('.', '?', '!').TrimEnd();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        { text = text[name.Length..].TrimStart(' ', ','); }
        if (!text.StartsWith("exception report", StringComparison.OrdinalIgnoreCase)) { return null; }
        if (input.Length > 1024 || input.Any(char.IsControl)) { return new(Action: null); }
        if (text.StartsWith("exception report open issue ", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(text["exception report open issue ".Length..], NumberStyles.None,
                CultureInfo.InvariantCulture, out var number) && number > 0)
        { return new(Operation.OpenExisting, number); }
        return text.ToLowerInvariant() switch
        {
            "exception report check" => new(Operation.Check),
            "exception report open new issue" => new(Operation.OpenNew),
            "exception report confirm" => new(Operation.Confirm),
            "exception report cancel" => new(Operation.Cancel),
            _ => new(Action: null),
        };
    }
}
