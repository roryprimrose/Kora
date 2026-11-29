using System.Collections.Immutable;

using Kora.Core.Hosting;

namespace Kora.Core.Conversation.SessionRouting;

/// <summary>A typed relatedness proposal. <paramref name="OneOff"/> is advice that the request is a self-contained question.</summary>
/// <param name="Name">The evaluation's title for a new session; inert content, never a destination or authority.</param>
public sealed record SessionRouteProposal(
    long ExpectedRevision, SessionRouteMatch Match, ImmutableArray<SessionRouteCandidate> Candidates, bool OneOff = false,
    SessionName? Name = null);
