namespace Kora.Core.Actions;

/// <summary>Inert inventory metadata, not invocation, availability or authorization.</summary>
public sealed record ActionDescriptor
{
    [Flags]
    public enum Target
    {
        None = 0,
        Application = 1,
        ExactId = 2,
        SelectedSession = 4,
        NumberedSnapshot = 8,
        FocusedSurface = 16,
        PendingDecision = 32,
        NamedSession = 64,
    }

    public ActionDescriptor(string id, Target targetKind, ActionLanes callerLanes,
        ActionRiskClass riskClass, string owningHandler, string owningParser, IReadOnlyList<string> aliases)
    {
        // Model is reserved for a separately admitted catalogue, not this user-route inventory.
        const ActionLanes userLanes = ActionLanes.UserClick | ActionLanes.UserVoice | ActionLanes.UserText;
        if (callerLanes == ActionLanes.None || (callerLanes & ~userLanes) != ActionLanes.None)
        { throw new ArgumentOutOfRangeException(nameof(callerLanes), "The action inventory admits user lanes only."); }
        Id = id;
        TargetKind = targetKind;
        CallerLanes = callerLanes;
        RiskClass = riskClass;
        OwningHandler = owningHandler;
        OwningParser = owningParser;
        Aliases = aliases;
    }

    public string Id { get; }
    public Target TargetKind { get; }
    public ActionLanes CallerLanes { get; }
    public ActionRiskClass RiskClass { get; }
    public string OwningHandler { get; }
    public string OwningParser { get; }
    public IReadOnlyList<string> Aliases { get; }
    public IReadOnlyList<string> Templates { get; init; } = [];
    public string? PendingReason { get; init; }
}
