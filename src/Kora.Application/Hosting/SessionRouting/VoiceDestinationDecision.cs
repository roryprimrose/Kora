using System.Collections.Immutable;

using Kora.Core.Conversation.SessionRouting;
using Kora.Core.Hosting;

using static Kora.Application.Hosting.SessionRouting.SessionRoutingReview;

namespace Kora.Application.Hosting.SessionRouting;

/// <param name="NewSessionName">A policy-required name for New, such as Quick questions; null leaves naming to the evaluation.</param>
internal sealed record VoiceDestinationDecision(
    PreselectedDestination? Preselection, ImmutableArray<SessionRouteDescriptor> Candidates, bool ProposesNew,
    SessionName? NewSessionName, RecencyBasis Recency, TimeSpan? LastSelectedIdle, bool OneOffApplied);
