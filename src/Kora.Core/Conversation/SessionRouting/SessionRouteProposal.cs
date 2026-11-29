using System.Collections.Immutable;

using Kora.Core.Hosting;

namespace Kora.Core.Conversation.SessionRouting;

/// <param name="Name">The evaluation's title for a new session; inert content, never a destination or authority.</param>
public sealed record SessionRouteProposal(
    long ExpectedRevision, SessionRouteMatch Match, ImmutableArray<SessionRouteCandidate> Candidates,
    SessionName? Name = null);
