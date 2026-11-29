using System.Collections.Immutable;

using Kora.Core.Conversation.SessionRouting;
using Kora.Core.Hosting;

using static Kora.Application.Hosting.SessionRouting.SessionRoutingReview;

namespace Kora.Application.Hosting.SessionRouting;

internal sealed record VoiceDestinationDecision(
    PreselectedDestination? Preselection, ImmutableArray<SessionRouteDescriptor> Candidates, bool ProposesNew,
    SessionName NewSessionName, RecencyBasis Recency, TimeSpan? LastSelectedIdle, bool OneOffApplied)
{
    internal static SessionName DefaultNewName { get; } = new("New conversation");
}
