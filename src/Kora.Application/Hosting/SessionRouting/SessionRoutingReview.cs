using System.Collections.Immutable;

using Kora.Core.Conversation;
using Kora.Core.Conversation.SessionRouting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.Hosting.SessionRouting;

public sealed class SessionRoutingReview
{
    /// <summary>The host-owned reason for proposing a destination, never submission authority.</summary>
    public enum PreselectionBasis
    {
        /// <summary>The exact foreground conversation at original voice admission.</summary>
        Foreground,
        Inferred,
        LastSelected,
        /// <summary>The single Active chat named exactly Quick questions, for an advised one-off question.</summary>
        QuickQuestions,
    }

    /// <summary>How the last selected chat's idle time shaped a non-foreground voice proposal.</summary>
    public enum RecencyBasis
    {
        NotApplied,
        SettingsUnavailable,
        ActivityUnavailable,
        Recent,
        IdleKept,
        IdleUnrelated,
        FreshStart,
    }

    public sealed record PreselectedDestination(SessionRouteDescriptor Destination, PreselectionBasis Basis);

    private static readonly SessionName Placeholder = new(SessionName.NewConversationPlaceholder);

    internal SessionRoutingReview(string body, RequestOrigin origin, SessionRouteSnapshot snapshot,
        SessionRouteMatch match, ImmutableArray<SessionRouteDescriptor> candidates, DateTimeOffset expiresAt,
        Func<HostActivity> continuation, PreselectedDestination? preselection = null, bool inferenceFailed = false,
        VoiceDestinationDecision? voice = null, SessionName? proposedName = null)
    {
        Body = body;
        Origin = origin;
        Snapshot = snapshot;
        Match = match;
        Candidates = candidates;
        ExpiresAt = expiresAt;
        Continue = continuation;
        Preselection = preselection;
        InferenceFailed = inferenceFailed;
        ProposesNew = voice?.ProposesNew == true;
        NewSessionName = voice?.NewSessionName ?? proposedName ?? SessionName.Derive(body) ?? Placeholder;
        Recency = voice?.Recency ?? RecencyBasis.NotApplied;
        LastSelectedIdle = voice?.LastSelectedIdle;
        OneOffApplied = voice?.OneOffApplied == true;
    }

    public string Body { get; }
    public RequestOrigin Origin { get; }
    public SessionRouteSnapshot Snapshot { get; }
    public SessionRouteMatch Match { get; }
    public ImmutableArray<SessionRouteDescriptor> Candidates { get; }
    public DateTimeOffset ExpiresAt { get; }
    public PreselectedDestination? Preselection { get; }
    public bool InferenceFailed { get; }
    /// <summary>How the request treats a turn already answering in its destination; resolved before review.</summary>
    public PromptSubmissionMode SubmissionMode { get; internal init; }
    /// <summary>New is the proposed destination; the presented candidates remain one-step corrections.</summary>
    public bool ProposesNew { get; }
    /// <summary>
    /// The name committed only if New is acknowledged: a voice policy name such as Quick questions, else the evaluation's
    /// title, else one derived from the request.
    /// </summary>
    public SessionName NewSessionName { get; }
    public RecencyBasis Recency { get; }
    public TimeSpan? LastSelectedIdle { get; }
    /// <summary>Advice classified the request as a one-off question and the one-off preference chose the proposal.</summary>
    public bool OneOffApplied { get; }
    internal Func<HostActivity> Continue { get; }
}
