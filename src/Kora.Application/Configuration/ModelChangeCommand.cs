using System.Globalization;
using Kora.Core.Providers;

namespace Kora.Application.Configuration;

/// <summary>
/// Deterministic model-change phrases. Names are spoken text resolved later against current catalogues; every change
/// is read back and needs separate confirmation. "Number N" and "option N" answer a persistent model-change list.
/// </summary>
public sealed record ModelChangeCommand(ModelChangeKind Kind, ProviderService? Service = null, string? Name = null, string? Option = null,
    int? Number = null)
{
    private const string ThisChat = " for this chat";
    private const string ThisRequest = " for this request only";
    public string? RequestContext { get; init; }
    public bool IsRequestOnly => Kind is ModelChangeKind.RequestOnly or ModelChangeKind.RequestConfirm or ModelChangeKind.RequestCancel;
    private static readonly string[] ListedWords = ["one", "two", "three", "four", "five", "six"];

    public static IReadOnlyList<string> FixedPhrases { get; } = Array.AsReadOnly(
        new[]
        {
            "confirm model change", "cancel model change", "use the app default for this chat", "use app defaults for this chat",
            "confirm request model", "cancel request model",
            "use the app default for this session", "use app defaults for this session",
            Kora.Core.Tools.SessionModelProposal.ReviewPhrase,
        }
            .Concat(ModelPhraseText.ServiceNames.SelectMany(name => new[]
            {
                "use " + name.Spoken, "use " + name.Spoken + ThisChat, "switch this chat to " + name.Spoken, "use " + name.Spoken + " by default",
                "use " + name.Spoken + " for this session", "switch this session to " + name.Spoken,
            }))
            .Concat(ListedWords.SelectMany(word => new[] { "number " + word, "option " + word })).ToArray());

    public static ModelChangeCommand? Parse(string input, string assistantName)
    {
        if (ModelPhraseText.Normalize(input, assistantName) is not { } text) { return null; }
        if (string.Equals(text, "confirm request model", StringComparison.Ordinal)) { return new(ModelChangeKind.RequestConfirm); }
        if (string.Equals(text, "cancel request model", StringComparison.Ordinal)) { return new(ModelChangeKind.RequestCancel); }
        if (text.StartsWith("use ", StringComparison.Ordinal) && text.EndsWith(ThisRequest, StringComparison.Ordinal))
        { return ParseRequestOnly(text[4..^ThisRequest.Length]); }
        if (text.StartsWith("switch this session to ", StringComparison.Ordinal))
        {
            text = "switch this chat to " + text["switch this session to ".Length..];
        }
        if (text.EndsWith(" for this session", StringComparison.Ordinal))
        {
            text = text[..^" for this session".Length] + ThisChat;
        }
        if (Listed(text) is { } number) { return new(ModelChangeKind.ChooseListed, Number: number); }
        if (!(text.StartsWith("use ", StringComparison.Ordinal)
            || text.StartsWith("make ", StringComparison.Ordinal) || text.StartsWith("switch this chat to ", StringComparison.Ordinal)
            || text.EndsWith(" model change", StringComparison.Ordinal)
            || string.Equals(text, Kora.Core.Tools.SessionModelProposal.ReviewPhrase, StringComparison.Ordinal)))
        { return null; }
        switch (text)
        {
            case "confirm model change": return new(ModelChangeKind.Confirm);
            case "cancel model change": return new(ModelChangeKind.Cancel);
            case "use the app default for this chat" or "use app defaults for this chat": return new(ModelChangeKind.SessionReset);
            case Kora.Core.Tools.SessionModelProposal.ReviewPhrase: return new(ModelChangeKind.ReviewSuggestion);
        }
        if (Between(text, "switch this chat to ", string.Empty) is { } switched && ModelPhraseText.Service(switched) is { } switchedService)
        { return new(ModelChangeKind.SessionService, switchedService); }
        if (Between(text, "use ", " by default") is { } appService && ModelPhraseText.Service(appService) is { } defaultService)
        { return new(ModelChangeKind.AppService, defaultService); }
        if (Between(text, "make ", string.Empty) is { } made && made.LastIndexOf(" my default for ", StringComparison.Ordinal) is var split and > 0
            && ModelPhraseText.Service(made[(split + " my default for ".Length)..]) is { } madeService)
        { return new(ModelChangeKind.AppModel, madeService, made[..split]); }
        var target = Between(text, "use ", ThisChat) ?? Between(text, "use ", string.Empty);
        if (target is null) { return null; }
        if (ModelPhraseText.Service(target) is { } service) { return new(ModelChangeKind.SessionService, service); }
        if (Between(target, string.Empty, " effort") is { } withEffort && withEffort.LastIndexOf(" with ", StringComparison.Ordinal) is var with and > 0)
        { return new(ModelChangeKind.SessionModel, Name: withEffort[..with], Option: withEffort[(with + " with ".Length)..]); }
        if (!text.EndsWith(ThisChat, StringComparison.Ordinal)) { return null; }
        if (Between(target, string.Empty, " effort") is { } effort) { return new(ModelChangeKind.SessionEffort, Option: effort); }
        if (Between(target, "the ", " context") is { } context) { return new(ModelChangeKind.SessionContext, Option: context); }
        return new(ModelChangeKind.SessionModel, Name: target);
    }

    private static ModelChangeCommand ParseRequestOnly(string text)
    {
        string? effort = null;
        string? context = null;
        var with = text.LastIndexOf(" with ", StringComparison.Ordinal);
        if (with >= 0)
        {
            var options = text[(with + 6)..];
            text = text[..with];
            var and = options.IndexOf(" effort and ", StringComparison.Ordinal);
            if (and >= 0 && options.EndsWith(" context", StringComparison.Ordinal))
            {
                effort = options[..and];
                context = options[(and + 12)..^8];
            }
            else if (options.EndsWith(" effort", StringComparison.Ordinal)) { effort = options[..^7]; }
            else { effort = options; }
        }
        ProviderService? service = null;
        var from = text.LastIndexOf(" from ", StringComparison.Ordinal);
        if (from >= 0 && ModelPhraseText.Service(text[(from + 6)..]) is { } provider)
        {
            service = provider;
            text = text[..from];
        }
        return new(ModelChangeKind.RequestOnly, service, text, effort) { RequestContext = context };
    }

    /// <summary>"number two", "option 2": one whole number naming a listed entry. Range is checked against the list.</summary>
    private static int? Listed(string text)
    {
        var rest = text.StartsWith("number ", StringComparison.Ordinal) ? text["number ".Length..]
            : text.StartsWith("option ", StringComparison.Ordinal) ? text["option ".Length..] : null;
        if (rest is null) { return null; }
        var tokens = ProviderSpokenNames.Tokens(rest);
        return tokens.Length == 1 && tokens[0].Length <= 2
            && int.TryParse(tokens[0], NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? number : null;
    }

    private static string? Between(string text, string prefix, string suffix) =>
        text.Length > prefix.Length + suffix.Length && text.StartsWith(prefix, StringComparison.Ordinal)
            && text.EndsWith(suffix, StringComparison.Ordinal)
            ? text[prefix.Length..(text.Length - suffix.Length)] : null;
}
