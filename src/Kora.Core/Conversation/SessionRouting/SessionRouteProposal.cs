using System.Collections.Immutable;

namespace Kora.Core.Conversation.SessionRouting;

/// <summary>A typed relatedness proposal. <paramref name="OneOff"/> is advice that the request is a self-contained question.</summary>
public sealed record SessionRouteProposal(
    long ExpectedRevision, SessionRouteMatch Match, ImmutableArray<SessionRouteCandidate> Candidates, bool OneOff = false);
