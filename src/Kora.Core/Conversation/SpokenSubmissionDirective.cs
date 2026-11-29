using System.Text.RegularExpressions;

namespace Kora.Core.Conversation;

/// <summary>Leading spoken phrases that override the Voice submission default for one request.</summary>
public static partial class SpokenSubmissionDirective
{
    public const string Description = "Start a spoken request with \"stop and\", \"stop this and\" or \"instead,\" to stop the running answer "
        + "and send it now, or with \"queue this\", \"queue,\", \"after this,\" or \"when you're done,\" to wait behind it.";

    public static SpokenSubmission Parse(string utterance)
    {
        ArgumentNullException.ThrowIfNull(utterance);
        var match = DirectivePattern().Match(utterance);
        if (!match.Success) { return new(null, utterance); }
        return new(match.Groups["stop"].Success ? PromptSubmissionMode.StopAndSend : PromptSubmissionMode.Queue,
            match.Groups["body"].Value);
    }

    // Ambiguous leading words ("instead", "queue", "after this") require a separator so ordinary prompts keep their text.
    [GeneratedRegex(@"^\s*(?:(?<stop>stop(?:\s+(?:this|that|it))?,?\s+and\b|instead\s*[,:])"
        + @"|queue\s+this\b|queue\s*[,:]|after\s+(?:this|that)\s*[,:]|when\s+you(?:'re|’re|\s+are)\s+(?:done|finished)\s*[,:])"
        + @"[\s,:.]*(?<body>\S.*)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline, 100)]
    private static partial Regex DirectivePattern();
}
