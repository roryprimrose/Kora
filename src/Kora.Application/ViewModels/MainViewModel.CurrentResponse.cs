using Kora.Application.Diagnostics;
using Kora.Application.Presentation;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Presentation;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private sealed record FinalizedModelAnswer(string Body, HostRequest Request)
    {
        internal long? OfferEpoch { get; init; }
    }
    private Guid? dismissedDetailsOffer;
    public bool IsDetailsOfferPending => Volatile.Read(ref ordinaryResponse) is { ModelAnswer: { } answer } source
        && (detailPresentation is null || detailPresentation.IsOfferCurrent(answer.OfferEpoch))
        && source.Id != dismissedDetailsOffer && AnswerPresentation.From(answer.Body).HasDetails
        && !IsResponseInteractionPending && !HasResponseActions;

    public void DeclineCurrentDetailsOffer()
    {
        if (Volatile.Read(ref ordinaryResponse) is { } source) { dismissedDetailsOffer = source.Id; }
        OnPropertyChanged(nameof(IsDetailsOfferPending));
    }

    private ICurrentResponsePresentation? currentResponsePresentation;
    private long currentResponseBindingRevision;
    private sealed record CurrentResponseInput(CurrentResponseSpeech? Source, Func<bool> Eligible);
    private sealed record CurrentResponseTabInput(DetailContentReference Reference, Func<bool> Admitted);

    public void BindCurrentResponsePresentation(ICurrentResponsePresentation? presentation)
    {
        currentResponsePresentation = presentation;
        Interlocked.Increment(ref currentResponseBindingRevision);
    }

    private bool CanActOnCurrentResponse => IsCallMutationHostEligible && !IsProtectedCall
        && !IsBusy && !IsResponseInteractionPending && !HasResponseActions
        && responseReadDecisionsEligible() && ClipboardPreview is null
        && FileReview is null && FolderReview is null && FileRevision is null && FolderRevision is null
        && providerFieldPreview is null && auditImpactPreview?.Get().ProposedDays is null
        && diagnosticImpactPreview?.Get().ProposedDays is null && sessionRetentionPlanner?.Get().Proposed is null;

    private CurrentResponseInput CaptureCurrentResponseInput(ManualCallInput input, long expectedInputRevision)
    {
        var source = Volatile.Read(ref ordinaryResponse);
        var owner = auditImpactOwnerRevision();
        var name = assistantNameConfiguration.Get().Revision;
        var text = CommandText;
        var initiallyAdmitted = CanActOnCurrentResponse && input.Eligible();
        return new(source, () => initiallyAdmitted && CanActOnCurrentResponse && input.Eligible()
            && input.Revision == CallPolicyRevision && auditImpactOwnerRevision() == owner
            && assistantNameConfiguration.Get().Revision == name
            && string.Equals(text, CommandText, StringComparison.Ordinal)
            && Interlocked.Read(ref workspaceSurfaceInputRevision) == expectedInputRevision);
    }

    public Task DismissCurrentResponseAsync() => RunCurrentResponseUiAsync(CurrentResponseAction.Dismiss);
    public Task OpenCurrentResponseDetailsAsync() => RunCurrentResponseUiAsync(CurrentResponseAction.Details);
    internal Task OpenExactCurrentResponseDetailsAsync(DetailContentReference reference, Func<bool> admitted) =>
        RunCurrentResponseUiAsync(CurrentResponseAction.Details, new(reference, admitted));

    private Task RunCurrentResponseUiAsync(CurrentResponseAction action, CurrentResponseTabInput? tab = null)
    {
        if (HostActivity.HasScope && HostActivity.Current?.Request.Origin != RequestOrigin.LocalUi)
        {
            Transcript = "This response action cannot be used from this request. Use the control on the current visible response in the unlocked app.";
            return Task.CompletedTask;
        }
        var input = CaptureCurrentResponseInput(CaptureManualCallInput(RequestOrigin.LocalUi, CallPolicyRevision),
            Interlocked.Read(ref workspaceSurfaceInputRevision));
        var original = input;
        if (tab is { } exact)
        {
            input = new(original.Source, () => original.Eligible() && exact.Admitted()
                && original.Source is { } source && source.Id == exact.Reference.ItemId.Value && source.Revision == exact.Reference.Revision);
        }
        return Hosting.HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => ExecuteCurrentResponseAsync(action, input, SecurityAuditInitiator.LocalUser));
    }

    private async Task ExecuteCurrentResponseCommandAsync(CurrentResponseCommand command, string original,
        SecurityAuditInitiator initiator, ManualCallInput? manualInput, CurrentResponseInput? captured)
    {
        var origin = OriginalOrigin(initiator);
        if (command.Action is not { } action || !isAssistantNameAvailable
            || initiator is not (SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || (origin == RequestOrigin.ActivatedVoice) != (initiator == SecurityAuditInitiator.VoiceCommand)
            || origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(original))
        {
            Transcript = $"The response command was not accepted. Use the syntax below from typed input, or begin a new voice command with {AssistantName}. " + CurrentResponseCommand.Syntax;
            return;
        }
        if (action == CurrentResponseAction.Help)
        {
            Transcript = CurrentResponseCommand.Syntax + " These commands apply only to the current visible reply. They do not act on questions, approvals, previews, private replies or closed replies, and do not pin, change settings, send model requests, speak or copy content.";
            return;
        }
        var input = captured ?? CaptureCurrentResponseInput(
            manualInput ?? CaptureManualCallInput(origin, CallPolicyRevision), Interlocked.Read(ref workspaceSurfaceInputRevision));
        await Hosting.HostRequestRunner.RunAsync(origin, () => ExecuteCurrentResponseAsync(action, input, initiator));
    }

    private async Task ExecuteCurrentResponseAsync(CurrentResponseAction action, CurrentResponseInput input,
        SecurityAuditInitiator initiator)
    {
        const string unavailable = "The current reply could not be opened or dismissed because its source, input, privacy, app ownership or window confirmation changed. Use the current visible reply's controls in the unlocked app. Nothing was replaced or approved.";
        Transcript = unavailable;
        var presenter = currentResponsePresentation;
        var binding = Interlocked.Read(ref currentResponseBindingRevision);
        var source = input.Source;
        bool HostAdmitted() => input.Eligible() && ReferenceEquals(presenter, currentResponsePresentation)
            && binding == Interlocked.Read(ref currentResponseBindingRevision);
        bool Admitted() => HostAdmitted() && source is not null && ReferenceEquals(source, Volatile.Read(ref ordinaryResponse));
        if (presenter is null || !Admitted()) { return; }
        var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation,
            action == CurrentResponseAction.Dismiss ? "response.dismiss" : "response.details",
            SecurityAuditOutcome.Requested, initiator, source!.Id.ToString("D"));
        var continuation = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Presentation);
        var requested = false;
        Func<bool> lifetime = static () => false;
        try
        {
            lifetime = presenter.CaptureLifetime();
            await WriteAuditAsync(audit);
            requested = true;
            var confirmed = false;
            await uiDispatcher.InvokeAsync(async () =>
            {
                using var activity = continuation();
                activity.Complete(HostOperationOutcome.Failed);
                if (Admitted() && lifetime())
                {
                    if (action == CurrentResponseAction.Dismiss)
                    {
                        confirmed = presenter.Dismiss(Admitted) && HostAdmitted()
                            && Volatile.Read(ref ordinaryResponse) is null
                            && Interlocked.Read(ref ordinaryResponseRevision) == source.Revision + 1;
                        if (confirmed) { State = AssistantState.Hidden; }
                    }
                    else
                    {
                        var request = source.Request ?? throw new InvalidOperationException("Original host response identity unavailable.");
                        var content = new AdmittedDetailContent(new(new(source.Id), source.Revision),
                            source.ModelAnswer is null ? DetailContentKind.PlainText : DetailContentKind.Markdown,
                            DetailContentOrigin.FinalizedResponse,
                            DetailSensitivity.DisclosureConfirmationRequired, "Current response",
                            source.ModelAnswer is null ? "Exact ordinary response" : "Model answer. Check important details.",
                            source.ModelAnswer?.Body ?? source.Title + Environment.NewLine + source.Body,
                            new(request.SessionId, request.RequestId, request.TaskId));
                        confirmed = await presenter.OpenDetailsAsync(content, Admitted) && Admitted() && lifetime();
                    }
                }
                activity.Complete(confirmed ? HostOperationOutcome.Completed : HostOperationOutcome.Cancelled);
            });
            await WriteAuditAsync(audit.WithOutcome(confirmed ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Cancelled));
            if (confirmed && HostAdmitted())
            { Transcript = action == CurrentResponseAction.Dismiss ? "Current response dismissed." : Admitted() && lifetime()
                ? "Exact current response details opened." : unavailable; }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or InvalidDataException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            CurrentResponseActionLog.CurrentResponseActionFailed(logger, exception.GetType().Name);
            if (exception is Configuration.MarkdownDisplayConfigurationService.CaptureUnavailableException && Admitted() && lifetime())
            { Transcript = "The current reply's details could not be captured. The reply is unchanged and no new viewer opened. Use the current response controls after the display issue is resolved."; }
            if (requested)
            {
                try { await WriteAuditAsync(audit.WithOutcome(SecurityAuditOutcome.Failed)); }
                catch (Exception auditException) when (auditException is InvalidOperationException or IOException
                    or UnauthorizedAccessException or OperationCanceledException)
                { CurrentResponseActionLog.CurrentResponseActionFailed(logger, auditException.GetType().Name); }
            }
        }
    }
}
