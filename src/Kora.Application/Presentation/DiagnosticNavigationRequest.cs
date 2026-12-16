namespace Kora.Application.Presentation;

public sealed class DiagnosticNavigationRequest
{
    private readonly Func<bool> current;
    internal DiagnosticNavigationRequest(DiagnosticIssueContext? issue, Func<bool> current,
        bool offerRecovery, CancellationToken token)
    {
        Issue = issue;
        this.current = current;
        OfferRecovery = offerRecovery;
        Token = token;
    }

    public DiagnosticIssueContext? Issue { get; }
    public bool IsCurrent => !Token.IsCancellationRequested && current() && (Issue?.IsCurrent ?? true);
    internal bool OfferRecovery { get; }
    public CancellationToken Token { get; }
}
