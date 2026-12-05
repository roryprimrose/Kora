using Kora.Application.Diagnostics;
using Kora.Application.Network.ExternalBrowser;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Network.ExternalBrowser;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public sealed record ExternalBrowserVoiceTarget(
        Func<bool> IsCurrent, Func<Task<ExternalBrowserReview>> PrepareAsync, Action<ExternalBrowserReview> Show);

    private readonly Dictionary<object, Func<IReadOnlyList<ExternalBrowserVoiceTarget>>> finalBrowserVoiceTargets = [];
    private ExternalBrowserReview? browserVoiceReview;
    private Func<bool> browserVoiceAdmission = static () => false;
    private long browserVoiceBinding;
    private bool browserVoicePending;
    private bool IsExternalBrowserSourceIdle(RequestOrigin origin) =>
        !IsBusy || origin == RequestOrigin.ActivatedVoice && Volatile.Read(ref pushToTalkHeld) != 0;

    public event EventHandler<ExternalBrowserReview>? ExternalBrowserVoiceReviewRequested;

    public void BindFinalExternalBrowserVoice(object owner, Func<IReadOnlyList<ExternalBrowserVoiceTarget>> capture)
    {
        finalBrowserVoiceTargets.Add(owner, capture);
        Interlocked.Increment(ref browserVoiceBinding);
    }

    public void UnbindFinalExternalBrowserVoice(object owner)
    {
        finalBrowserVoiceTargets.Remove(owner);
        Interlocked.Increment(ref browserVoiceBinding);
    }

    private async Task ExecuteExternalBrowserVoiceCommandAsync(
        ExternalBrowserVoiceCommand command, string input, SecurityAuditInitiator initiator)
    {
        const string refused = "External browser voice command refused. Use one exact current admitted source outside protected calls. Nothing was opened; no automatic retry.";
        var admission = ObserveQuestionVoiceAdmission();
        var name = assistantNameConfiguration.Get().Revision;
        var binding = Interlocked.Read(ref browserVoiceBinding);
        var owner = auditImpactOwnerRevision();
        bool Eligible() => admission is not null && ObserveQuestionVoiceAdmission() == admission
            && !disposed && CanRevealPrivatePresentation && IsCallMutationHostEligible
            && !IsProtectedCall && HasVoiceConsent && name == assistantNameConfiguration.Get().Revision
            && binding == Interlocked.Read(ref browserVoiceBinding) && owner == auditImpactOwnerRevision();
        if (browserVoicePending) { Transcript = refused; return; }
        if (command.Action is null || initiator != SecurityAuditInitiator.VoiceCommand
            || OriginalOrigin(initiator) != RequestOrigin.ActivatedVoice
            || !isAssistantNameAvailable || !HasCurrentNameActivation(input) || !Eligible())
        {
            CancelExternalBrowserVoiceReview();
            Transcript = refused;
            return;
        }

        browserVoicePending = true;
        bool? reply = null;
        try
        {
            if (command.Action == ExternalBrowserVoiceCommand.Operation.Cancel)
            {
                CancelExternalBrowserVoiceReview();
                Transcript = "External browser review cancelled. Nothing was opened.";
                return;
            }
            if (command.Action == ExternalBrowserVoiceCommand.Operation.Confirm)
            {
                var review = browserVoiceReview;
                var current = browserVoiceAdmission;
                browserVoiceReview = null;
                browserVoiceAdmission = static () => false;
                if (review is null || !current() || !IsExternalBrowserReviewCurrent(review))
                {
                    if (review is not null) { CancelExternalBrowserReview(review.Id); }
                    Transcript = refused;
                    return;
                }
                var outcome = await externalBrowser!.ConfirmAsync(review.Id,
                    () => Eligible() && current(), CancellationToken.None);
                ReportWebResultDetailStatus(FormatExternalBrowserOutcome(outcome));
                Transcript = WebResultDetailStatus;
                return;
            }

            CancelExternalBrowserVoiceReview();
            var targets = finalBrowserVoiceTargets.Values.SelectMany(capture => capture())
                .Where(target => target.IsCurrent()).ToList();
            if (WebResultDetailsReference is { } reference && ExternalBrowserVoiceReviewRequested is { } show)
            {
                targets.Add(new(() => WebResultDetailsReference == reference,
                    () => Task.FromResult(PrepareExternalBrowser(reference)),
                    review => show(this, review)));
            }
            if (targets.Count != 1) { Transcript = refused; return; }
            var target = targets[0];
            var prepared = await target.PrepareAsync();
            browserVoiceReview = prepared;
            browserVoiceAdmission = () => Eligible() && target.IsCurrent();
            if (!browserVoiceAdmission() || !IsExternalBrowserReviewCurrent(prepared))
            { CancelExternalBrowserVoiceReview(); Transcript = refused; return; }
            target.Show(prepared);
            Transcript = prepared.VoiceReadback;
            ReportWebResultDetailStatus(prepared.VoiceReadback);
            reply = await SpeakExactQuestionAsync(prepared.VoiceReadback,
                () => browserVoiceAdmission() && IsExternalBrowserReviewCurrent(prepared),
                new("confirm external browser", "cancel external browser"), CancellationToken.None);
            if (!browserVoiceAdmission()) { CancelExternalBrowserVoiceReview(); Transcript = refused; return; }
            externalBrowser!.CompleteVoiceReadback(prepared);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            CancelExternalBrowserVoiceReview();
            ApplicationLog.Error(logger, exception, "Reviewing or confirming the exact external browser destination");
            Transcript = "External browser operation unconfirmed. It may have opened if handed to Windows; no automatic retry.";
        }
        finally { browserVoicePending = false; }
        if (reply is { } confirm)
        {
            await Kora.Application.Hosting.HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice,
                () => ExecuteExternalBrowserVoiceCommandAsync(
                    new(confirm ? ExternalBrowserVoiceCommand.Operation.Confirm : ExternalBrowserVoiceCommand.Operation.Cancel),
                    AssistantName + ", " + (confirm ? "confirm" : "cancel") + " external browser",
                    SecurityAuditInitiator.VoiceCommand));
        }
    }

    private void CancelExternalBrowserVoiceReview()
    {
        if (browserVoiceReview is { } review) { CancelExternalBrowserReview(review.Id); }
        browserVoiceReview = null;
        browserVoiceAdmission = static () => false;
    }

    public string FormatExternalBrowserOutcome(ExternalBrowserLaunchOutcome outcome) => outcome switch
    {
        ExternalBrowserLaunchOutcome.Accepted => $"Windows accepted the external-browser request. Page loading is not verified; {AssistantName} cannot stop or close its lifecycle.",
        ExternalBrowserLaunchOutcome.Failed => "Windows declined the external-browser request. No page load was verified.",
        ExternalBrowserLaunchOutcome.Denied => "External-browser opening denied: review, source, privacy or network admission changed.",
        ExternalBrowserLaunchOutcome.Cancelled => "External-browser opening cancelled before launch.",
        _ => $"External-browser launch outcome unknown. It may have opened; {AssistantName} cannot stop or close it. No automatic retry.",
    };
}
