using Kora.Application.Configuration;
using Kora.Core.Automations;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

/// <summary>Executes a single durable claim through the conversation host, without selecting or presenting a chat.</summary>
public sealed class AutomationDispatcher(SessionConversationService conversations, IAutomationAdmission admission,
    IProviderCapabilityCatalogue catalogue, ISessionProviderModeSource modes, TimeProvider time) : IAutomationDispatcher
{
    public async Task<AutomationDispatchResult> DispatchAsync(AutomationDispatch request,
        Func<HostId<SessionIdentity>, CancellationToken, Task> bindSessionAsync, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!admission.CanDispatch || !conversations.ScheduledHostOpen) { return new(AutomationRunStatus.NotSubmitted); }
        ConversationText.Validate(request.Prompt, submission: true);
        ProviderProfileRules.ValidateTuple(request.Model);
        if (request.AutomationId == Guid.Empty || request.ClaimId == Guid.Empty
            || !ProviderProfileRules.ActiveServices.Contains(request.Model.Service))
        { throw new InvalidDataException("A claimed automation with a supported model is required."); }

        var original = HostRequest.Create(RequestOrigin.Scheduled);
        var scheduled = new ScheduledConversation(original, request.Model, admission);
        var reason = await Preflight(scheduled, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!scheduled.Current() || !conversations.ScheduledHostOpen || reason == ModelTurnReason.HostAdmissionClosed)
        { return new(AutomationRunStatus.NotSubmitted); }
        if (reason != ModelTurnReason.None && request.BlockedSessionId is { } existing && !request.Manual)
        {
            var matches = await conversations.MatchesScheduledIssue(existing, scheduled, reason, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (!scheduled.Current()) { return new(AutomationRunStatus.NotSubmitted); }
            if (matches) { return new(AutomationRunStatus.Blocked); }
        }

        await bindSessionAsync(original.SessionId, cancellationToken).ConfigureAwait(false);
        if (cancellationToken.IsCancellationRequested || !scheduled.Current() || !conversations.ScheduledHostOpen)
        { return new(AutomationRunStatus.NotSubmitted); }
        scheduled.Preflight = reason;
        try
        {
            var receipt = await conversations.SubmitScheduled(scheduled, request.Prompt, cancellationToken).ConfigureAwait(false);
            return new(AutomationDispatchResult.Classify(receipt.Message));
        }
        catch (ConversationSubmissionUnconfirmedException)
        {
            // Until the execution transaction starts, this request cannot have reached the provider.
            return new(scheduled.DispatchAttempted ? AutomationRunStatus.Uncertain : AutomationRunStatus.NotSubmitted);
        }
        catch (OperationCanceledException) when (!scheduled.DispatchAttempted && cancellationToken.IsCancellationRequested)
        { return new(AutomationRunStatus.NotSubmitted); }
        catch (InvalidOperationException) when (!scheduled.DispatchAttempted && (!scheduled.Current() || !conversations.ScheduledHostOpen))
        { return new(AutomationRunStatus.NotSubmitted); }
    }

    private async Task<ModelTurnReason> Preflight(ScheduledConversation scheduled, CancellationToken token)
    {
        var model = scheduled.Model;
        var mode = modes.Observe(scheduled.Request.SessionId);
        if (mode == ModelProviderMode.Unknown) { return ModelTurnReason.HostAdmissionClosed; }
        if (!ScheduledConversation.Allows(mode, model.Service))
        { return ModelTurnReason.InvalidPolicy; }
        var checkingRegistration = false;
        try
        {
            if (catalogue is ProviderCatalogueRefreshService refresh)
            {
                if (admission.CanManage && !await refresh.WaitForMetadataAsync(token).ConfigureAwait(false))
                { return ModelTurnReason.HostAdmissionClosed; }
                var enabled = refresh.ScheduledExecutionEnabled(model.Service);
                if (enabled is null) { return ModelTurnReason.HostAdmissionClosed; }
                if (!enabled.Value) { return ModelTurnReason.ProviderDisabled; }
                scheduled.PrivateMetadata = await refresh.ObserveScheduled(model, scheduled.Current, token)
                    .ConfigureAwait(false);
            }
            var observation = scheduled.PrivateMetadata?.Observation ?? await catalogue.ObserveAsync(token).ConfigureAwait(false);
            var availability = ProviderProfileRules.Explain(model.Service, model, observation, time.GetUtcNow());
            if (availability == ProviderSelectionAvailability.Available)
            {
                checkingRegistration = true;
                return await conversations.ScheduledRegistrationReason(scheduled, observation.For(model.Service), token)
                    .ConfigureAwait(false);
            }
            return availability switch
            {
                ProviderSelectionAvailability.SignInRequired => ModelTurnReason.ProviderSignInRequired,
                ProviderSelectionAvailability.AccountChanged => ModelTurnReason.SavedAccountUnavailable,
                ProviderSelectionAvailability.LocalNotInstalled => ModelTurnReason.GenerationNotEnabled,
                ProviderSelectionAvailability.ServiceUnavailable => ModelTurnReason.ProviderCatalogueUnavailable,
                ProviderSelectionAvailability.CatalogueExpired => ModelTurnReason.ProviderCatalogueExpired,
                ProviderSelectionAvailability.OptionNotOffered => ModelTurnReason.SavedOptionUnavailable,
                ProviderSelectionAvailability.ModelChanged or ProviderSelectionAvailability.CatalogueChanged =>
                    ModelTurnReason.SavedModelChanged,
                _ => ModelTurnReason.UnregisteredModel,
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
            or InvalidDataException or TimeoutException)
        {
            if (catalogue is ProviderCatalogueRefreshService cache && cache.ScheduledExecutionEnabled(model.Service) is null)
            { return ModelTurnReason.HostAdmissionClosed; }
            return checkingRegistration ? ModelTurnReason.QualificationPending : ModelTurnReason.ProviderCatalogueUnavailable;
        }
    }

    public static string? DescribeIssue(ConversationMessage message)
    {
        if (message.Request.Origin != RequestOrigin.Scheduled || message.Outcome is null or ModelTurnOutcome.Succeeded)
        { return null; }
        var status = AutomationDispatchResult.Classify(message);
        if (status == AutomationRunStatus.NotSubmitted)
        { return "The automation stopped before sending. Check its settings before choosing Run now in Automations."; }
        if (status == AutomationRunStatus.Uncertain)
        { return "The automation stopped without a confirmed result. Check what happened before running it again."; }
        if (message.Outcome == ModelTurnOutcome.Cancelled) { return "The automation was cancelled before sending."; }
        if (message.Outcome == ModelTurnOutcome.AuthenticationRequired
            || message.Reason is ModelTurnReason.SavedAccountUnavailable or ModelTurnReason.ProviderSignInRequired)
        { return "The saved account isn't available. Sign in to that account in Settings or change the model in Automations."; }
        return message.Reason switch
        {
            ModelTurnReason.InvalidPolicy or ModelTurnReason.HandoffReviewRequired or ModelTurnReason.EgressNotAdmitted =>
                "The current processing settings don't allow this request. Check Settings or choose an on-device model in Automations.",
            ModelTurnReason.ProviderDisabled =>
                "The selected AI service is off. Turn it on in Settings or change the model in Automations.",
            ModelTurnReason.ProviderCatalogueUnavailable or ModelTurnReason.ProviderCatalogueExpired =>
                "The list of models isn't current. Check model availability in Settings or change the model in Automations.",
            ModelTurnReason.SavedOptionUnavailable =>
                "The saved effort or context option isn't available. Choose an available option in Automations.",
            ModelTurnReason.UnregisteredModel or ModelTurnReason.PolicyChanged or ModelTurnReason.SavedModelChanged =>
                "The saved model or its options aren't available. Check model availability in Settings or change the model in Automations.",
            ModelTurnReason.GenerationNotEnabled or ModelTurnReason.QualificationPending =>
                "The AI service isn't ready. Check its availability in Settings or change the model in Automations.",
            ModelTurnReason.ProviderBusy => "The AI service was busy. Choose Run now in Automations when it's free.",
            ModelTurnReason.EnvelopeLimitExceeded => "The request was too long. Shorten the prompt in Automations.",
            _ => "The automation didn't finish. Check the session and the selected AI service before using Run now in Automations.",
        };
    }
}

internal sealed record ScheduledConversation(HostRequest Request, ProviderProfileTuple Model, IAutomationAdmission Admission)
{
    private readonly long ownerRevision = Admission.OwnerRevision;
    private Func<bool>? privateSource;
    internal ModelTurnReason Preflight { get; set; }
    internal bool DispatchAttempted { get; set; }
    internal (ProviderCatalogueObservation Observation, Func<bool> Current)? PrivateMetadata { get; set; }
    internal bool Current() => Admission.CanDispatch && Admission.OwnerRevision == ownerRevision
        && (Volatile.Read(ref privateSource)?.Invoke() ?? true);
    internal bool ModelCurrent() => Current() && (PrivateMetadata?.Current() ?? true);

    internal bool BindPrivateSource(ISessionWorkspaceAccess access)
    {
        // Capture the private generation only after unlock. A later closure retires that source permanently.
        var revision = access.ControlRevision;
        bool Live() => Admission.CanManage && access.CanInspect && access.CanControl && access.ControlRevision == revision;
        Interlocked.CompareExchange(ref privateSource, Live, null);
        return Current();
    }

    internal static bool Allows(ModelProviderMode mode, ProviderService service) =>
        mode == ModelProviderMode.HostedPreferred
        || service == ProviderService.Local && mode is ModelProviderMode.LocalOnly or ModelProviderMode.LocalFirst;

    internal SessionWorkspaceEntry Target(string prompt) => new(new(Request.SessionId, new(1), true),
        new(Request.SessionId, new(1), SessionName.Derive(prompt) ?? new("Scheduled session")));
}
