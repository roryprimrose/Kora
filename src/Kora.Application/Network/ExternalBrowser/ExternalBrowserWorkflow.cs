using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Maintenance;
using Kora.Core.Network.ExternalBrowser;
using Kora.Core.Presentation;
using Kora.Application.Presentation;

namespace Kora.Application.Network.ExternalBrowser;

public sealed class ExternalBrowserWorkflow(
    IExternalBrowserLauncher launcher, IExternalBrowserNetworkPolicy network, ISecurityAuditLog audit, TimeProvider time)
{
    private readonly Lock gate = new();
    private ExternalBrowserReview? pending;
    private long generation;
    private bool active;
    private Task quiescence = Task.CompletedTask;

    public Task RetireAndWaitAsync()
    {
        lock (gate)
        {
            pending?.FinalSource?.Retire();
            pending = null;
            generation++;
#pragma warning disable VSTHRD003 // The launch owner signals an asynchronous TCS; exit yields until that separately owned handshake terminates.
            return quiescence;
#pragma warning restore VSTHRD003
        }
    }

    public ExternalBrowserReview Prepare(WebResultSnapshot snapshot, Func<bool> current)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(current);
        RequireUser();
        lock (gate)
        {
            pending?.FinalSource?.Retire();
            pending = null;
            generation++;
            if (active || !current()) { throw new InvalidOperationException("The exact web-result source or host is unavailable."); }
            var (destination, admission) = AdmitDestination(snapshot.Provenance.FinalAddress);
            return pending = new(snapshot, destination, current, admission, time.GetUtcNow().AddMinutes(2));
        }
    }

    public ExternalBrowserReview Prepare(FinalDocumentNavigationRequest request, Func<bool> current)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(current);
        RequireUser();
        lock (gate)
        {
            pending?.FinalSource?.Retire();
            pending = null;
            generation++;
            if (!request.TryConsume(HostActivity.RequireCurrent().Request) || active
                || !request.IsCurrent || !current())
            { throw new InvalidOperationException("The exact final source or original native action is no longer available."); }
            var (destination, admission) = AdmitDestination(request.Destination);
            return pending = new(destination, () => request.IsCurrent && current(), admission,
                time.GetUtcNow().AddMinutes(2), request);
        }
    }

    public bool IsCurrent(ExternalBrowserReview review)
    {
        lock (gate)
        {
            return ReferenceEquals(pending, review) && time.GetUtcNow() < review.ExpiresAt
                && review.Current() && review.Network.Current();
        }

    }

    internal void CompleteVoiceReadback(ExternalBrowserReview review)
    {
        RequireUser();
        lock (gate)
        {
            if (HostActivity.RequireCurrent().Request.Origin != RequestOrigin.ActivatedVoice || !IsCurrent(review))
            { throw new InvalidOperationException("The exact spoken browser review is no longer current."); }
            review.VoiceReadbackAction = HostActivity.RequireCurrent().Request;
        }
    }

    public ExternalBrowserReview PrepareIssue(ExternalBrowserDestination destination, Func<bool> current)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(current);
        RequireUser(allowVoice: false);
        var address = destination.Address;
        var issue = address.AbsolutePath.StartsWith("/" + CanonicalRelease.Repository + "/issues/", StringComparison.Ordinal)
            ? address.AbsolutePath[("/" + CanonicalRelease.Repository + "/issues/").Length..] : string.Empty;
        if (!string.Equals(address.GetLeftPart(UriPartial.Authority), "https://github.com", StringComparison.Ordinal)
            || !string.Equals(issue, "new", StringComparison.Ordinal) && (!int.TryParse(issue, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var number) || number <= 0))
        {
            throw new InvalidOperationException("Problem reporting can open only the canonical repository's issue pages.");
        }
        lock (gate)
        {
            pending?.FinalSource?.Retire();
            pending = null;
            generation++;
            if (active || !current()) { throw new InvalidOperationException("The original problem-report review is unavailable."); }
            var (admitted, admission) = AdmitDestination(destination.ExactAddress);
            return pending = new(admitted, current, admission, time.GetUtcNow().AddMinutes(2));
        }
    }

    public void Retire()
    {
        lock (gate) { pending?.FinalSource?.Retire(); pending = null; generation++; }
    }

    public void RetireWebResult()
    {
        lock (gate)
        {
            if (pending?.Snapshot is null) { return; }
            pending = null;
            generation++;
        }
    }

    public void Retire(Guid reviewId)
    {
        lock (gate)
        {
            if (pending?.Id != reviewId) { return; }
            pending.FinalSource?.Retire();
            pending = null;
            generation++;
        }
    }

    private (ExternalBrowserDestination Destination, ExternalBrowserNetworkAdmission Admission) AdmitDestination(string address)
    {
        var destination = ExternalBrowserDestination.Validate(address)
            ?? throw new InvalidOperationException("External browsing requires a validated public HTTPS destination without credentials or a fragment.");
        var admission = network.Capture();
        if (!admission.Allowed || !admission.Current())
        { throw new InvalidOperationException("External browsing is unavailable offline or in local-only/unknown mode. No mode was changed."); }
        return (destination, admission);
    }

    public async Task<ExternalBrowserLaunchOutcome> ConfirmAsync(
        Guid reviewId, Func<bool> current, CancellationToken token)
    {
        RequireUser();
        var action = HostActivity.RequireCurrent().Request;
        using var activity = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Tool);
        ExternalBrowserReview? review;
        long admittedGeneration;
        TaskCompletionSource? released = null;
        lock (gate)
        {
            review = pending?.Id == reviewId && !active ? pending : null;
            if (action.Origin == RequestOrigin.ActivatedVoice
                && (review?.VoiceReadbackAction is not { } readback || readback == action))
            { review = null; }
            if (pending is { } rejected && !ReferenceEquals(review, rejected)) { rejected.FinalSource?.Retire(); }
            pending = null;
            admittedGeneration = generation;
            if (review is not null)
            {
                active = true;
                review.IsLaunching = true;
                released = new(TaskCreationOptions.RunContinuationsAsynchronously);
                quiescence = released.Task;
            }
        }
        var requested = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation,
            "network.open-external-browser", SecurityAuditOutcome.Requested,
            action.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser,
            "network.external-browser");
        var requestedWritten = false;
        var terminalAttempted = false;
        var outcome = ExternalBrowserLaunchOutcome.Unknown;
        try
        {
            audit.Write(requested);
            requestedWritten = true;
            bool Live() => review is not null && !token.IsCancellationRequested && current()
                && Interlocked.Read(ref generation) == admittedGeneration && time.GetUtcNow() < review.ExpiresAt
                && review.Current() && review.Network.Current();
            var sourceValid = true;
            if (review?.FinalSource is { } final && Live())
            {
                try { sourceValid = await final.Source.ValidateAsync(token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { sourceValid = false; }
            }
            var result = token.IsCancellationRequested ? ExternalBrowserLaunchOutcome.Cancelled
                : !sourceValid || !Live() ? ExternalBrowserLaunchOutcome.Denied
                : await launcher.LaunchAsync(review!.Destination, Live, token);
            // Revocation cannot undo a request already handed to another application's lifetime.
            if (result == ExternalBrowserLaunchOutcome.Accepted && !Live()) { result = ExternalBrowserLaunchOutcome.Unknown; }
            terminalAttempted = true;
            audit.Write(requested.WithOutcome(result switch
            {
                ExternalBrowserLaunchOutcome.Accepted => SecurityAuditOutcome.Succeeded,
                ExternalBrowserLaunchOutcome.Cancelled => SecurityAuditOutcome.Cancelled,
                ExternalBrowserLaunchOutcome.Denied => SecurityAuditOutcome.Denied,
                ExternalBrowserLaunchOutcome.Failed => SecurityAuditOutcome.Failed,
                _ => SecurityAuditOutcome.Unknown,
            }, result.ToString().ToLowerInvariant()));
            activity.Complete(result == ExternalBrowserLaunchOutcome.Accepted ? HostOperationOutcome.Completed
                : result == ExternalBrowserLaunchOutcome.Cancelled ? HostOperationOutcome.Cancelled
                : result == ExternalBrowserLaunchOutcome.Unknown ? HostOperationOutcome.Unknown : HostOperationOutcome.Failed);
            outcome = result;
            return result;
        }
        catch
        {
            // No successful receipt can be inferred after a launch/audit exception.
            activity.Complete(HostOperationOutcome.Unknown);
            if (requestedWritten && !terminalAttempted)
            { audit.Write(requested.WithOutcome(SecurityAuditOutcome.Unknown, "launch-unconfirmed")); }
            throw;
        }
        finally
        {
            if (review is not null)
            {
                review.Outcome = outcome;
                review.FinalSource?.Retire();
                review.IsLaunching = false;
                lock (gate) { active = false; }
                released!.SetResult();
            }
        }
    }

    private static void RequireUser(bool allowVoice = true)
    {
        var host = HostActivity.RequireCurrent();
        if (host.Activity!.IsStopped || host.Outcome != HostOperationOutcome.Unknown
            || host.Request.Origin != RequestOrigin.LocalUi && !(allowVoice && host.Request.Origin == RequestOrigin.ActivatedVoice))
        { throw new InvalidOperationException("External-browser privacy review requires live local-user input; content cannot launch a browser."); }
    }
}
