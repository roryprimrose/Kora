namespace Kora.Core.Conversation;

/// <summary>Device-local defaults for keyboard, Send button and voice-submitted prompts.</summary>
public sealed record PromptSubmissionDefaults(PromptSubmissionMode Send, PromptSubmissionMode Voice)
{
    public bool EnterSubmits { get; init; } = true;

    public static PromptSubmissionDefaults Default { get; } = new(PromptSubmissionMode.Queue, PromptSubmissionMode.Queue);

    public static PromptSubmissionDefaults? Parse(string? value)
    {
        if (value is null) { return null; }
        var parts = value.Split(';');
        if (parts.Length is not (2 or 3) || !parts[0].StartsWith("Send=", StringComparison.Ordinal)
            || !parts[1].StartsWith("Voice=", StringComparison.Ordinal))
        { throw Invalid(); }
        var enterSubmits = parts.Length == 2 || (parts[2] switch
        {
            "EnterSubmits=True" => true,
            "EnterSubmits=False" => false,
            _ => throw Invalid(),
        });
        return new(ParseMode(parts[0]["Send=".Length..]), ParseMode(parts[1]["Voice=".Length..]))
        { EnterSubmits = enterSubmits };
    }

    public string Format() => "Send=" + Format(Send) + ";Voice=" + Format(Voice)
        + (EnterSubmits ? ";EnterSubmits=True" : ";EnterSubmits=False");

    /// <summary>Applies any leading spoken phrase, otherwise the Voice default.</summary>
    public SpokenSubmission ResolveVoice(string utterance)
    {
        var spoken = SpokenSubmissionDirective.Parse(utterance);
        return spoken with { Mode = spoken.Mode ?? Voice };
    }

    public static string Describe(PromptSubmissionMode mode) => mode switch
    {
        PromptSubmissionMode.Queue => "Queue after the running answer",
        PromptSubmissionMode.StopAndSend => "Stop the running answer and send",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    public static string Format(PromptSubmissionMode mode) => mode switch
    {
        PromptSubmissionMode.Queue => "Queue",
        PromptSubmissionMode.StopAndSend => "StopAndSend",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    private static PromptSubmissionMode ParseMode(string text) => text switch
    {
        "Queue" => PromptSubmissionMode.Queue,
        "StopAndSend" => PromptSubmissionMode.StopAndSend,
        _ => throw Invalid(),
    };

    private static InvalidDataException Invalid() =>
        new("The saved prompt submission defaults are invalid; inspect saved state before repair.");
}
