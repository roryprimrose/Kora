using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Configuration;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private TimeProvider sessionRetentionPolicyTime = TimeProvider.System;
    private SessionRetentionPolicyReview? pendingSessionRetentionPolicy;
    private long sessionRetentionPolicyRevision;

    private void RetireSessionRetentionPolicy()
    {
        pendingSessionRetentionPolicy = null;
        Interlocked.Increment(ref sessionRetentionPolicyRevision);
    }

    private sealed record SessionRetentionPolicyReview(SessionRetentionSettings? Value,
        SessionRetentionConfigurationObservation Observation, RequestOrigin Origin, long CallRevision,
        DateTimeOffset ExpiresUtc, Func<bool> HostCurrent);

    private async Task<SessionCommandResult> ExecuteSessionRetentionPolicyAsync(SessionCommand command, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token)
    {
        SessionConversationService.RequireOriginalSource(origin);
        if (command.Operation == SessionCommandOperation.RetentionPolicyCancel)
        {
            RetireSessionRetentionPolicy();
            return new("cancelled", "Session retention policy review cancelled. No settings changed.");
        }
        var configuration = sessionRetentionConfiguration
            ?? throw new InvalidOperationException("Session retention settings are unavailable. Open Settings > Sessions.");
        if (command.Operation == SessionCommandOperation.RetentionPolicyConfirm)
        { return await ConfirmSessionRetentionPolicyAsync(configuration, admitted, token); }

        RetireSessionRetentionPolicy();
        var revision = Interlocked.Read(ref sessionRetentionPolicyRevision);
        var planner = sessionRetentionPlanner
            ?? throw new InvalidOperationException("Retention estimates are unavailable. Open Settings > Sessions.");
        var proposed = command.RetentionPolicyDefault ? SessionRetentionSettings.Default
            : command.RetentionProposal ?? throw new InvalidDataException(SessionCommand.RetentionSyntax);
        proposed.Validate();
        var host = CaptureConfigurationControlEligibility(origin);
        var owner = auditImpactOwnerRevision();
        var name = assistantNameConfiguration.Get().Revision;
        var outputMode = DefaultResponseMode;
        bool HostCurrent() => admitted() && host()
            && revision == Interlocked.Read(ref sessionRetentionPolicyRevision)
            && voiceOwnershipEligible() && !IsProtectedCall && auditImpactOwnerRevision() == owner
            && assistantNameConfiguration.Get().Revision == name && DefaultResponseMode == outputMode;
        if (!HostCurrent()) { throw new OperationCanceledException("Start a fresh retention policy review outside a protected call."); }
        configuration.Observe();
        ProposedSessionArchiveDays = proposed.ArchiveDays;
        ProposedSessionDeleteDays = proposed.DeleteDays;
        await PreviewSessionRetentionProposalAsync(origin, HostCurrent, token);
        var preview = planner.Get();
        if (!HostCurrent() || preview.Result is null)
        { throw new OperationCanceledException("Retention estimates changed. Start a fresh policy review."); }
        var observation = configuration.GetObservation();
        var current = observation.Effective;
        var text = $"Current policy: archive after {current.ArchiveDays} inactive days; delete after {current.DeleteDays}."
            + $" New policy: archive after {proposed.ArchiveDays} inactive days; delete after {proposed.DeleteDays}.";
        text += preview.Result.Aggregate is { } counts
            ? $" Estimated newly due: archive {counts.NewlyArchiveDue}; delete {counts.NewlyDeleteDue}."
                + " Counts are estimates, not a promise of cleanup."
            : " Counts are unavailable, not zero. Inspect the preview in Settings > Sessions.";
        text += " This policy applies to future runs only. Existing deadlines change only after activity."
            + " Nothing has changed yet. Within 60 seconds, reply session retention policy confirm or session retention policy cancel.";
        var review = new SessionRetentionPolicyReview(command.RetentionPolicyDefault ? null : proposed,
            observation, origin, CallPolicyRevision, sessionRetentionPolicyTime.GetUtcNow().AddSeconds(60), HostCurrent);
        bool ReadbackCurrent() => HostCurrent() && configuration.IsCurrentObservation(observation)
            && planner.Get().Result == preview.Result
            && sessionRetentionPolicyTime.GetUtcNow() < review.ExpiresUtc;
        bool? reply = null;
        if (origin == RequestOrigin.ActivatedVoice)
        {
            // Publish only after complete readback; the reply callback cannot confirm an unfinished review.
            if (AreConversationalRepliesEnabled)
            {
                reply = await SpeakExactQuestionAsync(text, ReadbackCurrent,
                    new("session retention policy confirm", "session retention policy cancel"), token);
            }
            else
            {
                await SpeakExactQuestionAsync(text, ReadbackCurrent, token);
            }
        }
        if (!ReadbackCurrent()) { throw new OperationCanceledException("Retention policy review changed. Start a fresh review."); }
        if (reply == false) { return new("cancelled", "Session retention policy review cancelled. No settings changed."); }
        pendingSessionRetentionPolicy = review;
        if (reply == true) { return await ConfirmSessionRetentionPolicyAsync(configuration, admitted, token); }
        return new("review", text);
    }

    private async Task<SessionCommandResult> ConfirmSessionRetentionPolicyAsync(SessionRetentionConfigurationService configuration,
        Func<bool> admitted, CancellationToken token)
    {
        var review = pendingSessionRetentionPolicy;
        pendingSessionRetentionPolicy = null;
        if (review is null || !admitted() || !review.HostCurrent()
            || sessionRetentionPolicyTime.GetUtcNow() >= review.ExpiresUtc
            || !configuration.IsCurrentObservation(review.Observation))
        { throw new InvalidOperationException("The retention policy review expired or changed. Start a fresh policy review."); }
        bool Eligible() => admitted() && review.HostCurrent() && sessionRetentionPolicyTime.GetUtcNow() < review.ExpiresUtc;
        var initiator = review.Origin == RequestOrigin.ActivatedVoice
            ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand;
        if (!await configuration.SaveAsync(review.Value, review.Origin, initiator, communicationPolicy,
            review.CallRevision, Eligible, token, review.Observation))
        { throw new InvalidOperationException("Access changed before saving the retention policy. Start a fresh review."); }
        var current = configuration.Settings;
        SelectedSessionArchiveDays = current.ArchiveDays;
        SelectedSessionDeleteDays = current.DeleteDays;
        OnPropertyChanged(nameof(SavedSessionArchiveDays));
        OnPropertyChanged(nameof(SavedSessionDeleteDays));
        OnPropertyChanged(nameof(IsSessionRetentionDraftChanged));
        SessionRetentionStatus = $"Policy saved: archive after {current.ArchiveDays} inactive days; delete after {current.DeleteDays}."
            + " Applies to future runs only. Existing deadlines change only after activity.";
        sessionRetentionStatusSource = SessionRetentionStatusSource.ConfirmedSave;
        return new("confirmed", SessionRetentionStatus);
    }
}
