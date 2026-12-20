using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.Configuration;

public sealed class SessionProviderProposal
{
    internal SessionProviderProposal(SessionProviderDraft draft, SessionProviderOverrides desired, SessionProviderField? field,
        ProviderProfileTuple? effective, DateTimeOffset expiresAt, SessionProviderDraft? source = null,
        SessionHostedProcessingAuthorization? hostedProcessing = null,
        ProviderProfileChangeKind kind = ProviderProfileChangeKind.UserSelection,
        SessionProviderBaseline? resetBaseline = null)
    {
        _ = ProviderProfileChanges.Reason(kind);
        Kind = kind;
        Draft = draft;
        Desired = desired;
        Field = field;
        ResultingEffective = effective;
        ExpiresAt = expiresAt;
        Source = source;
        HostedProcessing = hostedProcessing ?? draft.Saved.HostedProcessing;
        ResetBaseline = resetBaseline;
    }
    public SessionProviderDraft Draft { get; }
    public SessionProviderOverrides Desired { get; }
    public SessionHostedProcessingAuthorization HostedProcessing { get; }
    public bool AuthorizesHostedProcessing => HostedProcessing != Draft.Saved.HostedProcessing;
    public SessionProviderField? Field { get; }
    public ProviderProfileTuple? PreviousEffective => Draft.Effective;
    public ProviderProfileTuple? ResultingEffective { get; }
    public long AppRevision => Draft.AppRevision;
    public SessionProviderDraft? Source { get; }
    public DateTimeOffset ExpiresAt { get; }
    public Guid ConfirmationId { get; } = Guid.NewGuid();
    internal ProviderProfileChangeKind Kind { get; }
    internal SessionProviderBaseline? ResetBaseline { get; }
}
