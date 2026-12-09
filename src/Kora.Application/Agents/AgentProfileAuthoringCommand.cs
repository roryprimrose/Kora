using Kora.Core.Artifacts;
using Kora.Application.Skills;

namespace Kora.Application.Agents;

public sealed record AgentProfileAuthoringCommand(AgentProfileAuthoringAction Action, string Argument)
{
    public string? Description { get; init; }
    internal OwnedSkillQuestionContinuation? Questions { get; init; }
    public bool IsDialogAnswer => Action is AgentProfileAuthoringAction.GenerateProposal or AgentProfileAuthoringAction.UseProposal
        or AgentProfileAuthoringAction.RejectProposal or AgentProfileAuthoringAction.SaveDraft or AgentProfileAuthoringAction.DiscardDraft
        or AgentProfileAuthoringAction.KeepDraft or AgentProfileAuthoringAction.ReloadOriginal or AgentProfileAuthoringAction.OverwriteOriginal;

    internal sealed record DialogChoice(AgentProfileAuthoringAction Action, string Phrase, string Effect, int Index);
    internal sealed record DialogDecision(string Purpose, string AgentId, string Folder, IReadOnlyList<DialogChoice> Choices,
        Func<bool> Current, Func<int, bool> Choose, CancellationToken Token);

    private static readonly (string Phrase, AgentProfileAuthoringAction Action)[] Routes =
    [
        ("agent author generate proposal", AgentProfileAuthoringAction.GenerateProposal),
        ("agent author use proposal", AgentProfileAuthoringAction.UseProposal),
        ("agent author reject proposal", AgentProfileAuthoringAction.RejectProposal),
        ("agent author save draft", AgentProfileAuthoringAction.SaveDraft),
        ("agent author discard draft", AgentProfileAuthoringAction.DiscardDraft),
        ("agent author keep draft", AgentProfileAuthoringAction.KeepDraft),
        ("agent author reload original", AgentProfileAuthoringAction.ReloadOriginal),
        ("agent author overwrite original", AgentProfileAuthoringAction.OverwriteOriginal),
        ("agent author create ", AgentProfileAuthoringAction.Create),
        ("agent author source ", AgentProfileAuthoringAction.Stage),
        ("agent author describe ", AgentProfileAuthoringAction.Describe),
        ("agent author ask", AgentProfileAuthoringAction.Ask),
        ("agent author inspect ", AgentProfileAuthoringAction.Inspect),
        ("agent author validate", AgentProfileAuthoringAction.Validate),
        ("agent author save as new", AgentProfileAuthoringAction.ReviewSave),
        ("agent author list", AgentProfileAuthoringAction.List),
        ("agent author cancel review", AgentProfileAuthoringAction.CancelReview),
        ("agent author", AgentProfileAuthoringAction.Open),
    ];

    public static IReadOnlyList<string> FixedPhrases { get; } =
        Array.AsReadOnly(Routes.Where(route => !route.Phrase.EndsWith(' ')).Select(route => route.Phrase).ToArray());

    public static AgentProfileAuthoringCommand? Parse(string text)
    {
        const string draft = "agent author draft ";
        if (text.StartsWith(draft, StringComparison.OrdinalIgnoreCase))
        {
            var separator = text.IndexOf(": ", draft.Length, StringComparison.Ordinal);
            if (separator < 0) { throw new InvalidDataException("Use agent author draft <new-id>: <original description>."); }
            var name = OwnedInstructionNames.WriteName(text[draft.Length..separator]);
            return new(AgentProfileAuthoringAction.DraftFromDescription, name) { Description = text[(separator + 2)..] };
        }
        foreach (var (phrase, action) in Routes)
        {
            if (phrase.EndsWith(' ') && text.StartsWith(phrase, StringComparison.OrdinalIgnoreCase))
            {
                var argument = text[phrase.Length..];
                if (action is not (AgentProfileAuthoringAction.Stage or AgentProfileAuthoringAction.Describe))
                { OwnedInstructionNames.WriteName(argument); }
                return new(action, argument);
            }
            if (string.Equals(phrase, text, StringComparison.OrdinalIgnoreCase)) { return new(action, string.Empty); }
        }
        return null;
    }
}
