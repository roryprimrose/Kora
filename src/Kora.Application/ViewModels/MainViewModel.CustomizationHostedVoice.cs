using Kora.Application.Definitions;
using Kora.Application.Diagnostics;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public sealed record CustomizationHostedReviewTarget(string Choice, string Text, Func<bool> IsCurrent,
        Func<bool, RequestOrigin, Func<bool>, Task> AnswerAsync);

    private CustomizationHostedReviewTarget? customizationHostedReview;
    private bool customizationHostedReplyPending;

    public Func<bool> CaptureCustomizationHostedConfiguration()
    {
        var mode = providerModeConfiguration?.Get();
        var profile = providerProfileConfiguration?.Get();
        return () => providerModeConfiguration?.Get() == mode && providerProfileConfiguration?.Get() == profile;
    }

    public Func<bool> CaptureCustomizationHostedVoiceEligibility()
    {
        var channel = CaptureCustomizationVoiceEligibility();
        var name = assistantNameConfiguration.Get().Revision;
        return () => IsVoiceEnabled && channel() && assistantNameConfiguration.Get().Revision == name;
    }

    public void BindCustomizationHostedReview(CustomizationHostedReviewTarget target)
    {
        if (customizationHostedReview is not null)
        { throw new InvalidOperationException("One exact selected-source review already owns the reply target."); }
        customizationHostedReview = target;
    }

    public void ReleaseCustomizationHostedReview(CustomizationHostedReviewTarget target)
    {
        if (ReferenceEquals(customizationHostedReview, target)) { customizationHostedReview = null; }
    }

    private async Task AnswerCustomizationHostedReview(CustomizationCommand command, Func<bool> admitted)
    {
        const string refused = "Selected hosted-source reply refused. Use the exact current review; no decision was committed.";
        var target = customizationHostedReview;
        var origin = HostActivity.RequireCurrent().Request.Origin;
        var call = CallPolicyRevision;
        var owner = Interlocked.Read(ref voiceOwnershipBindingRevision);
        var name = assistantNameConfiguration.Get().Revision;
        bool Current() => !disposed && admitted() && ReferenceEquals(customizationHostedReview, target)
            && target!.IsCurrent() && CanRevealPrivatePresentation && IsHostInputEligible
            && CallPolicyRevision == call && assistantNameConfiguration.Get().Revision == name
            && (origin != RequestOrigin.ActivatedVoice || IsVoiceEnabled && voiceOwnershipEligible()
                && owner == Interlocked.Read(ref voiceOwnershipBindingRevision)
                && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls));
        if (target is null || customizationHostedReplyPending
            || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || origin == RequestOrigin.ActivatedVoice && !command.HasActivation
            || !string.Equals(command.Text, target.Choice, StringComparison.Ordinal)
                && command.Text is not "Cancel selected hosted request" || !Current())
        { Transcript = refused; return; }
        customizationHostedReplyPending = true;
        try
        {
            if (origin == RequestOrigin.ActivatedVoice)
            { await SpeakExactQuestionAsync(target.Text + "\nDecision: " + command.Text, Current, CancellationToken.None); }
            if (!Current()) { Transcript = refused; return; }
            await target.AnswerAsync(string.Equals(command.Text, target.Choice, StringComparison.Ordinal), origin, Current);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Answering the selected hosted-source review");
            Transcript = refused;
        }
        finally { customizationHostedReplyPending = false; }
    }
}
