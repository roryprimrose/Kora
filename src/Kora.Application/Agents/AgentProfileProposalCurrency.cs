using Kora.Core.Artifacts;

namespace Kora.Application.Agents;

/// <summary>
/// Host-owned currency of one agent-profile authoring proposal: its fixed lifetime and the catalogue observation captured
/// when it started. Currency is not authority; callers still require their own eligibility and input revisions.
/// </summary>
public sealed class AgentProfileProposalCurrency
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private readonly ArtifactCatalogue? catalogue;
    private readonly IReadOnlyList<ArtifactDefinition>? candidates;
    private readonly long useRevision;
    private readonly long failureRevision;
    private readonly TimeProvider clock;
    private readonly DateTimeOffset started;
    private readonly DateTimeOffset expires;

    private AgentProfileProposalCurrency(ArtifactCatalogue? catalogue, TimeProvider clock)
    {
        this.catalogue = catalogue;
        candidates = catalogue?.SourceCandidates;
        useRevision = catalogue?.UseControlRevision ?? 0;
        failureRevision = catalogue?.ReloadFailureRevision ?? 0;
        this.clock = clock;
        started = clock.GetUtcNow();
        expires = started + Lifetime;
    }

    public static AgentProfileProposalCurrency Capture(ArtifactCatalogue? catalogue, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return new(catalogue, clock);
    }

    public bool IsCurrent()
    {
        var now = clock.GetUtcNow();
        return now >= started && now < expires
            && (catalogue is null || !catalogue.IsReloadUnavailable
                && failureRevision == catalogue.ReloadFailureRevision && useRevision == catalogue.UseControlRevision
                && ReferenceEquals(candidates, catalogue.SourceCandidates));
    }
}
