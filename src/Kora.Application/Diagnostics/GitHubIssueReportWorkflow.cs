using Kora.Application.Network.ExternalBrowser;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Network.ExternalBrowser;

namespace Kora.Application.Diagnostics;

public sealed class GitHubIssueReportWorkflow(
    IGitHubIssueLookup issues, IExternalBrowserNetworkPolicy network, ExternalBrowserWorkflow browser,
    ISecurityAuditLog audit, TimeProvider time)
{
    public sealed class VoiceReview
    {
        internal VoiceReview(GitHubExceptionReport report, Func<bool> current, DateTimeOffset expires)
        { Report = report; Current = current; Expires = expires; }

        internal GitHubExceptionReport Report { get; }
        internal Func<bool> Current { get; }
        internal DateTimeOffset Expires { get; }
        internal HostRequest? Readback { get; set; }
        internal int Consumed;
    }

    public const string LookupVoiceDisclosure = "Check GitHub using only this exception report's fingerprint at api.github.com. "
        + "No report, exception content, stack trace or path is sent by the lookup. Nothing is posted. "
        + "Privacy, offline and local-only policy can deny the request. "
        + "Say exception report confirm to check once, or exception report cancel.";

    public VoiceReview PrepareVoiceLookup(GitHubExceptionReport report, Func<bool> current)
    {
        RequireVoice();
        return new(report, current, time.GetUtcNow().AddMinutes(2));
    }

    public void CompleteVoiceReadback(VoiceReview review)
    {
        RequireVoice();
        if (!review.Current() || time.GetUtcNow() >= review.Expires || Volatile.Read(ref review.Consumed) != 0)
        { throw new InvalidOperationException("The exact fingerprint lookup review is no longer current."); }
        review.Readback = HostActivity.RequireCurrent().Request;
    }

    private static void RequireVoice()
    {
        var host = HostActivity.RequireCurrent();
        if (host.Activity!.IsStopped || host.Outcome != HostOperationOutcome.Unknown
            || host.Request.Origin != RequestOrigin.ActivatedVoice)
        { throw new InvalidOperationException("Fingerprint voice review requires original activated voice input."); }
    }

    public async Task<GitHubIssueLookupResult> CheckAsync(
        GitHubExceptionReport report, Func<bool> current, CancellationToken cancellationToken, VoiceReview? voiceReview = null)
    {
        var host = HostActivity.RequireCurrent();
        if (host.Activity!.IsStopped || host.Outcome != HostOperationOutcome.Unknown
            || host.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || host.Request.Origin == RequestOrigin.ActivatedVoice && voiceReview is null)
        {
            throw new InvalidOperationException("Issue lookup requires original native input or a confirmed spoken fingerprint review.");
        }
        if (voiceReview is not null && (Interlocked.Exchange(ref voiceReview.Consumed, 1) != 0
            || !ReferenceEquals(report, voiceReview.Report) || voiceReview.Readback is not { } readback
            || readback == host.Request || !voiceReview.Current() || time.GetUtcNow() >= voiceReview.Expires))
        { throw new InvalidOperationException("The exact spoken fingerprint review is absent, stale or already consumed."); }
        var admission = network.Capture();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30), time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        bool Live() => !linked.IsCancellationRequested && current() && admission.Allowed && admission.Current()
            && (voiceReview is null || voiceReview.Current());
        var requested = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation,
            "diagnostics.lookup-github-issue", SecurityAuditOutcome.Requested,
            host.Request.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand
                : SecurityAuditInitiator.LocalUser, "diagnostics.github-issues");
        using var activity = HostActivity.BeginAudit(host.Request, requested);
        audit.Write(requested);
        var outcome = SecurityAuditOutcome.Failed;
        try
        {
            if (!Live()) { throw new InvalidOperationException("Issue lookup denied by host privacy, offline or local-only mode."); }
            var result = await issues.FindAsync(report.Signature.Fingerprint, Live, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (!Live()) { throw new InvalidOperationException("Issue lookup was retired; no result can be presented."); }
            outcome = SecurityAuditOutcome.Succeeded;
            return result;
        }

        catch (OperationCanceledException)
        {
            outcome = SecurityAuditOutcome.Cancelled;
            throw;
        }
        finally
        {
            audit.Write(requested.WithOutcome(outcome));
            activity.Complete(outcome == SecurityAuditOutcome.Succeeded ? HostOperationOutcome.Completed
                : outcome == SecurityAuditOutcome.Cancelled ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
        }
    }

    public ExternalBrowserReview PrepareVoiceIssue(ExternalBrowserDestination destination, Func<bool> current) =>
        browser.PrepareIssue(destination, current);

    public bool IsCurrent(ExternalBrowserReview review) => browser.IsCurrent(review);
    public void CompleteVoiceReadback(ExternalBrowserReview review) => browser.CompleteVoiceReadback(review);
    public void Cancel(ExternalBrowserReview review) => browser.Retire(review.Id);
    public Task<ExternalBrowserLaunchOutcome> ConfirmAsync(ExternalBrowserReview review, Func<bool> current, CancellationToken token) =>
        browser.ConfirmAsync(review.Id, current, token);

    public Task<ExternalBrowserLaunchOutcome> OpenAsync(
        ExternalBrowserDestination destination, Func<bool> current, CancellationToken cancellationToken)
    {
        var review = browser.PrepareIssue(destination, current);
        return browser.ConfirmAsync(review.Id, current, cancellationToken);
    }
}
