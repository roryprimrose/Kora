using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.Dependencies;

public sealed partial class ModelTurnHost
{
    // A negative observation can group another blocked occurrence. Never return an adapter or an admission:
    // the retained task must resolve and qualify its own registration again under live audit and source checks.
    internal async Task<ModelTurnReason> ScheduledRegistrationReason(Hosting.ScheduledConversation scheduled,
        ProviderCapabilityCatalogue catalogue, CancellationToken token)
    {
        var now = time.GetUtcNow();
        if (disposed || !scheduled.Current()) { return ModelTurnReason.HostAdmissionClosed; }
        if (!scheduled.ModelCurrent() || providerProfileConfiguration is null || sessionProfiles is null
            || ProviderProfileRules.Resolve(scheduled.Model, catalogue, now) is not { } model
            || ProviderProfileRules.Capture(scheduled.Model, catalogue, now) is not { } profile)
        { return ModelTurnReason.QualificationPending; }
        var registration = registrationSource is null
            ? registrations.SingleOrDefault(item => item.Selection == model.Selection)
            : await registrationSource.ResolveAsync(model.Selection, profile, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (disposed || !scheduled.Current()) { return ModelTurnReason.HostAdmissionClosed; }
        // Resolve admitted only an active service, so a hosted profile here is Copilot or Claude and needs its own adapter.
        return scheduled.ModelCurrent() && catalogue.IsCurrent(time.GetUtcNow())
            && registration is not null && registration.Selection == model.Selection
            && registration.IsQualified(time.GetUtcNow()) && (profile.Service == ProviderService.Local
                || hostedReviews is not null && (profile.Service == ProviderService.Copilot
                    ? registration.Adapter is CopilotModelTurnAdapter : registration.Adapter is ClaudeModelTurnAdapter))
            ? ModelTurnReason.None : ModelTurnReason.QualificationPending;
    }

    internal async Task<ModelTurnAdmission> AdmitScheduled(Hosting.ScheduledConversation scheduled,
        ModelContextEnvelope context, Func<CancellationToken, ValueTask<bool>>? sourceCurrent, CancellationToken token)
    {
        if (scheduled.Request.Origin != RequestOrigin.Scheduled || scheduled.Request.InvocationId is not null
            || !ReferenceEquals(scheduled.Request, context.Request) || !ReferenceEquals(HostActivity.Current?.Request, context.Request)
            || !scheduled.Current() || !context.Evidence.IsEmpty || providerProfileConfiguration is null || sessionProfiles is null)
        { return new(Finish(ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed)); }
        if (scheduled.Model.Service == ProviderService.Local)
        {
            return await AdmitConfiguredProfileAsync(ModelTurnChoice.Local, context, null, token,
                scheduled: scheduled).ConfigureAwait(false);
        }
        if (hostedReviews is null || sourceCurrent is null || !await sourceCurrent(token).ConfigureAwait(false))
        { return new(Finish(ModelTurnOutcome.DeniedEgress, ModelTurnReason.EgressNotAdmitted)); }
        var saved = await sessionProfiles.ReadProviderProfile(context.Request.SessionId, token).ConfigureAwait(false);
        if (!MatchesSchedule(saved, scheduled))
        { return new(Finish(ModelTurnOutcome.Denied, ModelTurnReason.PolicyChanged)); }
        var resolved = await providerProfileConfiguration.ResolveTurnAsync(scheduled.ModelCurrent, saved, token,
            scheduled: scheduled).ConfigureAwait(false);
        if (resolved.Tuple is not { } profile || !resolved.Current())
        { return new(Finish(ModelTurnOutcome.Unavailable, ModelTurnReason.UnregisteredModel)); }
        var authorization = hostedReviews.PrepareScheduled(context, profile, scheduled, sourceCurrent);
        var admission = await AdmitConfiguredProfileAsync(ModelTurnChoice.Hosted, context, null, token,
            authorization, scheduled: scheduled).ConfigureAwait(false);
        if (admission.Turn is { } turn) { BindHostedAnswerCommit(turn, sourceCurrent); }
        return admission;
    }

    private static bool MatchesSchedule(SessionProviderProfile saved, Hosting.ScheduledConversation scheduled) =>
        !saved.Held && saved.Session.IsActive && saved.Session.SessionId == scheduled.Request.SessionId
        && saved.Session.Generation.Value == 1 && saved.Revision == 0
        && saved.Baseline == SessionProviderBaseline.Capture(new(scheduled.Model.Service, [scheduled.Model]));

    private async Task<ModelTurnAdmission> AdmitConfiguredProfileAsync(ModelTurnChoice choice, ModelContextEnvelope context,
        ModelHandoffReview? review, CancellationToken token, HostedTurnAuthorization? hostedAuthorization = null,
        VerifiedHandoffAdmission? handoff = null, ProviderProfileTuple? localRequest = null,
        Hosting.ScheduledConversation? scheduled = null)
    {
        var current = HostActivity.Current;
        if (current is null || current.Activity!.IsStopped || current.Outcome != HostOperationOutcome.Unknown)
        { return new(Finish(ModelTurnOutcome.Denied, ModelTurnReason.HostContextRequired)); }
        using var activity = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Policy);
        var auditEvent = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation,
            "model.app-profile", SecurityAuditOutcome.Requested, SecurityAuditInitiator.System, current.Request.TaskId.Value.ToString("D"));
        audit.Write(auditEvent);
        try
        {
            var control = access.ControlRevision;
            bool Live() => Eligible(control, scheduled) && !current.Activity!.IsStopped && current.Outcome == HostOperationOutcome.Unknown;
            var initialized = await InitializePolicyAsync(scheduled, token).ConfigureAwait(false);
            if (initialized.Policy is not { } policy)
            {
                CompleteAudit(auditEvent, initialized.Result);
                activity.Complete(ToActivityOutcome(initialized.Result.Outcome));
                return new(initialized.Result);
            }
            if (sessionProfiles is null)
            {
                var unavailable = Finish(ModelTurnOutcome.Unavailable, ModelTurnReason.SessionNotAdmitted);
                CompleteAudit(auditEvent, unavailable);
                activity.Complete(ToActivityOutcome(unavailable.Outcome));
                return new(unavailable);
            }
            var sessionProfile = await sessionProfiles.ReadProviderProfile(current.Request.SessionId, token).ConfigureAwait(false);
            if (sessionProfile.Held || !sessionProfile.Session.IsActive || sessionProfile.Session.SessionId != current.Request.SessionId
                || scheduled is not null && !MatchesSchedule(sessionProfile, scheduled))
            {
                var unavailable = Finish(ModelTurnOutcome.Unavailable, ModelTurnReason.SessionNotAdmitted);
                CompleteAudit(auditEvent, unavailable);
                activity.Complete(ToActivityOutcome(unavailable.Outcome));
                return new(unavailable);
            }
            var resolved = await providerProfileConfiguration!.ResolveTurnAsync(Live, sessionProfile, token,
                handoff?.Target.Profile.Service, localRequest, scheduled).ConfigureAwait(false);
            var mode = ((Configuration.ISessionProviderModeSource)this).Observe(policy.Session, sessionProfile.HostedProcessing);
            ModelTurnAdmission admission;
            if (resolved.Selection is null)
            { admission = new(Finish(ModelTurnOutcome.Unavailable, ModelTurnReason.UnregisteredModel)); }
            else
            {
                if (!Enum.IsDefined(choice) || choice == ModelTurnChoice.Local && resolved.Selection.Provider != ModelProviderIdentity.Ollama
                    || choice == ModelTurnChoice.Hosted && resolved.Selection.Provider == ModelProviderIdentity.Ollama
                    || mode == ModelProviderMode.Unknown || !IsCurrentPolicy(policy)
                    || mode == ModelProviderMode.LocalOnly && resolved.Selection.Provider != ModelProviderIdentity.Ollama)
                { admission = new(Finish(ModelTurnOutcome.Denied, ModelTurnReason.InvalidPolicy)); }
                else if (resolved.Selection.Provider != ModelProviderIdentity.Ollama && mode == ModelProviderMode.LocalFirst
                    && (handoff is null || !ReferenceEquals(handoff.Context, context) || !handoff.Target.Current()
                        || handoff.Target.Profile != resolved.Tuple || handoff.Target.Selection != resolved.Selection
                        || handoff.Target.Session.Revision != sessionProfile.Revision
                        || handoff.Target.Session.Baseline != sessionProfile.Baseline
                        || handoff.Target.Session.Session != sessionProfile.Session
                        || !string.Equals(handoff.Target.Session.Desired.Serialize(), sessionProfile.Desired.Serialize(), StringComparison.Ordinal)))
                {
                    // Review-only handoff is not app-profile or egress authority. Its independent exact dispatch remains gated.
                    admission = new(Finish(ModelTurnOutcome.Denied, review is null
                        ? ModelTurnReason.HandoffReviewRequired : ModelTurnReason.HandoffReviewStale));
                }
                else if (hostedAuthorization is not null && resolved.Tuple != hostedAuthorization.Profile)
                { admission = new(Finish(ModelTurnOutcome.DeniedEgress, ModelTurnReason.EgressNotAdmitted)); }
                else if (!resolved.Current()) { admission = new(Finish(ModelTurnOutcome.Denied, ModelTurnReason.PolicyChanged)); }
                else
                {
                    admission = await AdmitSelectionAsync(resolved.Selection, context, current, token, resolved.Tuple, hostedAuthorization,
                        scheduled).ConfigureAwait(false);
                    if (admission.Turn is { } turn)
                    {
                        turn.Policy = policy;
                        turn.EffectiveProviderMode = mode;
                        turn.Profile = resolved.Tuple;
                        turn.CapturedModelBinding = resolved.Binding;
                        turn.SessionPolicyRevision = sessionProfile.Revision;
                    }
                }
            }
            CompleteAudit(auditEvent, admission.Result);
            var verified = admission.Turn is null ? null
                : await sessionProfiles.ReadProviderProfile(current.Request.SessionId, token).ConfigureAwait(false);
            if (admission.Turn is not null && (!Live() || !resolved.Current() || token.IsCancellationRequested
                || verified!.Held || verified.Session != sessionProfile.Session || verified.Revision != sessionProfile.Revision
                || verified.Baseline != sessionProfile.Baseline
                || !IsCurrentPolicy(policy) || verified.HostedProcessing != sessionProfile.HostedProcessing
                || !string.Equals(verified.Desired.Serialize(), sessionProfile.Desired.Serialize(), StringComparison.Ordinal)))
            {
                admission = new(Finish(token.IsCancellationRequested ? ModelTurnOutcome.Cancelled : ModelTurnOutcome.Denied,
                    token.IsCancellationRequested ? ModelTurnReason.CallerCancelled : ModelTurnReason.PolicyChanged));
                CompleteAudit(auditEvent, admission.Result);
            }
            activity.Complete(ToActivityOutcome(admission.Result.Outcome));
            return admission;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            var result = Finish(ModelTurnOutcome.Cancelled, ModelTurnReason.CallerCancelled);
            CompleteAudit(auditEvent, result);
            activity.Complete(HostOperationOutcome.Cancelled);
            return new(result);
        }
        catch (Exception exception)
        {
            Fault(logger, exception.GetType().Name);
            CompleteAudit(auditEvent, new(ModelTurnOutcome.Unknown, ModelTurnReason.ProviderOutcome));
            activity.Complete(HostOperationOutcome.Unknown);
            throw;
        }
    }
}
