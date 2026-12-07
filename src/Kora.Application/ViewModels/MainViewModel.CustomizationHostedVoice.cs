using Kora.Application.Definitions;
using Kora.Application.Diagnostics;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public sealed record CustomizationHostedReviewTarget(string Choice, string Text, Func<bool> IsCurrent,
        Func<bool, RequestOrigin, Func<bool>, Task> AnswerAsync)
    {
        public string? Readback { get; init; }
        public IReadOnlyList<string>? Choices { get; init; }
        public string? DecisionReadback { get; init; }
        public Func<string, RequestOrigin, Func<bool>, Task>? AnswerChoiceAsync { get; init; }
        public bool IsAuthoring { get; init; }
        public CustomizationVoiceRequest.AuthoringDecision? AuthoringDecision { get; init; }
    }

    private sealed record CustomizationItemDecisionCapture(Func<bool> StableInput, Func<bool> Channel)
    {
        internal bool IsCurrent() => StableInput() && Channel();
    }

    public Func<bool> CaptureCustomizationItemDecision()
    {
        var input = CaptureManualCallInput(RequestOrigin.ActivatedVoice, CallPolicyRevision);
        return new CustomizationItemDecisionCapture(
            CaptureSkillReviewEligibility(input with { Eligible = input.SkillQuestionEligible }),
            CaptureCustomizationHostedVoiceEligibility()).IsCurrent;
    }

    private long customizationItemAnswerRevision;

    public Func<bool> CaptureCustomizationItemObservation()
    {
        var text = CommandText;
        var inputRevision = Interlocked.Read(ref promptInputRevision);
        var answers = Interlocked.Read(ref customizationItemAnswerRevision);
        var input = CaptureManualCallInput(HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi, CallPolicyRevision);
        var stable = CaptureSkillReviewEligibility(input with { Eligible = input.SkillQuestionEligible });
        var name = assistantNameConfiguration.Get().Revision;
        return () => stable() && CanRevealPrivatePresentation && !IsProtectedCall
            && assistantNameConfiguration.Get().Revision == name
            && string.Equals(CommandText, text, StringComparison.Ordinal)
            && inputRevision + Interlocked.Read(ref customizationItemAnswerRevision) - answers
                == Interlocked.Read(ref promptInputRevision);
    }

    private CustomizationHostedReviewTarget? customizationHostedReview;
    private bool customizationHostedReplyPending;
    private bool customizationReadbackCompleted;
    private bool customizationAuthoringBusy;

    public bool IsCustomizationAuthoringReply(string text) => customizationHostedReview is { IsAuthoring: true } target
        && CustomizationCommand.Parse(text, AssistantName) is { Operation: "HostedDecision" } command
        && target.Choices?.Contains(command.Text, StringComparer.Ordinal) == true;

    public Func<bool> CaptureCustomizationAuthoringObservation()
    {
        var text = CommandText;
        var inputRevision = Interlocked.Read(ref promptInputRevision);
        var answers = Interlocked.Read(ref customizationItemAnswerRevision);
        var admission = CaptureManualCallInput(HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi, CallPolicyRevision);
        var input = CaptureSkillReviewEligibility(admission with { Eligible = admission.SkillQuestionEligible });
        var name = assistantNameConfiguration.Get().Revision;
        var configuration = CaptureCustomizationHostedConfiguration();
        return () =>
        {
            var currentText = CommandText;
            if (IsCustomizationAuthoringReply(currentText)) { text = currentText; }
            return input() && CanRevealPrivatePresentation && !IsProtectedCall
                && assistantNameConfiguration.Get().Revision == name && configuration()
                && string.Equals(currentText, text, StringComparison.Ordinal)
                && inputRevision + Interlocked.Read(ref customizationItemAnswerRevision) - answers
                    == Interlocked.Read(ref promptInputRevision);
        };
    }

    private Func<bool> CaptureCustomizationReviewContinuation()
    {
        var input = CaptureManualCallInput(RequestOrigin.ActivatedVoice, CallPolicyRevision);
        var stable = CaptureSkillReviewEligibility(input with { Eligible = input.SkillQuestionEligible });
        var channel = CaptureCustomizationHostedVoiceEligibility();
        return () => stable() && channel();
    }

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
        customizationReadbackCompleted = false;
        customizationAuthoringBusy = target.IsAuthoring && IsBusy;
        if (customizationAuthoringBusy) { IsBusy = false; }
    }

    public async Task ReadCustomizationReview(CustomizationHostedReviewTarget target, CancellationToken token)
    {
        var channel = CaptureCustomizationHostedVoiceEligibility();
        bool Current() => ReferenceEquals(customizationHostedReview, target) && target.IsCurrent() && channel();
        try
        {
            if (target.Readback is null || !Current())
            { throw new InvalidOperationException("The customization review is no longer available."); }
            await SpeakExactQuestionAsync(target.Readback, Current, token);
            customizationReadbackCompleted = Current();
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Reading the customization review");
            Transcript = "Spoken confirmation is unavailable. Review the unchanged details and use the buttons, or start a new review.";
        }
    }

    public void ReleaseCustomizationHostedReview(CustomizationHostedReviewTarget target)
    {
        if (ReferenceEquals(customizationHostedReview, target))
        {
            customizationHostedReview = null;
            if (customizationAuthoringBusy) { IsBusy = true; }
            customizationAuthoringBusy = false;
        }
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
            || target.Readback is not null && !customizationReadbackCompleted
            || (target.Choices is not null ? !target.Choices.Contains(command.Text, StringComparer.Ordinal)
                : !string.Equals(command.Text, target.Choice, StringComparison.Ordinal)
                && !string.Equals(command.Text, target.Readback is null ? "Cancel selected hosted request" : "Cancel customization review",
                    StringComparison.Ordinal)) || !Current())
        { Transcript = refused; return; }
        customizationHostedReplyPending = true;
        try
        {
            if (origin == RequestOrigin.ActivatedVoice && target.Readback is null)
            { await SpeakExactQuestionAsync((target.DecisionReadback ?? target.Text) + "\nDecision: " + command.Text, Current, CancellationToken.None); }
            if (!Current()) { Transcript = refused; return; }
            if (target.AnswerChoiceAsync is { } answer)
            { await answer(command.Text!, origin, Current); }
            else { await target.AnswerAsync(string.Equals(command.Text, target.Choice, StringComparison.Ordinal), origin, Current); }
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
