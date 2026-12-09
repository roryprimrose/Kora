using System.Collections.Immutable;
using System.Diagnostics;

using Kora.Core.Diagnostics;

namespace Kora.Core.Hosting;

/// <summary>One host-captured user answer, bound to an immutable review and its session.</summary>
public sealed record DecisionAnswer
{
    private DecisionAnswer(Guid decisionId, HostId<SessionIdentity> sessionId, long decisionRevision,
        RequestOrigin reviewOrigin, RequestOrigin answerChannel, bool accepted, ActivityContext cause)
    {
        DecisionId = decisionId;
        SessionId = sessionId;
        DecisionRevision = decisionRevision;
        ReviewOrigin = reviewOrigin;
        AnswerChannel = answerChannel;
        Accepted = accepted;
        Causes = [new(cause)];
    }

    public Guid DecisionId { get; }
    public HostId<SessionIdentity> SessionId { get; }
    public long DecisionRevision { get; }
    public RequestOrigin ReviewOrigin { get; }
    public RequestOrigin AnswerChannel { get; }
    public bool Accepted { get; }
    public ImmutableArray<ActivityLink> Causes { get; }

    public static DecisionAnswer Capture(Guid decisionId, HostId<SessionIdentity> sessionId, long decisionRevision,
        RequestOrigin? reviewOrigin, bool accepted)
    {
        var host = HostActivity.RequireCurrent();
        if (decisionId == Guid.Empty || sessionId.Value == Guid.Empty || decisionRevision < 0)
        {
            throw new ArgumentException("An exact session, decision and revision are required.", nameof(decisionId));
        }
        if (reviewOrigin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || host.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || host.Request.InvocationId is not null)
        {
            throw new InvalidOperationException("Only original user input may answer a user review.");
        }
        return new(decisionId, sessionId, decisionRevision, reviewOrigin.Value, host.Request.Origin, accepted,
            host.Activity!.Context);
    }
}
