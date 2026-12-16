using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.Presentation;

/// <summary>Volatile, host-observed filter identities, never evidence-read authority.</summary>
public sealed class DiagnosticIssueContext
{
    internal sealed record Scope(HostId<SessionIdentity> Session, HostId<RequestIdentity> Request, string Trace)
    {
        internal static Scope? Capture()
        {
            // HostActivity.Current is only the live ambient activity, so its Activity is present and not stopped.
            var current = HostActivity.Current;
            return current?.Request is { Origin: RequestOrigin.LocalUi, InvocationId: null } request
                ? new(request.SessionId, request.RequestId, current.Activity!.TraceId.ToHexString()) : null;
        }

        internal EvidenceQuery Query(bool choice) => new()
        {
            Source = choice ? EvidenceSource.Audit : EvidenceSource.Log,
            SessionId = Session,
            RequestId = Request,
            TraceId = Trace,
            ActionId = choice ? "configuration.speech-input-profile" : null,
        };
    }

    private readonly Func<bool> current;
    internal DiagnosticIssueContext(Scope setup, Scope? choice, bool preferChoice, Func<bool> current)
    {
        SetupQuery = setup.Query(choice: false);
        ChoiceQuery = choice?.Query(choice: true);
        PreferChoice = preferChoice && choice is not null;
        this.current = current;
    }

    internal EvidenceQuery SetupQuery { get; }
    internal EvidenceQuery? ChoiceQuery { get; }
    internal bool PreferChoice { get; }
    public bool IsCurrent => current();
    public override string ToString() => nameof(DiagnosticIssueContext);
}
