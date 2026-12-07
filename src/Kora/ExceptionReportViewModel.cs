using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Application.Network.ExternalBrowser;
using Kora.Core.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Network.ExternalBrowser;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class ExceptionReportViewModel(
    GitHubExceptionReport report, GitHubIssueReportWorkflow workflow, Func<bool> current, ILogger logger) : ObservableObject
{
    private readonly CancellationTokenSource lifetime = new();
    private IReadOnlyList<GitHubIssueMatch> matches = [];
    private bool checkedIssues;
    private bool busy;
    private bool closed;
    private string status = "Review the report before checking GitHub. Nothing has left this device.";
    private GitHubIssueReportWorkflow.VoiceReview? lookupReview;
    private ExternalBrowserReview? browserReview;
    private HostRequest? readbackAction;
    private Func<bool> voiceAdmission = static () => false;
    private long voiceGeneration;
    private string? reviewedReport;
    private string exactAddress = string.Empty;

    public string ReportText => IsCurrent ? report.Title + "\n\n" + report.CreateBody(matches) : string.Empty;
    public static string Disclosure => GitHubExceptionReport.Disclosure;
    public string Status => status;
    public IReadOnlyList<GitHubIssueMatch> Matches => matches;
    public bool IsCurrent => !closed && current();
    public bool CanCheck => !busy && IsCurrent;
    public bool CanOpenNew => CanCheck && checkedIssues && matches.Count == 0;
    public bool CanOpenRegression => CanCheck && checkedIssues && matches.Count > 0 && matches.All(match => match.Closed);
    public string ExactAddress => exactAddress;
    public bool CanConfirmVoiceReview => CanCheck && readbackAction is not null && voiceAdmission();

    public Task CheckAsync()
    {
        CancelVoiceReview();
        return CheckCoreAsync();
    }

    private async Task CheckCoreAsync(GitHubIssueReportWorkflow.VoiceReview? review = null)
    {
        if (!CanCheck) { return; }
        busy = true;
        checkedIssues = false;
        matches = [];
        status = "Checking open and closed GitHub issues using only the fingerprint.";
        Notify();
        try
        {
            var result = await workflow.CheckAsync(report, () => IsCurrent, lifetime.Token, review);
            if (!IsCurrent) { return; }
            matches = result.Matches;
            checkedIssues = true;
            status = matches.Count == 0
                ? "No matching fingerprint found. Review the report, then approve browser handoff. GitHub may also suggest related issues."
                : "Matching issues found. Open an existing issue to read its status, workaround and fixing-version comments. "
                    + "Closed does not prove a fix; review the version before reporting a possible regression.";
        }
        catch (OperationCanceledException)
        {
            status = "Issue lookup cancelled or timed out. Duplicate status is unknown; no new issue was prepared.";
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            status = "The GitHub duplicate check could not finish. The cause is unknown. Duplicate status is unknown and nothing was posted. Review the report and current network policy before requesting a new duplicate check.";
        }
        finally
        {
            busy = false;
            if (closed) { lifetime.Dispose(); }
            Notify();
        }
    }

    public async Task OpenNewAsync()
    {
        CancelVoiceReview();
        if (!CanOpenNew && !CanOpenRegression) { return; }
        var reviewed = ReportText;
        await CheckAsync();
        if ((!CanOpenNew && !CanOpenRegression) || !string.Equals(reviewed, ReportText, StringComparison.Ordinal))
        {
            status = "The duplicate check changed or failed. Review the current result again; nothing was opened.";
            Notify();
            return;
        }
        await OpenAsync(() => report.NewIssueDestination(matches));
    }

    public Task OpenExistingAsync(GitHubIssueMatch match)
    {
        CancelVoiceReview();
        if (!CanCheck || !checkedIssues || !matches.Contains(match)) { return Task.CompletedTask; }
        return OpenAsync(() => ExternalBrowserDestination.Validate(match.Address.AbsoluteUri)
            ?? throw new InvalidDataException("The selected issue address is unavailable."));
    }

    public string PrepareVoiceReview(ExceptionReportVoiceCommand command, Func<bool> admitted)
    {
        CancelVoiceReview();
        if (!CanCheck) { throw new InvalidOperationException("The problem report is no longer available."); }
        var generation = voiceGeneration;
        voiceAdmission = () => generation == voiceGeneration && IsCurrent && admitted();
        if (command.Action == ExceptionReportVoiceCommand.Operation.Check)
        {
            lookupReview = workflow.PrepareVoiceLookup(report, voiceAdmission);
            status = GitHubIssueReportWorkflow.LookupVoiceDisclosure;
        }
        else
        {
            ExternalBrowserDestination destination;
            if (command.Action == ExceptionReportVoiceCommand.Operation.OpenNew && (CanOpenNew || CanOpenRegression))
            {
                reviewedReport = ReportText;
                lookupReview = workflow.PrepareVoiceLookup(report, voiceAdmission);
                destination = report.NewIssueDestination(matches);
            }
            else if (command.Action == ExceptionReportVoiceCommand.Operation.OpenExisting && checkedIssues
                && matches.SingleOrDefault(match => match.Number == command.IssueNumber) is { } match)
            {
                destination = ExternalBrowserDestination.Validate(match.Address.AbsoluteUri)
                    ?? throw new InvalidDataException("The selected issue address is unavailable.");
            }
            else { throw new InvalidOperationException("Check GitHub first and select an available issue operation."); }
            browserReview = workflow.PrepareVoiceIssue(destination, voiceAdmission);
            exactAddress = destination.ExactAddress;
            status = browserReview.VoiceReadback;
        }
        Notify();
        return status;
    }

    public void CompleteVoiceReadback()
    {
        if (!voiceAdmission()) { throw new InvalidOperationException("The spoken problem-report review was retired."); }
        if (lookupReview is { } lookup) { workflow.CompleteVoiceReadback(lookup); }
        if (browserReview is { } browser) { workflow.CompleteVoiceReadback(browser); }
        readbackAction = HostActivity.RequireCurrent().Request;
        Notify();
    }

    public async Task ConfirmVoiceReviewAsync()
    {
        var lookup = lookupReview;
        var browser = browserReview;
        var reviewed = reviewedReport;
        var admitted = voiceAdmission;
        if (!CanConfirmVoiceReview || readbackAction == HostActivity.RequireCurrent().Request)
        { throw new InvalidOperationException("A separate confirmation of the current spoken review is required."); }
        lookupReview = null;
        browserReview = null;
        readbackAction = null;
        Notify();
        try
        {
            if (lookup is not null) { await CheckCoreAsync(lookup); }
            if (browser is null) { return; }
            if (!admitted() || !workflow.IsCurrent(browser) || reviewed is not null
                && ((!CanOpenNew && !CanOpenRegression) || !string.Equals(reviewed, ReportText, StringComparison.Ordinal)))
            {
                status = "The duplicate check changed or failed, or the review was retired. Review again; nothing was opened.";
                return;
            }
            busy = true;
            Notify();
            var outcome = await workflow.ConfirmAsync(browser, admitted, lifetime.Token);
            ReportBrowserOutcome(outcome);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            status = "The problem-report operation could not be confirmed. Inspect the browser before another request; issue submission is not confirmed.";
        }
        finally
        {
            if (browser is not null) { workflow.Cancel(browser); }
            busy = false;
            if (closed) { lifetime.Dispose(); }
            Notify();
        }
    }

    public void CancelVoiceReview()
    {
        voiceGeneration++;
        if (browserReview is { } browser) { workflow.Cancel(browser); }
        lookupReview = null;
        browserReview = null;
        readbackAction = null;
        reviewedReport = null;
        exactAddress = string.Empty;
        voiceAdmission = static () => false;
        Notify();
    }

    private async Task OpenAsync(Func<ExternalBrowserDestination> destination)
    {
        ExternalBrowserDestination target;
        try { target = destination(); }
        catch (InvalidDataException)
        {
            status = "Browser handoff unavailable: the complete report or issue address exceeds admission limits. No truncation and nothing was opened.";
            Notify();
            return;
        }
        busy = true;
        Notify();
        try
        {
            var outcome = await workflow.OpenAsync(target, () => IsCurrent, lifetime.Token);
            ReportBrowserOutcome(outcome);
        }

        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            status = "The browser handoff could not be confirmed. The browser may have opened; inspect it before another handoff. No issue submission is confirmed.";
        }
        finally
        {
            busy = false;
            if (closed) { lifetime.Dispose(); }
            Notify();
        }
    }

    private void ReportBrowserOutcome(ExternalBrowserLaunchOutcome outcome) =>
        status = outcome switch
        {
            ExternalBrowserLaunchOutcome.Accepted => "Windows accepted the GitHub browser handoff. No issue submission is verified. "
                + "Sign in, review or edit the report, then select Create on GitHub to post.",
            ExternalBrowserLaunchOutcome.Denied => $"Browser handoff denied by current review, privacy or network policy. Nothing was posted by {AssistantNameDisplay.Current.Name}.",
            ExternalBrowserLaunchOutcome.Cancelled => "Browser handoff cancelled. No issue submission is verified.",
            ExternalBrowserLaunchOutcome.Failed => "Browser handoff failed. No issue submission is verified.",
            _ => "Browser handoff outcome unknown. It may have opened; do not retry without checking the browser. No issue submission is verified.",
        };

    public void Close()
    {
        if (closed) { return; }
        closed = true;
        CancelVoiceReview();
        lifetime.Cancel();
        if (!busy) { lifetime.Dispose(); }
        matches = [];
        checkedIssues = false;
        Notify();
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(ReportText));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Matches));
        OnPropertyChanged(nameof(CanCheck));
        OnPropertyChanged(nameof(CanOpenNew));
        OnPropertyChanged(nameof(CanOpenRegression));
        OnPropertyChanged(nameof(CanConfirmVoiceReview));
        OnPropertyChanged(nameof(ExactAddress));
    }
}
