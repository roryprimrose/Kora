using Kora.Core.Providers;

namespace Kora.Application.Configuration;

/// <summary>
/// Deterministic model-change phrases. Names are spoken text resolved later against current catalogues; every change
/// is read back and needs a separate "confirm model change".
/// </summary>
public sealed record ModelChangeCommand(ModelChangeKind Kind, ProviderService? Service = null, string? Name = null, string? Option = null)
{
    private const string ThisChat = " for this chat";

    public static IReadOnlyList<string> FixedPhrases { get; } = Array.AsReadOnly(
        new[]
        {
            "confirm model change", "cancel model change", "use the app default for this chat", "use app defaults for this chat",
            Kora.Core.Tools.SessionModelProposal.ReviewPhrase,
        }
            .Concat(ModelPhraseText.ServiceNames.SelectMany(name => new[]
            {
                "use " + name.Spoken, "use " + name.Spoken + ThisChat, "switch this chat to " + name.Spoken, "use " + name.Spoken + " by default",
            })).ToArray());

    public static ModelChangeCommand? Parse(string input, string assistantName)
    {
        if (ModelPhraseText.Normalize(input, assistantName) is not { } text || !(text.StartsWith("use ", StringComparison.Ordinal)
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

    private static string? Between(string text, string prefix, string suffix) =>
        text.Length > prefix.Length + suffix.Length && text.StartsWith(prefix, StringComparison.Ordinal)
            && text.EndsWith(suffix, StringComparison.Ordinal)
            ? text[prefix.Length..(text.Length - suffix.Length)] : null;
}
